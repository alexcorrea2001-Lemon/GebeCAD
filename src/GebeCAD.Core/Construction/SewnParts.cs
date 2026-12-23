using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Qué se saca de unas costuras medidas.</summary>
public enum StripKind
{
    /// <summary>Tira recta: vivo, cinta, puño o cuello de punto.</summary>
    Binding,

    /// <summary>Volante recto, más largo que la costura para fruncirlo.</summary>
    GatheredRuffle,

    /// <summary>Volante de capa: la costura va por la curva de dentro y el vuelo cae solo, sin fruncir.</summary>
    CircularRuffle,
}

/// <summary>
/// Ancho y forma de la tira. <c>Percent</c>: su largo respecto a lo medido (100 = igual; 90, un punto que se estira; 180, para fruncir).
/// <c>Degrees</c>: lo que da la vuelta el volante de capa (más grados, más vuelo).
/// </summary>
public sealed record StripOptions(StripKind Kind, double WidthMm)
{
    public double Percent { get; init; } = 100;
    public double Degrees { get; init; } = 180;

    /// <summary>Número del piquete que marca cada unión y cada piquete de las costuras; null, sin piquetes.</summary>
    public int? NotchType { get; init; }

    public bool Bias { get; init; }
    public double SeamMm { get; init; } = PieceEntity.DefaultSeamMm;
}

/// <summary>0.47: piezas que salen de otras: tira o vivo (en AccuMark, «Create Binding»), volante («Ruffle») y entretela («Fusible»).</summary>
public static class SewnParts
{
    private const double CurveToleranceMm = 0.2;

    // ---------- Tira y volantes ----------

    /// <summary>Largo de las costuras elegidas y dónde caen sus uniones y sus piquetes, en cada talla.</summary>
    private static (double[] Length, double[][] Marks) Measured(PatternDocument doc, IReadOnlyList<int> lineIds)
    {
        var parts = CurveReshape.Parts(doc, lineIds);
        var (lengths, marks) = (new double[doc.Sizes.Count], new double[doc.Sizes.Count][]);
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var sized = doc.ForSize(k);
            var (walked, at) = (0.0, new List<double>());
            foreach (var part in parts)
            {
                if (walked > 0) at.Add(walked);
                var length = sized.LineLength(sized.LineOf(part.LineId));
                if (sized.Pieces.FirstOrDefault(p => p.UsesLine(part.LineId)) is { } piece)
                    foreach (var n in piece.Notches.Where(n => n.LineId == part.LineId)) at.Add(walked + (part.Reversed ? length - n.AlongMm : n.AlongMm));
                walked += length;
            }
            (lengths[k], marks[k]) = (walked, [.. at]);
        }
        // Los que caen en las puntas o encima de otro sobran. Se decide en la talla base y vale para todas.
        var own = marks[doc.Sizes.BaseIndex];
        var keep = Enumerable.Range(0, own.Length).Where(i => own[i] > 1 && own[i] < lengths[doc.Sizes.BaseIndex] - 1 && !own.Take(i).Any(o => Math.Abs(o - own[i]) < 1)).ToArray();
        return (lengths, [.. marks.Select(m => keep.Select(i => m[i]).ToArray())]);
    }

    /// <summary>Lo que miden las costuras elegidas en la talla base.</summary>
    public static double LengthOf(PatternDocument doc, IReadOnlyList<int> lineIds) => CurveReshape.Length(doc, lineIds);

    /// <summary>
    /// Pieza a la medida de esas costuras (de una o varias piezas, en orden), en todas las tallas y con un piquete en cada unión y en
    /// cada piquete. <paramref name="at"/>: su esquina de abajo a la izquierda.
    /// </summary>
    public static ICommand Strip(PatternDocument doc, IReadOnlyList<int> lineIds, Vec2 at, StripOptions options, PieceNaming naming)
    {
        if (lineIds.Count == 0) throw new ArgumentException("Elige las costuras que mide la tira.");
        if (!double.IsFinite(options.WidthMm) || options.WidthMm < 3) throw new ArgumentException("Escribe el ancho (cm).");
        if (!double.IsFinite(options.Percent) || options.Percent is < 10 or > 1000) throw new ArgumentException("El largo tiene que estar entre el 10 y el 1000 % de lo que miden las costuras.");
        if (PieceEntity.ValidateSeam(options.SeamMm) is { } bad) throw new ArgumentException(bad);
        if (options.Kind == StripKind.CircularRuffle && (!double.IsFinite(options.Degrees) || options.Degrees is < 20 or > 340)) throw new ArgumentException("El volante de capa da entre 20 y 340 grados de vuelta.");
        if (options.NotchType is int type && (type < 1 || type > doc.NotchTypes.Count)) throw new ArgumentException("Ese número de piquete no está en la tabla.");
        var (lengths, marks) = Measured(doc, lineIds);
        var share = options.Kind == StripKind.CircularRuffle ? 1 : options.Percent / 100;
        if (lengths[doc.Sizes.BaseIndex] * share < 5) throw new ArgumentException("Esas costuras son demasiado cortas.");

        var standard = options.Kind == StripKind.Binding ? "Tira" : "Volante";
        var name = PieceMaking.NameOr(doc, naming, standard);
        var draw = options.Kind == StripKind.CircularRuffle ? Ring(doc, lengths, at, options) : Rectangle(doc, [.. lengths.Select(l => l * share)], at, options.WidthMm);
        CreatePieceCommand? create = null;
        var steps = new List<Func<PatternDocument, ICommand>> { _ => draw, _ => create = new CreatePieceCommand(draw.CreatedLineIds, name, options.SeamMm) };
        if (options.NotchType is int number)
            for (var i = 0; i < marks[0].Length; i++)
            {
                double[] along = [.. marks.Select(m => m[i] * share)];
                var index = i;
                steps.Add(_ => new AddNotchCommand(create!.CreatedId, draw.CreatedLineIds[0], along[doc.Sizes.BaseIndex], false, number));
                if (doc.Sizes.StepCount > 0)
                    steps.Add(_ => new GradeNotchCommand(create!.CreatedId, index, new NotchGrade(false, [.. along.Zip(along.Skip(1)).Select(p => Math.Round(p.Second - p.First, 6))])));
            }
        if (options.Bias)
            steps.Add(d =>
            {
                var center = PieceMoves.Center(d, create!.CreatedId);
                var reach = Math.Min(options.WidthMm, lengths[doc.Sizes.BaseIndex] * share) * 0.35;
                return new SetGrainCommand(create.CreatedId, center - new Vec2(reach, reach), center + new Vec2(reach, reach));
            });
        steps.Add(d => PieceMaking.FitGrain(d, create!.CreatedId));
        if (naming.AddToModel)
            steps.Add(d => options.Kind == StripKind.Binding ? PieceMaking.AddToModel(d, create!.CreatedId, "Vivo", 1500, null) : PieceMaking.AddToModel(d, create!.CreatedId));
        return new SequenceCommand(standard, [.. steps]);
    }

    private static AddGeometryCommand Rectangle(PatternDocument doc, double[] lengths, Vec2 at, double width)
    {
        Vec2[][] places = [.. lengths.Select(l => new[] { at, at + new Vec2(l, 0), at + new Vec2(l, width), at + new Vec2(0, width) })];
        var lines = new GradedLines(places, doc.Sizes, CurveToleranceMm);
        for (var i = 0; i < 4; i++) lines.Add([i, (i + 1) % 4], [0, 1], []);
        return lines.Create("Tira");
    }

    /// <summary>Trozo de corona: la curva de dentro mide lo que las costuras y la de fuera, lo que salga con ese ancho.</summary>
    private static AddGeometryCommand Ring(PatternDocument doc, double[] lengths, Vec2 at, StripOptions options)
    {
        var turn = options.Degrees * Math.PI / 180;
        // Un punto cada 25 grados como mucho: con menos la curva se aplana, y con más estorban.
        var spans = Math.Max(2, (int)Math.Ceiling(options.Degrees / 25));
        var per = spans * 4;
        Vec2[][] places = [.. lengths.Select(l =>
        {
            // Simétrico respecto a la vertical y abierto por arriba: la costura, de izquierda a derecha por debajo.
            Vec2 On(double r, int i) => new Vec2(Math.Sin(-turn / 2 + turn * i / per), -Math.Cos(-turn / 2 + turn * i / per)) * r;
            return Enumerable.Range(0, per + 1).Select(i => On(l / turn, i)).Concat(Enumerable.Range(0, per + 1).Select(i => On(l / turn + options.WidthMm, per - i))).ToArray();
        })];
        var own = places[doc.Sizes.BaseIndex];
        var shift = at - new Vec2(own.Min(p => p.X), own.Min(p => p.Y));
        foreach (var p in places) for (var i = 0; i < p.Length; i++) p[i] += shift;
        var lines = new GradedLines(places, doc.Sizes, 0.5);
        var n = per + 1;
        int[] even = [.. Enumerable.Range(0, spans + 1).Select(i => i * 4)];
        lines.Add([.. Enumerable.Range(0, n)], even, []);
        lines.Add([per, n], [0, 1], []);
        lines.Add([.. Enumerable.Range(n, n)], even, []);
        lines.Add([(2 * n) - 1, 0], [0, 1], []);
        return lines.Create("Volante");
    }

    // ---------- Entretela ----------

    /// <summary>
    /// Entretela: la pieza entera, metida <paramref name="insetMm"/> hacia dentro del corte (salvo por el lomo), o solo una franja de
    /// <paramref name="stripMm"/> de ancho a lo largo de esas costuras seguidas. Sale sin margen, con el mismo hilo y escalada.
    /// </summary>
    public static ICommand Fusible(PatternDocument doc, int pieceId, double insetMm, IReadOnlyList<int>? along, double stripMm, PieceNaming naming)
    {
        var piece = doc.PieceOf(pieceId);
        var name = PieceMaking.NameOr(doc, naming, $"Entretela {piece.Name}");
        Vec2[][] rings = [.. Enumerable.Range(0, doc.Sizes.Count).Select(k => FusibleShape(doc.ForSize(k), pieceId, insetMm, along, stripMm))];
        var ring = rings[doc.Sizes.BaseIndex];
        var ends = NestMatch.LineEnds(ring);
        Ring RingOf(IReadOnlyList<Vec2> r, IEnumerable<int> more) => new(r, [.. NestMatch.CornersOf(r, 12).Union(more).Order()]);
        Vec2[][] places = [.. rings.Select((r, k) => k == doc.Sizes.BaseIndex ? r : NestMatch.Closed(RingOf(ring, ends), RingOf(r, [])))];
        // A la entretela le sobra con medio milímetro, y así entra con pocos puntos.
        var lines = new GradedLines(places, doc.Sizes, 0.5);
        for (var c = 0; c < ends.Length; c++)
        {
            var run = new List<int> { ends[c] };
            for (var j = (ends[c] + 1) % ring.Length; j != ends[(c + 1) % ends.Length]; j = (j + 1) % ring.Length) run.Add(j);
            run.Add(ends[(c + 1) % ends.Length]);
            lines.Add(run, [0, run.Count - 1], []);
        }
        var draw = lines.Create("Entretela");
        CreatePieceCommand? create = null;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            _ => draw, _ => create = new CreatePieceCommand(draw.CreatedLineIds, name, 0),
            _ => new SetGrainCommand(create!.CreatedId, piece.GrainStart, piece.GrainEnd), d => PieceMaking.FitGrain(d, create!.CreatedId),
        };
        // La de una pieza simétrica es simétrica también, si llega al lomo.
        if (doc.MirrorAxis(piece) is { } axis)
            steps.Add(d => d.PieceOf(create!.CreatedId).Edges.Select(e => e.LineId).FirstOrDefault(id => d.RunsAlong(id, axis.A, axis.B)) is var fold && fold != 0
                ? PieceEdits.MakeMirrored(d, create!.CreatedId, fold, MirrorNotches.None) : new ApplyEditCommand("", _ => new EditBatch()));
        steps.AddRange(PieceMaking.Beside(doc, () => [create!.CreatedId], 1));
        if (naming.AddToModel) steps.Add(d => PieceMaking.AddToModel(d, create!.CreatedId, "Entretela", 900, d.Model.CutOf(pieceId)));
        return new SequenceCommand("Entretela", [.. steps]);
    }

    /// <summary>Contorno de la entretela sobre la pieza, en la talla en que esté el patrón.</summary>
    public static Vec2[] FusibleShape(PatternDocument doc, int pieceId, double insetMm, IReadOnlyList<int>? along, double stripMm)
    {
        if (!double.IsFinite(insetMm) || insetMm is < 0 or > 100) throw new ArgumentException("Lo que se mete por dentro del corte tiene que estar entre 0 y 10 cm.");
        if (along is { Count: 0 }) throw new ArgumentException("Elige las costuras por las que va la franja.");
        if (along is not null && (!double.IsFinite(stripMm) || stripMm < 3)) throw new ArgumentException("Escribe el ancho de la franja (cm).");
        var piece = doc.PieceOf(pieceId);
        var inside = Inset(doc, piece, insetMm);
        return along is null ? inside : Band(doc, piece, inside, along, insetMm, stripMm);
    }

    /// <summary>El corte de la pieza metido hacia dentro; por el lomo no, que la entretela llega hasta el doblez.</summary>
    private static Vec2[] Inset(PatternDocument doc, PieceEntity piece, double inset)
    {
        var cut = doc.PieceCutLine(piece);
        if (inset < 0.01) return [.. cut];
        var folds = piece.Internals.Where(i => i.Fold).Select(i => i.LineId).Concat(doc.MirrorEdges(piece).Select(i => piece.Edges[i].LineId)).Select(id => doc.LinePolyline(doc.LineOf(id))).ToArray();
        var ends = NestMatch.LineEnds(cut);
        var edges = new List<IReadOnlyList<Vec2>>();
        for (var c = 0; c < ends.Length; c++)
        {
            var run = new List<Vec2> { cut[ends[c]] };
            for (var j = (ends[c] + 1) % cut.Count; j != ends[(c + 1) % ends.Length]; j = (j + 1) % cut.Count) run.Add(cut[j]);
            run.Add(cut[ends[(c + 1) % ends.Length]]);
            edges.Add(run);
        }
        var outward = Polygon.SignedArea(cut) >= 0 ? -1.0 : 1.0;
        List<Vec2>[] offsets = [.. edges.Select(e =>
        {
            var middle = Polyline.AtDistance(e, Polyline.Length(e) / 2).Point;
            return folds.Any(f => Polyline.Closest(f, middle).Distance < 0.1) ? e.ToList() : Polyline.Offset(e, -outward * inset).ToList();
        })];
        var inside = SeamOutline.Assemble(edges, offsets, inset, outward, []);
        // Si no queda por dentro y dando la vuelta en el mismo sentido, es que no cabe.
        if (inside.Count < 3 || Polygon.SignedArea(inside) * Polygon.SignedArea(cut) <= 0 || inside.Any(p => !Polygon.Contains(cut, p) && Polyline.Closest([.. cut, cut[0]], p).Distance > 0.1)
            || inside.Any(p => folds.Length == 0 && Polyline.Closest([.. cut, cut[0]], p).Distance < inset * 0.5))
            throw new ArgumentException($"«{piece.Name}» es demasiado pequeña para meter tanto la entretela.");
        return [.. inside];
    }

    /// <summary>La parte de ese contorno que queda a menos de ese ancho de las costuras elegidas.</summary>
    private static Vec2[] Band(PatternDocument doc, PieceEntity piece, Vec2[] ring, IReadOnlyList<int> along, double inset, double width)
    {
        var n = piece.Edges.Count;
        var picked = Enumerable.Range(0, n).Where(i => along.Contains(piece.Edges[i].LineId)).ToHashSet();
        if (picked.Count != along.Distinct().Count()) throw new ArgumentException("Las costuras de la franja tienen que ser del contorno de la pieza.");
        if (picked.Count == n) throw new ArgumentException("Esa franja da la vuelta entera a la pieza: elige menos costuras.");
        var firsts = picked.Where(i => !picked.Contains((i - 1 + n) % n)).ToArray();
        if (firsts.Length != 1) throw new ArgumentException("Las costuras de la franja tienen que ir seguidas.");
        int[] order = [.. Enumerable.Range(0, picked.Count).Select(k => (firsts[0] + k) % n)];

        var sew = doc.PieceSewLine(piece);
        var inward = Polygon.SignedArea(sew) >= 0 ? 1.0 : -1.0;
        var path = new List<Vec2>();
        var outer = new List<Vec2>();
        foreach (var i in order)
        {
            var poly = doc.LinePolyline(doc.LineOf(piece.Edges[i].LineId));
            if (piece.Edges[i].Reversed) poly = [.. poly.Reverse()];
            outer.AddRange(poly);
            Append(path, Polyline.Offset(poly, inward * (inset + width - piece.SeamMm[i])));
        }
        // La línea de dentro, alargada por las dos puntas hasta salir del contorno.
        var far = 10 * ring.Max(p => p.DistanceTo(ring[0]));
        path.Insert(0, path[0] - (path[1] - path[0]).Normalized() * far);
        path.Add(path[^1] + (path[^1] - path[^2]).Normalized() * far);
        var middle = Polyline.Closest(path, Polyline.AtDistance(outer, Polyline.Length(outer) / 2).Point).Along;
        if (!Polygon.Contains(ring, Polyline.AtDistance(path, middle).Point)) throw new ArgumentException("La franja es más ancha que la pieza por ese sitio.");
        var (before, after) = Polyline.Split(path, middle);
        var (toEnd, atEnd) = Leave(after, ring);
        var (toStart, atStart) = Leave([.. before.Reverse()], ring);
        // De las dos partes del contorno, la que lleva las costuras.
        Vec2[] closed = [.. ring, ring[0]];
        var total = Polyline.Length(closed);
        double Along(double from, double to) => (to - from + total) % total;
        var spot = Polyline.Closest(closed, Polyline.AtDistance(outer, Polyline.Length(outer) / 2).Point).Along;
        var forward = Along(atEnd, spot) < Along(atEnd, atStart);
        var side = Between(closed, total, forward ? atEnd : atStart, forward ? atStart : atEnd);
        if (!forward) side = [.. side.Reverse()];
        var result = new List<Vec2>();
        foreach (var p in toStart.Reverse().Concat(toEnd.Skip(1)).Concat(side.Skip(1)))
            if (result.Count == 0 || result[^1].DistanceTo(p) > 0.01) result.Add(p);
        if (result.Count > 1 && result[^1].DistanceTo(result[0]) <= 0.01) result.RemoveAt(result.Count - 1);
        // Los puntos de más en medio de una recta estorban al partirla en líneas.
        for (var i = result.Count - 1; i >= 0 && result.Count > 3; i--)
            if (Polyline.Closest([result[(i - 1 + result.Count) % result.Count], result[(i + 1) % result.Count]], result[i]).Distance < 1e-4) result.RemoveAt(i);
        // En el mismo sentido que la pieza en todas las tallas.
        if (Polygon.SignedArea(result) < 0) result.Reverse();
        return [.. result];
    }

    /// <summary>Añade otra paralela a la línea de dentro: si se cruzan, se recortan; si no, se unen.</summary>
    private static void Append(List<Vec2> path, IReadOnlyList<Vec2> next)
    {
        for (var i = path.Count - 2; i >= 0; i--)
            for (var j = 0; j + 1 < next.Count; j++)
                if (Polyline.Intersections([path[i], path[i + 1]], [next[j], next[j + 1]]) is [var hit, ..])
                {
                    path.RemoveRange(i + 1, path.Count - i - 1);
                    path.Add(hit);
                    path.AddRange(next.Skip(j + 1));
                    return;
                }
        if (path.Count > 1 && next.Count > 1)
        {
            // En punta hacia dentro: se alargan hasta encontrarse.
            var (a, b) = ((path[^1] - path[^2]).Normalized(), (next[0] - next[1]).Normalized());
            var cross = a.X * b.Y - a.Y * b.X;
            if (Math.Abs(cross) > 0.05)
            {
                var d = next[0] - path[^1];
                var t = (d.X * b.Y - d.Y * b.X) / cross;
                if (t > 0) path.Add(path[^1] + a * t);
            }
        }
        path.AddRange(path.Count > 0 && path[^1].DistanceTo(next[0]) < 0.01 ? next.Skip(1) : next);
    }

    /// <summary>El camino hasta que sale del contorno, y por qué sitio del contorno sale.</summary>
    private static (IReadOnlyList<Vec2> Path, double Along) Leave(IReadOnlyList<Vec2> path, IReadOnlyList<Vec2> ring)
    {
        Vec2[] closed = [.. ring, ring[0]];
        var walked = new List<Vec2> { path[0] };
        for (var i = 1; i < path.Count; i++)
        {
            var hits = Polyline.Intersections([path[i - 1], path[i]], closed).Where(h => h.DistanceTo(path[0]) > 1e-6).ToArray();
            if (hits.Length > 0)
            {
                var hit = hits.MinBy(h => h.DistanceTo(path[i - 1]));
                walked.Add(hit);
                return (walked, Polyline.Closest(closed, hit).Along);
            }
            walked.Add(path[i]);
        }
        throw new ArgumentException("La franja no llega a los bordes de la pieza.");
    }

    /// <summary>El trozo del contorno de un sitio a otro, hacia delante.</summary>
    private static IReadOnlyList<Vec2> Between(IReadOnlyList<Vec2> closed, double total, double from, double to)
    {
        var length = (to - from + total) % total;
        IReadOnlyList<Vec2> turned = from < 1e-9 ? closed : [.. Polyline.Split(closed, from).Second, .. Polyline.Split(closed, from).First.Skip(1)];
        return length >= total - 1e-9 ? turned : Polyline.Split(turned, length).First;
    }
}
