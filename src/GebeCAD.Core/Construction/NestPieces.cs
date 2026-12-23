using System.Globalization;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pieza suelta que es la de esa talla (su sitio en la tabla).</summary>
public readonly record struct NestPart(int Size, int PieceId);

/// <summary>Cómo se junta y qué hay que mirar (vacío si todo casa).</summary>
public sealed record NestPlan(ICommand Command, IReadOnlyList<string> Warnings);

/// <summary>
/// 0.46: montar un escalado con piezas sueltas. La misma pieza, dibujada una vez por talla, se convierte en una sola: la de la talla
/// base se queda y sus puntos se mueven en cada talla hasta donde están en la pieza de esa talla.
/// </summary>
public static class NestPieces
{
    private const double CurveToleranceMm = 0.5;

    /// <summary>
    /// <paramref name="anchor"/>: por qué sitio se apilan las piezas, de 0 a 1 (0 = izquierda o abajo). Las giradas se enderezan por su hilo.
    /// Las tallas que no se dan se reparten entre las que sí, y por los extremos siguen con el mismo salto.
    /// </summary>
    public static NestPlan Make(PatternDocument doc, int basePieceId, IReadOnlyList<NestPart> parts, Vec2 anchor, bool removeOthers)
    {
        var sizes = doc.Sizes;
        var piece = doc.PieceOf(basePieceId);
        if (sizes.StepCount == 0) throw new ArgumentException("Solo hay una talla: pon las tallas en «Tabla de tallas».");
        if (parts.Count == 0) throw new ArgumentException("Elige la pieza de al menos otra talla.");
        if (parts.Any(p => p.PieceId == basePieceId)) throw new ArgumentException($"«{piece.Name}» ya es la de la talla base.");
        if (parts.Any(p => p.Size == sizes.BaseIndex)) throw new ArgumentException($"La talla {sizes.BaseName} es la base: ya tiene su pieza.");
        if (parts.Any(p => p.Size < 0 || p.Size >= sizes.Count) || parts.DistinctBy(p => p.Size).Count() != parts.Count || parts.DistinctBy(p => p.PieceId).Count() != parts.Count)
            throw new ArgumentException("Cada talla lleva una pieza distinta.");

        var others = new Sized?[sizes.Count];
        foreach (var part in parts) others[part.Size] = Sized.Of(doc, doc.PieceOf(part.PieceId), piece, anchor);
        var main = Sized.Of(doc, piece, piece, anchor);
        var (ring, vertexOf) = Contour(doc, piece);
        var known = others.Select(o => o is null ? null : NestMatch.Closed(RingOf(ring), RingOf(o.Sew))).ToArray();
        known[sizes.BaseIndex] = ring;
        var places = NestMatch.Fill(known);

        var batch = new EditBatch();
        foreach (var edge in piece.Edges) Follow(doc, batch, doc.LineOf(edge.LineId), places, vertexOf[edge.LineId]);

        // Líneas de dentro: la que corresponde en cada pieza, por su orden si hay las mismas o por su sitio.
        for (var i = 0; i < piece.Internals.Count; i++)
        {
            var line = doc.LineOf(piece.Internals[i].LineId);
            var poly = doc.LinePolyline(line).ToArray();
            var pairs = others.Select(o => o?.Inner(i, piece.Internals.Count, poly) is { } theirs ? NestMatch.Open(poly, theirs) : null).ToArray();
            pairs[sizes.BaseIndex] = poly;
            Follow(doc, batch, line, NestMatch.Fill(pairs), Indexes(doc, line, poly));
        }

        Vec2[]? Dot(int index, Func<Sized, IReadOnlyList<Vec2>> dots)
        {
            var count = dots(main).Count;
            var at = others.Select(o => o is not null && dots(o) is var d && d.Count == count ? new[] { d[index] } : null).ToArray();
            at[sizes.BaseIndex] = [dots(main)[index]];
            return at.Count(a => a is not null) < 2 ? null : [.. NestMatch.Fill(at).Select(a => a[0])];
        }
        batch.ReplacedPieces.Add(piece.WithDrills([.. piece.Drills.Select((d, i) => d with { Grade = Dot(i, s => s.Drills) is { } at ? StepsOf(at, sizes) : null })])
            .WithNotches([.. piece.Notches.Select(n => n with { Grade = null })]));

        var steps = new List<Func<PatternDocument, ICommand>>();
        steps.AddRange(batch.Regraded.Keys.Where(doc.PointRules.ContainsKey).Select<int, Func<PatternDocument, ICommand>>(id => _ => new UnlinkGradeRuleCommand(id)));
        steps.Add(_ => new ApplyEditCommand("Montar escalado", _ => batch));
        for (var i = 0; i < piece.Notches.Count; i++)
        {
            var index = i;
            if (Dot(i, s => s.Notches) is { } at) steps.Add(d => NotchTo(d, basePieceId, index, at) ?? Nothing());
        }
        if (removeOthers)
            foreach (var part in parts)
                steps.AddRange(Removal(doc, part.PieceId));

        var command = new SequenceCommand("Montar escalado", [.. steps]);
        return new NestPlan(command, Check(doc, basePieceId, command, others));
    }

    /// <summary>El piquete, en cada talla, en el sitio de su línea más cercano a ese punto; null si ya cae ahí él solo.</summary>
    internal static ICommand? NotchTo(PatternDocument doc, int pieceId, int index, IReadOnlyList<Vec2> places)
    {
        var line = doc.LineOf(doc.PieceOf(pieceId).Notches[index].LineId);
        var alongs = places.Select((p, k) => Polyline.Closest(doc.ForSize(k).LinePolyline(line), p).Along).ToArray();
        var given = Enumerable.Range(0, places.Count).Select(k => doc.ForSize(k).PieceOf(pieceId).Notches[index].AlongMm).ToArray();
        if (alongs.Zip(given).All(p => Math.Abs(p.First - p.Second) < 0.3)) return null;
        return new GradeNotchCommand(pieceId, index, new NotchGrade(false, [.. alongs.Zip(alongs.Skip(1)).Select(p => Math.Round(p.Second - p.First, 6))]));
    }

    /// <summary>Regla de un punto según dónde está en cada talla; null si no se mueve.</summary>
    internal static Vec2[]? StepsOf(IReadOnlyList<Vec2> places, SizeTable sizes)
    {
        var from = places[sizes.BaseIndex];
        Vec2[] steps = [.. Grading.FromTotals([.. places.Select(p => p - from)], sizes).Select(s => new Vec2(Math.Round(s.X, 6) + 0.0, Math.Round(s.Y, 6) + 0.0))];
        return steps.All(s => s.Length < 1e-4) ? null : steps;
    }

    private static ICommand Nothing() => new ApplyEditCommand("", _ => new EditBatch());

    private static Ring RingOf(IReadOnlyList<Vec2> points) => new(points, NestMatch.CornersOf(points, 12));

    /// <summary>Lo que se necesita de una pieza, ya apilada sobre la de la talla base y con el hilo en la misma dirección.</summary>
    private sealed record Sized(Vec2[] Sew, IReadOnlyList<Vec2[]> Lines, IReadOnlyList<Vec2> Drills, IReadOnlyList<Vec2> Notches)
    {
        public static Sized Of(PatternDocument doc, PieceEntity piece, PieceEntity onto, Vec2 anchor)
        {
            var turn = Affine2.Identity;
            if (piece.Id != onto.Id)
            {
                var (a, b) = (piece.GrainEnd - piece.GrainStart, onto.GrainEnd - onto.GrainStart);
                var angle = Math.Atan2(b.Y, b.X) - Math.Atan2(a.Y, a.X);
                angle -= 2 * Math.PI * Math.Round(angle / (2 * Math.PI));
                // Un hilo pintado al revés (de abajo a arriba o de arriba abajo) es el mismo hilo.
                if (Math.Abs(angle) > Math.PI * 0.75) angle -= Math.Sign(angle) * Math.PI;
                if (Math.Abs(angle) > 0.005) turn = Affine2.Rotation(Vec2.Zero, angle);
            }
            Vec2[] sew = [.. Contour(doc, piece).Points.Select(turn.Apply)];
            var move = turn.Then(Affine2.Translation(At(Contour(doc, onto).Points, anchor) - At(sew, anchor)));
            return new Sized([.. Contour(doc, piece).Points.Select(move.Apply)],
                [.. piece.Internals.Select(i => doc.LinePolyline(doc.LineOf(i.LineId)).Select(move.Apply).ToArray())],
                [.. piece.Drills.Select(d => move.Apply(d.Position))],
                [.. piece.Notches.Select(n => move.Apply(Polyline.AtDistance(doc.LinePolyline(doc.LineOf(n.LineId)), n.AlongMm).Point))]);
        }

        private static Vec2 At(IReadOnlyList<Vec2> pts, Vec2 anchor)
        {
            var (min, max) = (new Vec2(pts.Min(p => p.X), pts.Min(p => p.Y)), new Vec2(pts.Max(p => p.X), pts.Max(p => p.Y)));
            return new Vec2(min.X + (max.X - min.X) * anchor.X, min.Y + (max.Y - min.Y) * anchor.Y);
        }

        public Vec2[]? Inner(int index, int count, IReadOnlyList<Vec2> near)
        {
            if (Lines.Count == count) return Lines[index];
            static Vec2 Middle(IReadOnlyList<Vec2> p) => (p[0] + p[^1]) * 0.5;
            return Lines.Where(l => Middle(l).DistanceTo(Middle(near)) < 40).MinBy(l => Middle(l).DistanceTo(Middle(near)));
        }
    }

    /// <summary>Contorno de costura con todos los puntos de sus curvas y, de cada línea, en qué sitio del contorno está cada uno de sus puntos.</summary>
    private static (Vec2[] Points, Dictionary<int, int[]> VertexOf) Contour(PatternDocument doc, PieceEntity piece)
    {
        var points = new List<Vec2>();
        var starts = new List<(int LineId, bool Reversed, int Start, int Count, int[] Own)>();
        foreach (var e in piece.Edges)
        {
            var line = doc.LineOf(e.LineId);
            var poly = doc.LinePolyline(line);
            starts.Add((e.LineId, e.Reversed, points.Count, poly.Count, Indexes(doc, line, poly)));
            points.AddRange((e.Reversed ? poly.Reverse() : poly).Take(poly.Count - 1));
        }
        var n = points.Count;
        return ([.. points], starts.ToDictionary(s => s.LineId, s => s.Own.Select(i => (s.Start + (s.Reversed ? s.Count - 1 - i : i)) % n).ToArray()));
    }

    /// <summary>En qué sitio de su dibujo está cada punto de la línea.</summary>
    private static int[] Indexes(PatternDocument doc, LineEntity line, IReadOnlyList<Vec2> poly)
    {
        var result = new int[line.PointIds.Count];
        var at = 0;
        for (var v = 0; v < result.Length; v++)
        {
            var p = doc.PointOf(line.PointIds[v]).Position;
            if (v == result.Length - 1)
            {
                result[v] = poly.Count - 1;
                break;
            }
            while (at < poly.Count - 1 && !poly[at].NearlyEquals(p, 1e-6)) at++;
            if (at == poly.Count - 1) at = Enumerable.Range(0, poly.Count).MinBy(i => poly[i].DistanceTo(p));
            result[v] = at;
        }
        return result;
    }

    /// <summary>
    /// Los puntos de la línea se mueven con las tallas. Si con los que tiene la curva no sale igual en alguna, se añaden los justos.
    /// <paramref name="own"/>: sitio de cada punto de la línea en <paramref name="places"/>.
    /// </summary>
    private static void Follow(PatternDocument doc, EditBatch batch, LineEntity line, IReadOnlyList<Vec2[]> places, int[] own)
    {
        var n = places[0].Length;
        var sizes = doc.Sizes;
        for (var v = 0; v < own.Length; v++) batch.Regraded[line.PointIds[v]] = StepsOf([.. places.Select(p => p[own[v]])], sizes);
        var (ids, corners) = (new List<int> { line.PointIds[0] }, new List<int>());
        var added = false;
        int[] cuts = [0, .. line.Corners.Order(), own.Length - 1];
        for (var c = 0; c + 1 < cuts.Length; c++)
        {
            var (first, last) = (cuts[c], cuts[c + 1]);
            var (from, to) = (own[first], own[last]);
            // El tramo, en el sentido de la línea (puede ir al revés que el contorno y pasar por su principio).
            var ahead = own.Length == 1 || Ahead(own, first, last, n);
            var run = new List<int> { from };
            for (var i = from; i != to;) run.Add(i = ahead ? (i + 1) % n : (i - 1 + n) % n);
            int[] keep = [.. Enumerable.Range(first, last - first + 1).Select(v => run.IndexOf(own[v])).Distinct().Order()];
            var part = places.Select(p => (IReadOnlyList<Vec2>)[.. run.Select(i => p[i])]).ToArray();
            foreach (var i in CurveFit.Vertices(part, keep, CurveToleranceMm).Skip(1))
            {
                var mine = Enumerable.Range(first + 1, last - first).FirstOrDefault(v => own[v] == run[i], -1);
                if (mine >= 0)
                {
                    ids.Add(line.PointIds[mine]);
                    if (mine == last && c + 2 < cuts.Length) corners.Add(ids.Count - 1);
                    continue;
                }
                var id = batch.NewId(doc);
                batch.AddedPoints.Add((id, places[sizes.BaseIndex][run[i]], StepsOf([.. places.Select(p => p[run[i]])], sizes)));
                ids.Add(id);
                added = true;
            }
        }
        if (added) batch.ReplacedLines.Add(line.WithPoints(ids, corners));
    }

    /// <summary>¿El tramo va en el sentido en que se recorren los puntos? Se mira en todos los puntos de la línea.</summary>
    private static bool Ahead(int[] own, int first, int last, int n)
    {
        var forward = 0;
        for (var v = 0; v + 1 < own.Length; v++) forward += (own[v + 1] - own[v] + n) % n;
        // Yendo hacia delante, la línea entera da como mucho una vuelta.
        return forward < n || (own.Length == 2 && forward == n);
    }

    /// <summary>Pasos para quitar una pieza con sus líneas y sus puntos, menos los que use otra cosa.</summary>
    private static IEnumerable<Func<PatternDocument, ICommand>> Removal(PatternDocument doc, int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        int[] lines = [.. piece.Edges.Select(e => e.LineId), .. piece.Internals.Select(i => i.LineId)];
        int[] points = [.. lines.SelectMany(l => doc.LineOf(l).PointIds).Distinct()];
        yield return _ => new DeletePieceCommand(pieceId);
        foreach (var id in lines.Distinct())
            yield return d => d.FindLine(id) is null || d.Pieces.Any(p => p.Edges.Any(e => e.LineId == id) || p.Internals.Any(i => i.LineId == id)) ? Nothing() : new DeleteLineCommand(id);
        foreach (var id in points)
            yield return d => d.FindPoint(id) is null || d.Lines.Any(l => l.PointIds.Contains(id)) ? Nothing() : new DeletePointCommand(id);
    }

    /// <summary>Se hace en una copia y se compara cada talla con su pieza suelta.</summary>
    private static List<string> Check(PatternDocument doc, int pieceId, ICommand command, IReadOnlyList<Sized?> others)
    {
        var copy = doc.CloneForPreview();
        command.Do(copy);
        var warnings = new List<string>();
        for (var k = 0; k < others.Count; k++)
        {
            if (others[k] is not { } other) continue;
            var sized = copy.ForSize(k);
            var made = sized.PieceSewLine(sized.PieceOf(pieceId));
            var apart = LineParts.Deviation([.. made, made[0]], [.. other.Sew, other.Sew[0]]);
            if (apart > 1.5) warnings.Add($"La talla {doc.Sizes.Names[k]} no casa bien: se separa hasta {(apart / 10).ToString("0.0", CultureInfo.GetCultureInfo("es-ES"))} cm de su pieza. ¿Tiene las mismas esquinas?");
        }
        return warnings;
    }

    // ── Adivinar qué pieza es cada talla ─────────────────────────────────

    /// <summary>
    /// Qué piezas de la mesa parecen la misma en otras tallas: por la talla que llevan en el nombre («Delantero 42», «Delantero T42») o,
    /// si no la llevan, por la forma y ordenadas por tamaño a los lados de la base.
    /// </summary>
    public static IReadOnlyList<NestPart> Suggest(PatternDocument doc, int basePieceId)
    {
        var piece = doc.PieceOf(basePieceId);
        var sizes = doc.Sizes;
        var (root, _) = Split(piece.Name, sizes);
        var others = doc.PiecesOnTable.Where(p => p.Id != basePieceId).Select(p => (p.Id, Name: Split(p.Name, sizes))).ToArray();
        var named = others.Where(o => o.Name.Size is int k && k != sizes.BaseIndex && string.Equals(o.Name.Root, root, StringComparison.CurrentCultureIgnoreCase))
            .Select(o => new NestPart(o.Name.Size!.Value, o.Id)).DistinctBy(p => p.Size).OrderBy(p => p.Size).ToArray();
        if (named.Length > 0) return named;

        // Por la forma: la misma cantidad de esquinas, de un tamaño parecido y con las mismas proporciones.
        (double Area, double Shape, int Corners) Look(int id)
        {
            var sew = Contour(doc, doc.PieceOf(id)).Points;
            var (w, h) = (sew.Max(p => p.X) - sew.Min(p => p.X), sew.Max(p => p.Y) - sew.Min(p => p.Y));
            return (Math.Abs(Polygon.SignedArea(sew)), w / Math.Max(h, 1e-6), NestMatch.CornersOf(sew, 25).Length);
        }
        var mine = Look(basePieceId);
        var alike = others.Where(o => o.Name.Size is null).Select(o => (o.Id, Look: Look(o.Id)))
            .Where(o => o.Look.Corners == mine.Corners && o.Look.Area / mine.Area is > 0.6 and < 1.65 && o.Look.Shape / mine.Shape is > 0.85 and < 1.18).ToArray();
        var below = alike.Where(o => o.Look.Area < mine.Area * 0.999).OrderByDescending(o => o.Look.Area).Select((o, i) => new NestPart(sizes.BaseIndex - 1 - i, o.Id));
        var above = alike.Where(o => o.Look.Area > mine.Area * 1.001).OrderBy(o => o.Look.Area).Select((o, i) => new NestPart(sizes.BaseIndex + 1 + i, o.Id));
        return [.. below.Concat(above).Where(p => p.Size >= 0 && p.Size < sizes.Count).OrderBy(p => p.Size)];
    }

    /// <summary>El nombre sin la talla, y la talla que lleva (sola, o con una T delante) al principio o al final.</summary>
    private static (string Root, int? Size) Split(string name, SizeTable sizes)
    {
        var words = name.Split([' ', '_', '-', '.', '·', '(', ')'], StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var at in new[] { words.Count - 1, 0 })
        {
            if (at < 0) continue;
            for (var k = 0; k < sizes.Regular; k++)
                if (string.Equals(words[at], sizes.Names[k], StringComparison.OrdinalIgnoreCase) || string.Equals(words[at], "T" + sizes.Names[k], StringComparison.OrdinalIgnoreCase))
                {
                    words.RemoveAt(at);
                    if (words.Count > 0 && string.Equals(words[^1], "talla", StringComparison.OrdinalIgnoreCase)) words.RemoveAt(words.Count - 1);
                    return (string.Join(" ", words), k);
                }
        }
        return (string.Join(" ", words), null);
    }
}
