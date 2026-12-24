using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Construction;

/// <summary>Una línea elegida para calcar y dónde se ha hecho clic en ella: ese trozo es el que se queda.</summary>
public readonly record struct TracePick(int LineId, Vec2 At);

/// <summary>Cómo sale la pieza calcada.</summary>
/// <param name="Internals">Líneas de dentro que se copian.</param>
/// <param name="Fold">La primera línea elegida es el lomo: la pieza sale simétrica.</param>
/// <param name="DrawnIsCut">Las líneas elegidas son el corte (si no, la costura).</param>
/// <param name="SeamMm">Margen de las líneas que no son del contorno de otra pieza.</param>
public sealed record TraceOptions(IReadOnlyList<int> Internals, bool Fold, bool DrawnIsCut, double SeamMm, string? Name = null, bool AddToModel = false);

/// <summary>Un trozo del contorno calcado: de qué línea es, desde dónde hasta dónde (mm desde su inicio) y si se recorre al revés.</summary>
public readonly record struct TracePart(int LineId, double From, double To, bool Reversed);

/// <summary>El contorno que forman las líneas elegidas, con cada una recortada donde cruza a la siguiente.</summary>
public sealed record TraceRoute(IReadOnlyList<TracePart> Parts, IReadOnlyList<Vec2> Outline);

/// <summary>
/// Crear trazo (0.53; en AccuMark «Create Trace» y «Draft Trace»): una pieza nueva calcada de las líneas que se elijan, de una o de varias piezas o
/// sueltas. No hace falta que acaben justas: se recortan donde se cruzan, y un hueco pequeño se cierra con una recta. Las líneas nuevas son copias, así
/// que el molde no cambia.
/// </summary>
public static class Tracing
{
    /// <summary>Hueco entre dos líneas que se cierra solo (mm).</summary>
    public const double GapMm = 5;

    /// <summary>Por debajo de esto, dos extremos son el mismo punto (mm).</summary>
    private const double JoinMm = 0.5;

    /// <summary>Dónde se tocan (o casi) dos de las líneas elegidas.</summary>
    private readonly record struct Meeting(int A, double AlongA, int B, double AlongB, double Gap);

    // ---------- Buscar el contorno ----------

    /// <summary>
    /// El contorno que forman esas líneas, elegidas en cualquier orden, o null si no lo cierran. <paramref name="loose"/>: los extremos que no llegan a
    /// ninguna otra de las elegidas.
    /// </summary>
    public static TraceRoute? Find(PatternDocument doc, IReadOnlyList<TracePick> picks, out IReadOnlyList<Vec2> loose)
    {
        loose = [];
        if (picks.Count == 0) return null;
        var polys = picks.Select(p => doc.LinePolyline(doc.LineOf(p.LineId))).ToArray();
        var lengths = polys.Select(Polyline.Length).ToArray();
        var clicks = picks.Select((p, i) => Polyline.Closest(polys[i], p.At).Along).ToArray();
        if (picks.Count == 1 && polys[0][0].DistanceTo(polys[0][^1]) <= JoinMm && lengths[0] > 1)
        {
            var only = new TracePart(picks[0].LineId, 0, lengths[0], false);
            return new TraceRoute([only], Outline(doc, [only]));
        }
        var meetings = Meetings(polys, lengths);
        var route = Cycles(picks, lengths, clicks, meetings, keepClicked: true) ?? Cycles(picks, lengths, clicks, meetings, keepClicked: false);
        if (route is not null) return route;

        var ends = new List<Vec2>();
        for (var i = 0; i < picks.Count; i++)
        {
            var mine = meetings.Where(m => m.A == i).Select(m => m.AlongA).Concat(meetings.Where(m => m.B == i).Select(m => m.AlongB)).ToArray();
            if (!mine.Any(a => a <= clicks[i] + JoinMm)) ends.Add(polys[i][0]);
            if (!mine.Any(a => a >= clicks[i] - JoinMm)) ends.Add(polys[i][^1]);
        }
        loose = ends;
        return null;

        TraceRoute? Cycles(IReadOnlyList<TracePick> chosen, double[] length, double[] click, IReadOnlyList<Meeting> all, bool keepClicked)
        {
            foreach (var parts in Search(chosen, length, click, all, keepClicked))
            {
                var outline = Outline(doc, parts);
                if (Math.Abs(Polygon.SignedArea(outline)) >= 1 && !PieceCheck.SelfCrossing([.. outline, outline[0]])) return new TraceRoute(parts, outline);
            }
            return null;
        }
    }

    /// <summary>Todos los sitios donde dos líneas se cruzan, se tocan o se quedan a menos de <see cref="GapMm"/>.</summary>
    private static List<Meeting> Meetings(IReadOnlyList<Vec2>[] polys, double[] lengths)
    {
        var all = new List<Meeting>();
        for (var i = 0; i < polys.Length; i++)
            for (var j = i + 1; j < polys.Length; j++)
            {
                var found = Polyline.Intersections(polys[i], polys[j])
                    .Select(p => new Meeting(i, Polyline.Closest(polys[i], p).Along, j, Polyline.Closest(polys[j], p).Along, 0)).ToList();
                foreach (var (end, along) in new[] { (polys[i][0], 0.0), (polys[i][^1], lengths[i]) })
                    if (Polyline.Closest(polys[j], end) is var near && near.Distance <= GapMm) found.Add(new Meeting(i, along, j, near.Along, near.Distance));
                foreach (var (end, along) in new[] { (polys[j][0], 0.0), (polys[j][^1], lengths[j]) })
                    if (Polyline.Closest(polys[i], end) is var near && near.Distance <= GapMm) found.Add(new Meeting(i, near.Along, j, along, near.Distance));
                // El mismo encuentro sale varias veces (el cruce y las puntas que se pasan un poco): vale el más justo.
                var kept = new List<Meeting>();
                foreach (var m in found.OrderBy(m => m.Gap <= 1e-6 ? 0 : m.Gap))
                    if (!kept.Any(k => Math.Abs(k.AlongA - m.AlongA) <= 2 * GapMm && Math.Abs(k.AlongB - m.AlongB) <= 2 * GapMm)) kept.Add(m);
                all.AddRange(kept);
            }
        return all;
    }

    /// <summary>
    /// Las vueltas que pasan una vez por cada línea, de la más corta a la más larga: en cada una se entra por un encuentro y se sale por otro. Con
    /// <paramref name="keepClicked"/>, el trozo que se queda es el del clic.
    /// </summary>
    private static IEnumerable<IReadOnlyList<TracePart>> Search(IReadOnlyList<TracePick> picks, double[] lengths, double[] clicks, IReadOnlyList<Meeting> meetings, bool keepClicked)
    {
        var n = picks.Count;
        if (n < 2) return [];
        var from = new List<(double Along, int To, double ToAlong)>[n];
        for (var i = 0; i < n; i++)
            from[i] = [.. meetings.Where(m => m.A == i).Select(m => (m.AlongA, m.B, m.AlongB)).Concat(meetings.Where(m => m.B == i).Select(m => (m.AlongB, m.A, m.AlongA)))
                .OrderBy(x => Math.Abs(x.Item1 - clicks[i]))];
        if (from.Any(f => f.Count == 0)) return [];

        var found = new List<(double Length, IReadOnlyList<TracePart> Parts)>();
        var order = new List<TracePart>();
        var used = new bool[n];
        var (steps, startsAt) = (0, 0.0);
        foreach (var first in from[0])
        {
            // La vuelta empieza al salir de la primera línea; hacia un lado basta, el otro da la misma al revés.
            if (keepClicked && first.Along < clicks[0] - JoinMm) continue;
            startsAt = first.Along;
            used[0] = true;
            Follow(first.To, first.ToAlong, 0);
            used[0] = false;
        }
        return found.OrderBy(f => f.Length).Select(f => f.Parts);

        void Follow(int line, double entry, double length)
        {
            if (++steps > 200_000 || found.Count > 500) return;
            if (line == 0)
            {
                if (used.All(u => u) && Part(0, entry, startsAt) is { } closing) found.Add((length + Math.Abs(startsAt - entry), [closing, .. order]));
                return;
            }
            if (used[line]) return;
            used[line] = true;
            foreach (var exit in from[line])
            {
                if (Part(line, entry, exit.Along) is not { } part) continue;
                order.Add(part);
                Follow(exit.To, exit.ToAlong, length + Math.Abs(exit.Along - entry));
                order.RemoveAt(order.Count - 1);
            }
            used[line] = false;
        }

        TracePart? Part(int line, double entry, double exit)
        {
            var (a, b) = (Math.Min(entry, exit), Math.Max(entry, exit));
            if (b - a <= JoinMm) return null;
            if (keepClicked && (a > clicks[line] + JoinMm || b < clicks[line] - JoinMm)) return null;
            return new TracePart(picks[line].LineId, a, b, exit < entry);
        }
    }

    private static List<Vec2> Outline(PatternDocument doc, IReadOnlyList<TracePart> parts)
    {
        var outline = new List<Vec2>();
        foreach (var part in parts)
        {
            var poly = doc.LinePolyline(doc.LineOf(part.LineId));
            var piece = Polyline.Split(Polyline.Split(poly, part.To).First, part.From).Second;
            foreach (var p in part.Reversed ? piece.Reverse() : piece)
                if (outline.Count == 0 || outline[^1].DistanceTo(p) > 1e-6) outline.Add(p);
        }
        if (outline.Count > 1 && outline[^1].DistanceTo(outline[0]) <= 1e-6) outline.RemoveAt(outline.Count - 1);
        return outline;
    }

    // ---------- Crear la pieza ----------

    /// <summary>La pieza calcada, corrida <paramref name="move"/> desde el sitio de donde sale.</summary>
    public static ICommand Create(PatternDocument doc, IReadOnlyList<TracePick> picks, TraceOptions options, Vec2 move)
    {
        if (picks.Count == 0) throw new ArgumentException("Elige las líneas del contorno de la pieza.");
        if (picks.Select(p => p.LineId).Distinct().Count() != picks.Count) throw new ArgumentException("Has elegido una línea dos veces.");
        if (options.Internals.Any(i => picks.Any(p => p.LineId == i))) throw new ArgumentException("Una línea no puede ser a la vez del contorno e interna.");
        if (options.Internals.Distinct().Count() != options.Internals.Count) throw new ArgumentException("Has elegido una línea interna dos veces.");
        if (PieceEntity.ValidateSeam(options.SeamMm) is { } seamError) throw new ArgumentException(seamError);
        if (!string.IsNullOrWhiteSpace(options.Name) && PieceEntity.ValidateName(options.Name) is { } nameError) throw new ArgumentException(nameError);
        if (Find(doc, picks, out var loose) is not { } route)
            throw new ArgumentException(loose.Count > 0
                ? "Las líneas elegidas no cierran el contorno: hay un hueco entre ellas. Elige las que faltan."
                : "Las líneas elegidas no cierran un contorno que pase por todas: quita la que sobre o elige la que falte.");

        var parts = route.Parts;
        var copies = new int[parts.Count];
        var inside = new int[options.Internals.Count];
        var contour = new List<int>();
        var notches = new List<Notch>();
        CreatePieceCommand? create = null;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            // Copias enteras de las líneas, ya en su sitio.
            _ => Edit(d =>
            {
                var batch = new EditBatch();
                for (var i = 0; i < parts.Count; i++) copies[i] = Copy(d, batch, parts[i].LineId, move);
                for (var i = 0; i < inside.Length; i++) inside[i] = Copy(d, batch, options.Internals[i], move);
                return batch;
            }),
        };
        // Cada una, recortada en los cruces.
        for (var i = 0; i < parts.Count; i++)
        {
            var index = i;
            steps.Add(_ => Edit(d =>
            {
                var batch = new EditBatch();
                var line = d.LineOf(copies[index]);
                var (from, to) = (parts[index].From, parts[index].To);
                var length = d.LineLength(line);
                if (from <= LineEdits.SameSpotMm && to >= length - LineEdits.SameSpotMm) return batch;
                LineRecut.Between(d, batch, line, Math.Max(0, from), Math.Min(length, to));
                LineRecut.DropUnused(d, batch, line.PointIds);
                return batch;
            }));
        }
        steps.Add(_ => Edit(d => Join(d, doc, parts, copies, move, contour)));
        steps.Add(_ => create = new CreatePieceCommand(contour, string.IsNullOrWhiteSpace(options.Name) ? null : options.Name.Trim(), options.SeamMm));
        steps.Add(_ => Edit(d =>
        {
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(Dress(d, doc, d.PieceOf(create!.CreatedId), parts, copies, inside, options, move));
            return batch;
        }));
        steps.Add(d => PieceMaking.FitGrain(d, create!.CreatedId));
        if (options.Fold) steps.Add(d => PieceEdits.MakeMirrored(d, create!.CreatedId, copies[parts.ToList().FindIndex(p => p.LineId == picks[0].LineId)], MirrorNotches.None));
        if (options.DrawnIsCut) steps.Add(d => SeamEdits.DrawnIsCut(d, create!.CreatedId, null));
        if (options.AddToModel) steps.Add(d => PieceMaking.AddToModel(d, create!.CreatedId));
        return new SequenceCommand("Crear trazo", [.. steps]);
    }

    private static ApplyEditCommand Edit(Func<PatternDocument, EditBatch> build) => new("Crear trazo", build);

    /// <summary>Copia de la línea entera, con sus propios puntos, su escalado y su nombre.</summary>
    private static int Copy(PatternDocument d, EditBatch batch, int lineId, Vec2 move)
    {
        var line = d.LineOf(lineId);
        var map = new Dictionary<int, int>();
        foreach (var id in line.PointIds.Distinct())
        {
            var p = d.PointOf(id);
            map[id] = batch.NewId(d);
            batch.AddedPoints.Add((map[id], p.Position + move, p.Grade));
            batch.PointInfos[map[id]] = d.InfoOfPoint(id);
            batch.Turned[map[id]] = (id, v => v);
        }
        var copy = new LineEntity(batch.NewId(d), line.PointIds.Select(id => map[id]).ToArray(), line.Kind, line.Corners, line.Name, line.Label);
        batch.AddedLines.Add(copy);
        return copy.Id;
    }

    /// <summary>Une cada trozo con el siguiente: los dos extremos pasan a ser el mismo punto, o se cierra el hueco con una recta.</summary>
    private static EditBatch Join(PatternDocument d, PatternDocument source, IReadOnlyList<TracePart> parts, int[] copies, Vec2 move, List<int> contour)
    {
        var batch = new EditBatch();
        var map = new Dictionary<int, int>();
        contour.Clear();
        int End(int k, bool last)
        {
            var line = d.LineOf(copies[k]);
            return last != parts[k].Reversed ? line.EndPointId : line.StartPointId;
        }
        // Un extremo sin recortar es un punto que ya estaba: manda sobre el que sale de recortar.
        bool Own(int k, bool last)
        {
            var part = parts[k];
            return last != part.Reversed ? part.To >= source.LineLength(source.LineOf(part.LineId)) - LineEdits.SameSpotMm : part.From <= LineEdits.SameSpotMm;
        }
        for (var k = 0; k < parts.Count; k++)
        {
            var next = (k + 1) % parts.Count;
            contour.Add(copies[k]);
            var (a, b) = (End(k, last: true), End(next, last: false));
            if (a == b) continue;
            if (d.PointOf(a).Position.DistanceTo(d.PointOf(b).Position) > JoinMm)
            {
                var bridge = new LineEntity(batch.NewId(d), a, b);
                batch.AddedLines.Add(bridge);
                contour.Add(bridge.Id);
                continue;
            }
            var (kept, dropped) = Own(k, last: true) || !Own(next, last: false) ? (a, b) : (b, a);
            map[dropped] = kept;
            batch.RemovedPoints.Add(dropped);
            if (!Own(k, last: true) && !Own(next, last: false)) batch.Regraded[kept] = CrossingGrade(source, parts[k].LineId, parts[next].LineId, d.PointOf(kept).Position - move);
        }
        foreach (var id in copies)
        {
            var line = d.LineOf(id);
            var ids = line.PointIds.Select(p => map.GetValueOrDefault(p, p)).ToArray();
            if (!ids.SequenceEqual(line.PointIds)) batch.ReplacedLines.Add(line.WithPoints(ids, line.Corners));
        }
        return batch;
    }

    /// <summary>Lo que crece el cruce de dos líneas: dónde se cruzan de verdad en cada talla.</summary>
    private static IReadOnlyList<Vec2>? CrossingGrade(PatternDocument doc, int a, int b, Vec2 at)
    {
        if (new[] { a, b }.SelectMany(id => doc.LineOf(id).PointIds).All(id => doc.PointOf(id).Grade is null)) return null;
        var totals = new Vec2[doc.Sizes.Count];
        for (var k = 0; k < totals.Length; k++)
        {
            if (k == doc.Sizes.BaseIndex) continue;
            var sized = doc.ForSize(k);
            var hits = Polyline.Intersections(LineRecut.Extended(sized.LinePolyline(sized.LineOf(a))), LineRecut.Extended(sized.LinePolyline(sized.LineOf(b))));
            // Si en una talla no llegan a cruzarse, el punto se queda donde en la base.
            totals[k] = hits.Count == 0 ? Vec2.Zero : hits.MinBy(h => h.DistanceTo(at)) - at;
        }
        return totals.All(t => t.Length < 1e-9) ? null : Grading.FromTotals(totals, doc.Sizes);
    }

    /// <summary>Márgenes, piquetes, pinzas, líneas de dentro e hilo, como en las piezas de donde salen las líneas.</summary>
    private static PieceEntity Dress(PatternDocument d, PatternDocument source, PieceEntity piece, IReadOnlyList<TracePart> parts, int[] copies, int[] inside, TraceOptions options, Vec2 move)
    {
        var seams = piece.SeamMm.ToArray();
        var notches = new List<Notch>();
        PieceEntity? OwnerOf(int lineId) => source.PiecesInUse.FirstOrDefault(p => p.UsesLine(lineId));
        for (var k = 0; k < parts.Count; k++)
        {
            var part = parts[k];
            if (OwnerOf(part.LineId) is not { } owner) continue;
            var edge = piece.EdgeIndexOf(copies[k]);
            // El lomo de una pieza simétrica no lleva margen; aquí puede ser un borde normal.
            if (owner.MirrorLineId != part.LineId) seams[edge] = owner.SeamMm[owner.EdgeIndexOf(part.LineId)];
            foreach (var n in owner.Notches.Where(n => n.LineId == part.LineId && n.AlongMm >= part.From - 1e-6 && n.AlongMm <= part.To + 1e-6))
                notches.Add(n with { LineId = copies[k], AlongMm = Math.Clamp(n.AlongMm - part.From, 0, part.To - part.From), CrossLineId = 0 });
        }
        var lines = parts.Select((p, k) => (p.LineId, Copy: copies[k], Whole: p.From <= LineEdits.SameSpotMm && p.To >= source.LineLength(source.LineOf(p.LineId)) - LineEdits.SameSpotMm))
            .Where(x => x.Whole).ToDictionary(x => x.LineId, x => x.Copy);
        var darts = new List<Dart>();
        foreach (var dart in source.PiecesInUse.SelectMany(p => p.Darts))
        {
            if (!lines.TryGetValue(dart.LegALineId, out var legA) || !lines.TryGetValue(dart.LegBLineId, out var legB)) continue;
            int[] shared = [.. new[] { d.LineOf(legA).StartPointId, d.LineOf(legA).EndPointId }.Intersect([d.LineOf(legB).StartPointId, d.LineOf(legB).EndPointId])];
            if (shared.Length == 1) darts.Add(dart with { ApexPointId = shared[0], LegALineId = legA, LegBLineId = legB });
        }
        var made = piece.WithSeams(seams).WithNotches(notches).WithDarts(darts).WithInternals([.. inside.Select(id => new InternalLine(id, false))]);
        // El hilo, con la dirección de la pieza de la que sale la primera línea; si es suelta, horizontal.
        var first = parts.Select(p => OwnerOf(p.LineId)).OfType<PieceEntity>().FirstOrDefault();
        if (first is null || (first.GrainEnd - first.GrainStart).Length < 1) return made;
        var sew = d.PieceSewLine(piece);
        var center = new Vec2((sew.Min(p => p.X) + sew.Max(p => p.X)) / 2, (sew.Min(p => p.Y) + sew.Max(p => p.Y)) / 2);
        var half = (first.GrainEnd - first.GrainStart) * 0.5;
        return made.WithGrain(center - half, center + half);
    }
}
