using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Construction;

/// <summary>Cómo se llama una pieza nueva (null = un nombre libre) y si se añade al modelo.</summary>
public sealed record PieceNaming(string? Name, bool AddToModel);

/// <summary>Cortes rectos por un punto.</summary>
public enum SplitWay
{
    Horizontal,
    Vertical,
    DiagonalUp,
    DiagonalDown,
}

/// <summary>Por dónde se corta una pieza: una línea de dentro, unos puntos, un corte recto por un punto o la mitad entre dos puntos. Se alarga sola hasta el borde.</summary>
public sealed record CutPath
{
    public int? LineId { get; private init; }
    public IReadOnlyList<Vec2> Points { get; private init; } = [];

    /// <summary>Por una línea de dentro de la pieza.</summary>
    public static CutPath Along(int lineId) => new() { LineId = lineId };

    /// <summary>Por una línea quebrada que pasa por esos puntos.</summary>
    public static CutPath Through(IReadOnlyList<Vec2> points) =>
        points.Count < 2 || points.Zip(points.Skip(1)).Any(p => p.First.DistanceTo(p.Second) < 0.1)
            ? throw new ArgumentException("Marca dos puntos del corte, separados.")
            : new() { Points = points.ToArray() };

    /// <summary>Recto por un punto.</summary>
    public static CutPath At(Vec2 at, SplitWay way)
    {
        var u = way switch
        {
            SplitWay.Horizontal => new Vec2(1, 0),
            SplitWay.Vertical => new Vec2(0, 1),
            SplitWay.DiagonalUp => new Vec2(1, 1).Normalized(),
            _ => new Vec2(1, -1).Normalized(),
        };
        return new() { Points = [at - u, at + u] };
    }

    /// <summary>La recta que deja un punto encima del otro al doblar.</summary>
    public static CutPath Matching(Vec2 a, Vec2 b)
    {
        if (a.DistanceTo(b) < 1) throw new ArgumentException("Marca dos puntos separados: los que quedan uno encima del otro al doblar.");
        var (middle, u) = ((a + b) * 0.5, (b - a).Normalized());
        var along = new Vec2(-u.Y, u.X);
        return new() { Points = [middle - along, middle + along] };
    }
}

/// <summary>0.34: piezas por medidas, vista, extraer, partir, juntar y doblar.</summary>
public static class PieceMaking
{
    /// <summary>Hueco entre lo que hay y una pieza nueva que se pone al lado (mm).</summary>
    private const double GapMm = 50;

    /// <summary>Por debajo de esto, dos puntos de un dibujo se toman por el mismo al buscar zonas (mm).</summary>
    private const double JoinMm = 0.5;

    // ---------- Comunes ----------

    private static ICommand Edit(string text, Func<PatternDocument, EditBatch> build) => new ApplyEditCommand(text, build);

    private static ICommand Nothing() => Edit("", _ => new EditBatch());

    private static string FreeName(PatternDocument doc, string name)
    {
        for (var k = 1; ; k++)
        {
            var candidate = k == 1 ? name : $"{name} {k}";
            if (doc.Pieces.All(p => p.Name != candidate)) return candidate;
        }
    }

    internal static string NameOr(PatternDocument doc, PieceNaming naming, string standard)
    {
        if (string.IsNullOrWhiteSpace(naming.Name)) return FreeName(doc, standard);
        return PieceEntity.ValidateName(naming.Name) is { } error ? throw new ArgumentException(error) : naming.Name.Trim();
    }

    /// <summary>Añade la pieza al modelo: una por prenda, del primer tejido.</summary>
    public static ICommand AddToModel(PatternDocument doc, int pieceId)
    {
        var model = doc.Model;
        if (model.CutOf(pieceId) is not null) return Nothing();
        if (model.Fabrics.Count == 0) model = model with { Fabrics = [new Fabric(Fabric.CommonNames[0], 1500)] };
        return new SetModelCommand(model.WithCut(pieceId, new PieceCut(model.Fabrics[0].Name, 1, false, null)));
    }

    /// <summary>Añade la pieza al modelo en ese tejido (si no está, se añade con ese ancho), con las veces que se corta.</summary>
    internal static ICommand AddToModel(PatternDocument doc, int pieceId, string fabric, double widthMm, PieceCut? like)
    {
        var model = doc.Model;
        if (model.FabricNamed(fabric) is null) model = model with { Fabrics = [.. model.Fabrics.Count == 0 ? [new Fabric(Fabric.CommonNames[0], 1500)] : model.Fabrics, new Fabric(fabric, widthMm)] };
        return new SetModelCommand(model.WithCut(pieceId, new PieceCut(fabric, like?.Quantity ?? 1, like?.Pairs ?? false, like?.Sizes)));
    }

    /// <summary>Copia de la pieza en el mismo sitio, con sus propias líneas.</summary>
    private static Func<PatternDocument, ICommand> Duplicate(int pieceId, Action<int, Dictionary<int, int>> made) => _ => Edit("Copiar pieza", d =>
    {
        var batch = new EditBatch();
        PieceClipboard.CopyInto(d, batch, d, [d.PieceOf(pieceId)], Vec2.Zero, out var lines);
        made(batch.AddedPieces[0].Id, lines);
        return batch;
    });

    /// <summary>Quita la pieza con las líneas y los puntos que solo usaba ella.</summary>
    private static ICommand Discard(int pieceId) => Edit("Quitar pieza", d =>
    {
        var batch = new EditBatch();
        var piece = d.PieceOf(pieceId);
        batch.RemovedPieces.Add(pieceId);
        var others = d.Pieces.Where(p => p.Id != pieceId).ToArray();
        foreach (var id in piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).Distinct())
            if (!others.Any(p => p.UsesLine(id) || p.UsesInternal(id))) batch.RemovedLines.Add(id);
        foreach (var id in batch.RemovedLines.SelectMany(l => d.LineOf(l).PointIds).Distinct())
            if (!d.MarkedPoints.Contains(id) && !d.Lines.Any(l => !batch.RemovedLines.Contains(l.Id) && l.Uses(id))) batch.RemovedPoints.Add(id);
        return batch;
    });

    /// <summary>Lleva las piezas, tal como están colocadas entre sí, a la derecha de lo que había antes de crearlas.</summary>
    internal static IEnumerable<Func<PatternDocument, ICommand>> Beside(PatternDocument before, Func<IReadOnlyList<int>> pieces, int count)
    {
        var right = before.Bounds() is { } b ? b.Max.X + GapMm : 0;
        Vec2? move = null;
        for (var k = 0; k < count; k++)
        {
            var index = k;
            yield return d =>
            {
                move ??= new Vec2(right - pieces().SelectMany(id => d.PieceCutLine(d.PieceOf(id))).Min(p => p.X), 0);
                return PieceMoves.Move(d, pieces()[index], move.Value);
            };
        }
    }

    /// <summary>El hilo de una pieza nueva, dentro de ella: si no cabe, más corto y con la misma dirección.</summary>
    internal static ICommand FitGrain(PatternDocument d, int pieceId)
    {
        var piece = d.PieceOf(pieceId);
        return KeepGrainInside.IsInside(d, piece) || KeepGrainInside.Fit(d, piece) is not { } fit ? Nothing() : new SetGrainCommand(pieceId, fit.Start, fit.End);
    }

    // ---------- Por medidas ----------

    /// <summary>Falda de capa: un cuarto del vuelo, con la cintura y el largo pedidos. <paramref name="center"/>: centro del círculo.</summary>
    public static ICommand Skirt(PatternDocument doc, Vec2 center, double waistMm, double lengthMm, bool markCenter, PieceNaming naming, double seamMm = PieceEntity.DefaultSeamMm)
    {
        if (!double.IsFinite(waistMm) || waistMm < 10) throw new ArgumentException("Escribe la cintura entera (cm).");
        if (!double.IsFinite(lengthMm) || lengthMm < 10) throw new ArgumentException("Escribe el largo de la falda (cm).");
        var r = waistMm / (2 * Math.PI);
        Construct.CheckRadius(center, r + lengthMm);
        var waist = Construct.ArcPoints(center, r, 0, Math.PI / 2);
        var hem = Construct.ArcPoints(center, r + lengthMm, Math.PI / 2, -Math.PI / 2);
        return Outline(doc, waist, hem, "Falda", naming, seamMm, (_, _) => markCenter ? [_ => new AddMarkCommand(center)] : []);
    }

    /// <summary>
    /// Cuello: del centro de la espalda al hombro va recto y del hombro al centro delantero se curva hasta girar
    /// <paramref name="degrees"/> (positivo, hacia arriba). El escote mide justo lo pedido. Con <paramref name="whole"/>, desdoblado.
    /// </summary>
    public static ICommand Collar(PatternDocument doc, Vec2 at, double widthMm, double backToShoulderMm, double shoulderToFrontMm, double degrees,
        int? notchType, bool whole, PieceNaming naming, double seamMm = PieceEntity.DefaultSeamMm)
    {
        if (!double.IsFinite(widthMm) || widthMm < 5) throw new ArgumentException("Escribe el ancho del cuello (cm).");
        if (!double.IsFinite(backToShoulderMm) || backToShoulderMm < 5) throw new ArgumentException("Escribe lo que hay del centro de la espalda al hombro (cm).");
        if (!double.IsFinite(shoulderToFrontMm) || shoulderToFrontMm < 5) throw new ArgumentException("Escribe lo que hay del hombro al centro delantero (cm).");
        if (!double.IsFinite(degrees) || Math.Abs(degrees) > 90) throw new ArgumentException("El giro tiene que estar entre −90 y 90 grados.");
        var turn = degrees * Math.PI / 180;
        if (turn > 0 && shoulderToFrontMm / turn <= widthMm + 1) throw new ArgumentException("Con ese giro el cuello se cierra sobre sí mismo: pon menos giro o menos ancho.");
        var (lower, upper) = (new List<Vec2>(), new List<Vec2>());
        void Add(double along)
        {
            var past = Math.Max(0, along - backToShoulderMm);
            var phi = turn * past / shoulderToFrontMm;
            var p = past == 0 || Math.Abs(turn) < 1e-9 ? new Vec2(along, 0)
                : new Vec2(backToShoulderMm + Math.Sin(phi) * shoulderToFrontMm / turn, (1 - Math.Cos(phi)) * shoulderToFrontMm / turn);
            lower.Add(at + p);
            upper.Add(at + p + new Vec2(-Math.Sin(phi), Math.Cos(phi)) * widthMm);
        }
        Add(0);
        if (Math.Abs(turn) > 1e-9)
        {
            Add(backToShoulderMm / 2);
            var parts = Math.Max(3, (int)Math.Ceiling(Math.Abs(degrees) / 5));
            for (var k = 0; k <= parts; k++) Add(backToShoulderMm + shoulderToFrontMm * k / parts);
        }
        else Add(backToShoulderMm + shoulderToFrontMm);
        upper.Reverse();
        return Outline(doc, lower, upper, "Cuello", naming, seamMm, (piece, lines) =>
        [
            .. notchType is int type ? new Func<PatternDocument, ICommand>[] { _ => new AddNotchCommand(piece(), lines()[0], backToShoulderMm, false, type) } : [],
            .. whole ? new Func<PatternDocument, ICommand>[] { d => PieceEdits.Unfold(d, piece(), lines()[3]) } : [],
        ]);
    }

    /// <summary>Pieza de dos líneas (la primera y la tercera) unidas por dos rectas.</summary>
    private static SequenceCommand Outline(PatternDocument doc, IReadOnlyList<Vec2> first, IReadOnlyList<Vec2> second, string standard, PieceNaming naming, double seamMm,
        Func<Func<int>, Func<IReadOnlyList<int>>, IReadOnlyList<Func<PatternDocument, ICommand>>> more)
    {
        var n = first.Count;
        static LineKind Kind(int count) => count == 2 ? LineKind.Straight : LineKind.Curve;
        var draw = new AddGeometryCommand([.. first, .. second],
        [
            (Kind(n), [.. Enumerable.Range(0, n).Select(VertexRef.New)]),
            (LineKind.Straight, [VertexRef.New(n - 1), VertexRef.New(n)]),
            (Kind(second.Count), [.. Enumerable.Range(n, second.Count).Select(VertexRef.New)]),
            (LineKind.Straight, [VertexRef.New(n + second.Count - 1), VertexRef.New(0)]),
        ], standard);
        CreatePieceCommand? create = null;
        var name = NameOr(doc, naming, standard);
        var steps = new List<Func<PatternDocument, ICommand>> { _ => draw, _ => create = new CreatePieceCommand(draw.CreatedLineIds, name, seamMm) };
        steps.AddRange(more(() => create!.CreatedId, () => draw.CreatedLineIds));
        if (naming.AddToModel) steps.Add(d => AddToModel(d, create!.CreatedId));
        return new SequenceCommand(standard, [.. steps]);
    }

    // ---------- Partir ----------

    /// <summary>Pasos que cortan una pieza por <paramref name="path"/>. Al acabar, <paramref name="made"/> recibe las dos partes y la línea del corte.</summary>
    private static List<Func<PatternDocument, ICommand>> CutSteps(Func<int> piece, CutPath path, Func<int, int> mapLine, double seamMm, Action<int, int, int> made)
    {
        if (PieceEntity.ValidateSeam(seamMm) is { } error) throw new ArgumentException(error);
        var line = 0;
        Vec2 p1 = default, p2 = default;
        ApplyEditCommand? cut = null;
        return
        [
            // La línea del corte: la de dentro, o una nueva.
            _ => Edit("Partir pieza", d =>
            {
                var batch = new EditBatch();
                var pc = d.PieceOf(piece());
                if (path.LineId is int own)
                {
                    line = mapLine(own);
                    if (pc.UsesLine(line)) throw new ArgumentException("Esa línea es del contorno: elige una de dentro.");
                    if (d.Pieces.Any(p => p.Id != pc.Id && (p.UsesLine(line) || p.UsesInternal(line)))) throw new ArgumentException("Esa línea es también de otra pieza.");
                    return batch;
                }
                var ids = path.Points.Select(p =>
                {
                    var id = batch.NewId(d);
                    batch.AddedPoints.Add((id, p, null));
                    return id;
                }).ToArray();
                line = batch.NewId(d);
                batch.AddedLines.Add(new LineEntity(line, ids, ids.Length == 2 ? LineKind.Straight : LineKind.Curve, Enumerable.Range(1, Math.Max(0, ids.Length - 2)).ToArray()));
                batch.ReplacedPieces.Add(pc.WithInternals([.. pc.Internals, new InternalLine(line, false)]));
                return batch;
            }),
            // Justo de borde a borde: se alarga lo que falte y se recorta lo que sobre.
            _ => Edit("Partir pieza", d =>
            {
                var batch = new EditBatch();
                var pc = d.PieceOf(piece());
                var l = d.LineOf(line);
                var poly = d.LinePolyline(l);
                var length = Polyline.Length(poly);
                var far = LineRecut.Extended(poly);
                var sew = d.PieceSewLine(pc);
                var hits = new List<double>();
                foreach (var h in Polyline.Intersections(far, [.. sew, sew[0]]).Select(h => Polyline.Closest(far, h).Along - LineRecut.Far).Order())
                    if (hits.Count == 0 || h - hits[^1] > 0.05) hits.Add(h);
                var spans = hits.Zip(hits.Skip(1)).Where(s => Polygon.Contains(sew, Polyline.AtDistance(far, LineRecut.Far + (s.First + s.Second) / 2).Point)).ToArray();
                double Gap((double First, double Second) s) => Math.Max(0, Math.Max(s.First - length, -s.Second));
                if (spans.Length == 0 || spans.Min(Gap) > 1) throw new ArgumentException("El corte tiene que pasar por dentro de la pieza.");
                var (a, b) = spans.OrderBy(Gap).ThenByDescending(s => Math.Min(s.Second, length) - Math.Max(s.First, 0)).First();
                (p1, p2) = (Polyline.AtDistance(far, LineRecut.Far + a).Point, Polyline.AtDistance(far, LineRecut.Far + b).Point);
                LineRecut.Between(d, batch, l, a, b);
                LineRecut.DropUnused(d, batch, l.PointIds);
                return batch;
            }),
            d => PieceEdits.SplitContourAt(d, piece(), p1),
            d => PieceEdits.SplitContourAt(d, piece(), p2),
            // Las líneas de dentro que cruza el corte se parten también.
            d => SplitAtCrossings(d, d.PieceOf(piece()).Internals.Select(i => i.LineId).Where(id => id != line).ToArray(), d.LinePolyline(d.LineOf(line))),
            d => cut = PieceEdits.BuildCut(d, piece(), p1, p2, seamMm, line),
            _ => Edit("", _ =>
            {
                made(cut!.Batch!.AddedPieces[0].Id, cut.Batch.AddedPieces[1].Id, line);
                return new EditBatch();
            }),
        ];
    }

    private static ICommand SplitAtCrossings(PatternDocument doc, IReadOnlyList<int> lines, IReadOnlyList<Vec2> cut)
    {
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var id in lines)
        {
            var parts = new List<int> { id };
            foreach (var h in Polyline.Intersections(doc.LinePolyline(doc.LineOf(id)), cut))
                steps.Add(d => Splitting(d, parts, h));
        }
        return steps.Count == 0 ? Nothing() : new SequenceCommand("Partir pieza", [.. steps]);
    }

    /// <summary>Parte por ese sitio el trozo de línea que pasa por él y apunta el trozo nuevo.</summary>
    private static ICommand Splitting(PatternDocument d, List<int> parts, Vec2 at)
    {
        var target = parts.MinBy(id => Polyline.Closest(d.LinePolyline(d.LineOf(id)), at).Distance);
        if (PieceEdits.SplitLineAt(d, target, at) is not ApplyEditCommand split) return Nothing();
        return new Noting(split, () => parts.AddRange(split.Batch!.AddedLines.Select(l => l.Id).Except(parts)));
    }

    /// <summary>Una orden que avisa cuando se ha hecho.</summary>
    private sealed class Noting(ICommand inner, Action done) : ICommand
    {
        public string Description => inner.Description;

        public void Do(PatternDocument doc)
        {
            inner.Do(doc);
            done();
        }

        public void Undo(PatternDocument doc) => inner.Undo(doc);
    }

    /// <summary>
    /// Parte la pieza en dos. <paramref name="keepOriginal"/>: la original se queda y las partes salen al lado, con sus propias
    /// líneas. El primer nombre es para la parte de arriba (o la de la izquierda, si el corte es más vertical que horizontal).
    /// </summary>
    public static ICommand Split(PatternDocument doc, int pieceId, CutPath path, double seamMm, bool keepOriginal, string? firstName, string? secondName, bool addToModel)
    {
        var original = doc.PieceOf(pieceId);
        var piece = pieceId;
        Dictionary<int, int>? map = null;
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (keepOriginal) steps.Add(Duplicate(pieceId, (id, lines) => (piece, map) = (id, lines)));
        int first = 0, second = 0;
        steps.AddRange(CutSteps(() => piece, path, id => map?.GetValueOrDefault(id, id) ?? id, seamMm, (a, b, _) => (first, second) = (a, b)));
        foreach (var n in new[] { firstName, secondName })
            if (!string.IsNullOrWhiteSpace(n) && PieceEntity.ValidateName(n) is { } error) throw new ArgumentException(error);
        steps.Add(_ => Edit("Partir pieza", d =>
        {
            var (ca, cb) = (PieceMoves.Center(d, first), PieceMoves.Center(d, second));
            var above = Math.Abs(ca.Y - cb.Y) > Math.Abs(ca.X - cb.X);
            if (above ? ca.Y < cb.Y : ca.X > cb.X) (first, second) = (second, first);
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(d.PieceOf(first).WithName(string.IsNullOrWhiteSpace(firstName) ? Suffixed(original.Name, "-1") : firstName.Trim()));
            batch.ReplacedPieces.Add(d.PieceOf(second).WithName(string.IsNullOrWhiteSpace(secondName) ? Suffixed(original.Name, "-2") : secondName.Trim()));
            return batch;
        }));
        steps.AddRange([d => FitGrain(d, first), d => FitGrain(d, second)]);
        if (keepOriginal) steps.AddRange(Beside(doc, () => [first, second], 2));
        if (addToModel) steps.AddRange([d => AddToModel(d, first), d => AddToModel(d, second)]);
        return new SequenceCommand("Partir pieza", [.. steps]);
    }

    private static string Suffixed(string name, string suffix) => name.Length + suffix.Length > PieceEntity.MaxNameLength ? name : name + suffix;

    private static int PartAt(PatternDocument d, int a, int b, Vec2 at) =>
        Polygon.Contains(d.PieceSewLine(d.PieceOf(a)), at) ? a
        : Polygon.Contains(d.PieceSewLine(d.PieceOf(b)), at) ? b
        : PieceMoves.Center(d, a).DistanceTo(at) <= PieceMoves.Center(d, b).DistanceTo(at) ? a : b;

    /// <summary>
    /// Vista: pieza nueva con la parte de la pieza que queda del lado de <paramref name="side"/> de la línea. La pieza no cambia.
    /// </summary>
    public static ICommand Facing(PatternDocument doc, int pieceId, CutPath path, Vec2 side, double seamMm, PieceNaming naming)
    {
        doc.PieceOf(pieceId);
        int piece = 0, kept = 0, other = 0;
        Dictionary<int, int> map = [];
        var name = NameOr(doc, naming, "Vista");
        var steps = new List<Func<PatternDocument, ICommand>> { Duplicate(pieceId, (id, lines) => (piece, map) = (id, lines)) };
        steps.AddRange(CutSteps(() => piece, path, id => map.GetValueOrDefault(id, id), seamMm, (a, b, _) => (kept, other) = (a, b)));
        steps.Add(d =>
        {
            if (PartAt(d, kept, other, side) == other) (kept, other) = (other, kept);
            return Discard(other);
        });
        steps.Add(_ => new RenamePieceCommand(kept, name));
        steps.Add(d => FitGrain(d, kept));
        steps.AddRange(Beside(doc, () => [kept], 1));
        if (naming.AddToModel) steps.Add(d => AddToModel(d, kept));
        return new SequenceCommand("Vista", [.. steps]);
    }

    // ---------- Extraer ----------

    /// <summary>La copia de una pieza partida en todos los cruces de sus líneas, para buscar zonas en ella.</summary>
    private static List<Func<PatternDocument, ICommand>> ZoneSteps(int pieceId, Action<int> made)
    {
        var piece = 0;
        return
        [
            Duplicate(pieceId, (id, _) => made(piece = id)),
            d =>
            {
                var pc = d.PieceOf(piece);
                var contour = pc.Edges.Select(e => e.LineId).ToArray();
                var inside = pc.Internals.Select(i => i.LineId).ToArray();
                var polys = contour.Concat(inside).ToDictionary(id => id, id => d.LinePolyline(d.LineOf(id)));
                var spots = new List<Vec2>();
                void Spot(Vec2 p)
                {
                    if (spots.All(q => q.DistanceTo(p) > JoinMm)) spots.Add(p);
                }
                for (var i = 0; i < inside.Length; i++)
                    foreach (var other in contour.Concat(inside.Skip(i + 1)))
                    {
                        foreach (var h in Polyline.Intersections(polys[inside[i]], polys[other])) Spot(h);
                        foreach (var (line, end) in new[] { (other, polys[inside[i]][0]), (other, polys[inside[i]][^1]), (inside[i], polys[other][0]), (inside[i], polys[other][^1]) })
                            if (Polyline.Closest(polys[line], end).Distance <= JoinMm) Spot(end);
                    }
                var steps = new List<Func<PatternDocument, ICommand>>();
                foreach (var id in polys.Keys)
                {
                    var parts = new List<int> { id };
                    foreach (var at in spots.Where(s => Polyline.Closest(polys[id], s).Distance <= JoinMm))
                        steps.Add(dd =>
                        {
                            var near = parts.MinBy(x => Polyline.Closest(dd.LinePolyline(dd.LineOf(x)), at).Distance);
                            var l = dd.LineOf(near);
                            // En la punta de la línea no hay nada que partir.
                            return new[] { l.StartPointId, l.EndPointId }.Any(p => dd.PointOf(p).Position.DistanceTo(at) <= JoinMm) ? Nothing() : Splitting(dd, parts, at);
                        });
                }
                return steps.Count == 0 ? Nothing() : new SequenceCommand("Extraer pieza", [.. steps]);
            },
            // Los puntos que han caído en el mismo sitio pasan a ser uno.
            _ => Edit("Extraer pieza", d =>
            {
                var pc = d.PieceOf(piece);
                var lines = pc.Edges.Select(e => e.LineId).Concat(pc.Internals.Select(i => i.LineId)).Select(d.LineOf).ToArray();
                var map = new Dictionary<int, int>();
                var kept = new List<int>();
                foreach (var id in lines.SelectMany(l => new[] { l.StartPointId, l.EndPointId }).Distinct())
                {
                    var same = kept.FirstOrDefault(k => d.PointOf(k).Position.DistanceTo(d.PointOf(id).Position) <= JoinMm);
                    if (same == 0) kept.Add(id);
                    else map[id] = same;
                }
                var batch = new EditBatch();
                foreach (var l in lines)
                {
                    var ids = l.PointIds.Select(p => map.GetValueOrDefault(p, p)).ToArray();
                    if (!ids.SequenceEqual(l.PointIds)) batch.ReplacedLines.Add(l.WithPoints(ids, l.Corners));
                }
                foreach (var id in map.Keys) batch.RemovedPoints.Add(id);
                return batch;
            }),
        ];
    }

    private const string NotSplit = "Ninguna línea de dentro parte esa pieza de lado a lado: no hay zonas que sacar. Para tenerla entera otra vez, usa «Copiar pieza».";

    /// <summary>Documento de trabajo para enseñar las zonas de una pieza según se pasa el ratón.</summary>
    public sealed class Zones
    {
        private readonly PatternDocument copy;
        private readonly HashSet<int> lines, whole;

        public Zones(PatternDocument doc, int pieceId)
        {
            copy = doc.CloneForPreview();
            var piece = 0;
            new SequenceCommand("", [.. ZoneSteps(pieceId, id => piece = id)]).Do(copy);
            lines = LinesOf(copy.PieceOf(piece));
            whole = [.. copy.PieceOf(piece).Edges.Select(e => e.LineId)];
        }

        /// <summary>Lo que hay que decir si ahí no hay una zona sino la pieza entera (nada la parte por dentro); null si sí la hay.</summary>
        public string? WhyNot(Vec2 p) => Contours.FindAt(copy, p, lines) is { } found && whole.SetEquals(found) ? NotSplit : null;

        /// <summary>Contorno de la zona donde cae el punto, o null.</summary>
        public IReadOnlyList<Vec2>? At(Vec2 p)
        {
            if (Contours.FindAt(copy, p, lines) is not { } found) return null;
            if (whole.SetEquals(found)) return null;
            var create = new CreatePieceCommand(found);
            create.Do(copy);
            var outline = copy.PieceSewLine(copy.PieceOf(create.CreatedId));
            create.Undo(copy);
            return outline;
        }
    }

    private static HashSet<int> LinesOf(PieceEntity piece) => [.. piece.Edges.Select(e => e.LineId), .. piece.Internals.Select(i => i.LineId)];

    /// <summary>
    /// Extraer: pieza nueva con las zonas (entre las líneas de dentro y el contorno) donde caen los clics, juntas. La pieza de
    /// partida no cambia. <paramref name="seamMm"/>: margen de los lados que eran líneas de dentro.
    /// </summary>
    public static ICommand Extract(PatternDocument doc, int pieceId, IReadOnlyList<Vec2> inside, bool copyInternals, double seamMm, PieceNaming naming)
    {
        doc.PieceOf(pieceId);
        if (inside.Count == 0) throw new ArgumentException("Haz clic en las zonas que forman la pieza nueva.");
        var name = NameOr(doc, naming, "Pieza extraída");
        var source = 0;
        CreatePieceCommand? create = null;
        var steps = ZoneSteps(pieceId, id => source = id);
        steps.Add(d =>
        {
            var lines = LinesOf(d.PieceOf(source));
            var count = new Dictionary<int, int>();
            var seen = new List<HashSet<int>>();
            foreach (var p in inside)
            {
                var found = Contours.FindAt(d, p, lines)?.ToHashSet() ?? throw new ArgumentException("Ahí no hay ninguna zona de la pieza: haz clic dentro de ella.");
                if (found.SetEquals(d.PieceOf(source).Edges.Select(e => e.LineId))) throw new ArgumentException(NotSplit);
                if (seen.Any(s => s.SetEquals(found))) continue;
                seen.Add(found);
                foreach (var id in found) count[id] = count.GetValueOrDefault(id) + 1;
            }
            // Lo que está en dos zonas queda por dentro.
            var border = count.Where(kv => kv.Value == 1).Select(kv => kv.Key).ToArray();
            if (border.Select(d.LineOf).SelectMany(l => new[] { l.StartPointId, l.EndPointId }).GroupBy(p => p).Any(g => g.Count() != 2))
                throw new ArgumentException("Las zonas elegidas tienen que tocarse por un lado y formar una sola pieza.");
            return create = new CreatePieceCommand(border, name, seamMm);
        });
        steps.Add(_ => Edit("Extraer pieza", d =>
        {
            var from = d.PieceOf(source);
            var piece = d.PieceOf(create!.CreatedId);
            var sew = d.PieceSewLine(piece);
            var seams = piece.Edges.Select((e, i) => from.EdgeIndexOf(e.LineId) is var k and >= 0 ? from.SeamMm[k] : piece.SeamMm[i]).ToArray();
            var internals = copyInternals
                ? from.Internals.Where(i => !piece.UsesLine(i.LineId) && d.LinePolyline(d.LineOf(i.LineId)) is var poly
                    && Polygon.Contains(sew, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point)).ToArray()
                : [];
            var center = PieceMoves.Center(d, piece.Id);
            var half = (from.GrainEnd - from.GrainStart) * 0.5;
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(piece.WithSeams(seams).WithInternals(internals).WithNotches(from.Notches.Where(n => piece.UsesLine(n.LineId)).ToArray())
                .WithDrills(copyInternals ? from.Drills.Where(x => Polygon.Contains(sew, x.Position)).ToArray() : []).WithDarts(from.Darts)
                .WithGrain(center - half, center + half));
            return batch;
        }));
        steps.Add(_ => Discard(source));
        steps.Add(d => FitGrain(d, create!.CreatedId));
        steps.AddRange(Beside(doc, () => [create!.CreatedId], 1));
        if (naming.AddToModel) steps.Add(d => AddToModel(d, create!.CreatedId));
        return new SequenceCommand("Extraer pieza", [.. steps]);
    }

    // ---------- Juntar ----------

    /// <summary>
    /// Junta dos piezas por la línea que se elige en cada una, aunque estén separadas: la primera va a la segunda, que no se mueve y
    /// manda en la orientación y en las reglas de la unión. Si las líneas no miden lo mismo, casan por un extremo y queda un escalón.
    /// </summary>
    /// <param name="keepOriginals">Las dos se quedan y la nueva sale al lado.</param>
    /// <param name="keepLine">La línea de unión queda como línea de dentro.</param>
    public static ICommand Join(PatternDocument doc, int firstPieceId, int firstLineId, int secondPieceId, int secondLineId, bool keepOriginals, bool keepLine, PieceNaming naming)
    {
        var (first, second) = (doc.PieceOf(firstPieceId), doc.PieceOf(secondPieceId));
        if (firstPieceId == secondPieceId) throw new ArgumentException("Elige dos piezas distintas.");
        if (!first.UsesLine(firstLineId) || !second.UsesLine(secondLineId)) throw new ArgumentException("Elige una línea del contorno de cada pieza.");
        var name = string.IsNullOrWhiteSpace(naming.Name) ? keepOriginals ? FreeName(doc, second.Name + " unida") : second.Name : NameOr(doc, naming, "");
        var (a, b, la, lb) = (firstPieceId, secondPieceId, firstLineId, secondLineId);
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (keepOriginals)
            steps.AddRange(
            [
                Duplicate(firstPieceId, (id, map) => (a, la) = (id, map[firstLineId])),
                Duplicate(secondPieceId, (id, map) => (b, lb) = (id, map[secondLineId])),
            ]);
        if (firstLineId != secondLineId)
        {
            steps.Add(d => PieceMoves.MatchEdge(d, a, la, lb));
            // Al colocarla, la pieza puede haber estrenado líneas: la que casa es la que ha quedado encima de la otra.
            steps.Add(d =>
            {
                var target = d.LinePolyline(d.LineOf(lb));
                double Off(int id)
                {
                    var p = d.LinePolyline(d.LineOf(id));
                    return Math.Min(p[0].DistanceTo(target[0]) + p[^1].DistanceTo(target[^1]), p[0].DistanceTo(target[^1]) + p[^1].DistanceTo(target[0]));
                }
                if (!d.PieceOf(a).UsesLine(la)) la = d.PieceOf(a).Edges.Select(e => e.LineId).MinBy(Off);
                return Trim(d);
            });
            steps.Add(_ => Edit("Juntar piezas", d => PieceEdits.WeldBatch(d, b, a, (lb, la))));
        }
        steps.Add(_ => Edit("Juntar piezas", d => PieceEdits.JoinBatch(d, b, a, keepLine)));
        steps.Add(_ => new RenamePieceCommand(b, name));
        if (keepOriginals) steps.AddRange(Beside(doc, () => [b], 1));
        if (naming.AddToModel) steps.Add(d => AddToModel(d, b));
        return new SequenceCommand("Juntar piezas", [.. steps]);

        // La línea más larga se parte donde acaba la corta: lo que sobra queda en el contorno.
        ICommand Trim(PatternDocument d)
        {
            var (pa, pb) = (d.LinePolyline(d.LineOf(la)), d.LinePolyline(d.LineOf(lb)));
            var (lengthA, lengthB) = (Polyline.Length(pa), Polyline.Length(pb));
            if (Math.Abs(lengthA - lengthB) <= JoinMm) return Nothing();
            var pairs = new[] { (A: true, B: true), (A: true, B: false), (A: false, B: true), (A: false, B: false) };
            var meet = pairs.MinBy(x => (x.A ? pa[0] : pa[^1]).DistanceTo(x.B ? pb[0] : pb[^1]));
            var cutA = lengthA > lengthB;
            var (line, fromStart, length) = cutA ? (la, meet.A, lengthB) : (lb, meet.B, lengthA);
            var split = LineEdits.Split(d, line, fromStart, length);
            return new Noting(split, () =>
            {
                if (fromStart) return; // la parte del principio conserva el número de la línea
                if (cutA) la = split.Batch!.AddedLines[0].Id;
                else lb = split.Batch!.AddedLines[0].Id;
            });
        }
    }

    // ---------- Doblar ----------

    /// <summary>Línea de lomo de la pieza (la primera), o null si no tiene.</summary>
    public static int? FoldLine(PieceEntity piece) => piece.Internals.Where(i => i.Fold).Select(i => (int?)i.LineId).FirstOrDefault();

    /// <summary>
    /// Dobla la pieza por una recta y se queda con la parte de <paramref name="keep"/>, con el mismo nombre. Con
    /// <paramref name="foldInternals"/>, las líneas y los taladros de la otra parte pasan reflejados. Con <paramref name="mirror"/>
    /// (0.49), la pieza queda simétrica: se trabaja esa mitad y la otra se hace sola.
    /// </summary>
    public static ICommand Fold(PatternDocument doc, int pieceId, CutPath path, Vec2 keep, bool foldInternals, bool mirror, double seamMm)
    {
        var original = doc.PieceOf(pieceId);
        if (original.MirrorLineId != 0) throw new ArgumentException($"«{original.Name}» ya es simétrica: se trabaja con media. Para doblarla por otro sitio, sácala entera antes con «Pieza simétrica».");
        if (path.LineId is int own && doc.LineOf(own).PointIds.Count != 2) throw new ArgumentException("La línea por la que se dobla tiene que ser recta.");
        int kept = 0, other = 0, line = 0;
        var steps = CutSteps(() => pieceId, path, id => id, seamMm, (a, b, l) => (kept, other, line) = (a, b, l));
        steps.Add(_ => Edit("Doblar pieza", d =>
        {
            if (PartAt(d, kept, other, keep) == other) (kept, other) = (other, kept);
            var batch = new EditBatch();
            var piece = d.PieceOf(kept);
            if (foldInternals)
            {
                var axis = d.LineVertices(d.LineOf(line));
                var mirrorer = new PieceEdits.Mirrorer(d, batch, axis[0], axis[1]);
                var gone = d.PieceOf(other);
                piece = piece.WithInternals([.. piece.Internals, .. gone.Internals.Select(i => i with { LineId = mirrorer.Line(i.LineId) }).Where(i => i.LineId != line)])
                    .WithDrills([.. piece.Drills, .. gone.Drills.Select(x => x.Moved(mirrorer.Reflect, v => mirrorer.Reflect(v) - mirrorer.Reflect(Vec2.Zero)))]);
            }
            // La pieza sigue siendo la misma: mismo número (y con él, lo que diga el modelo) y mismo nombre.
            batch.RemovedPieces.Add(kept);
            batch.AddedPieces.Add(new PieceEntity(pieceId, original.Name, piece.Edges, piece.SeamMm, piece.Notches, piece.GrainStart, piece.GrainEnd,
                piece.Internals, piece.Drills, piece.Annotations, piece.Darts, piece.Pleats, piece.Gathers, piece.Style));
            return batch;
        }));
        steps.Add(_ => Discard(other));
        steps.Add(d => FitGrain(d, pieceId));
        if (mirror) steps.Add(d => PieceEdits.MakeMirrored(d, pieceId, line, MirrorNotches.None));
        return new SequenceCommand("Doblar pieza", [.. steps]);
    }

    /// <summary>Abrir: la pieza se queda entera y deja de tener lomo (su línea pasa a ser una de dentro normal).</summary>
    public static ICommand OpenFold(PatternDocument doc, int pieceId)
    {
        if (doc.PieceOf(pieceId).MirrorLineId != 0) return PieceEdits.OpenMirrored(doc, pieceId);
        if (FoldLine(doc.PieceOf(pieceId)) is null) throw new ArgumentException("Esa pieza no tiene línea de lomo.");
        return Edit("Abrir pieza", d =>
        {
            var batch = new EditBatch();
            var piece = d.PieceOf(pieceId);
            batch.ReplacedPieces.Add(piece.WithInternals(piece.Internals.Select(i => i with { Fold = false }).ToArray()));
            return batch;
        });
    }
}
