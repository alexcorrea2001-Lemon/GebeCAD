using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Plegar una pieza. <see cref="View"/>: cómo se va a ver.</summary>
public sealed class FoldCommand(int pieceId, PieceFold fold, FoldedView view) : ICommand
{
    private readonly ApplyEditCommand edit = new("Plegar pieza", _ =>
    {
        var batch = new EditBatch();
        batch.Folds[pieceId] = fold;
        return batch;
    });

    public FoldedView View => view;

    public string Description => edit.Description;

    public void Do(PatternDocument doc) => edit.Do(doc);

    public void Undo(PatternDocument doc) => edit.Undo(doc);
}

/// <summary>
/// Plegar una pieza como si fuera papel, para comprobarla (0.38): por una línea, línea con línea, punto con punto, por dos puntos del borde, una
/// pinza o uno o dos pliegues. La pieza no cambia; <see cref="FoldedView"/> dice cómo se ve.
/// </summary>
public static class Folding
{
    /// <summary>Por una línea de dentro, alargada por los dos lados hasta el borde. Se pliega el lado de <paramref name="side"/>.</summary>
    public static FoldCommand ByLine(PatternDocument doc, int pieceId, int lineId, Vec2 side)
    {
        if (!doc.PieceOf(pieceId).UsesInternal(lineId)) throw new ArgumentException("Elige una línea de dentro de la pieza.");
        var (a, b) = Ends(doc, lineId);
        return Put(doc, pieceId, FoldKind.Line, [a, b, new(side)]);
    }

    /// <summary>Por la línea de hilo de la pieza.</summary>
    public static FoldCommand ByGrain(PatternDocument doc, int pieceId, Vec2 side) => Put(doc, pieceId, FoldKind.Grain, [new(side)]);

    /// <summary>
    /// La primera línea encima de la segunda, para ver si casan. Se juntan sus extremos: el doblez pasa por en medio de cada pareja.
    /// </summary>
    public static FoldCommand LineToLine(PatternDocument doc, int pieceId, int lineId, int ontoLineId, Vec2 side)
    {
        if (lineId == ontoLineId) throw new ArgumentException("Elige dos líneas distintas.");
        var piece = doc.PieceOf(pieceId);
        foreach (var id in new[] { lineId, ontoLineId })
            if (!piece.UsesLine(id) && !piece.UsesInternal(id)) throw new ArgumentException("Las dos líneas tienen que ser de la misma pieza.");
        var (a1, b1) = Ends(doc, lineId);
        var (a2, b2) = Ends(doc, ontoLineId);
        if (a1.At.DistanceTo(b2.At) + b1.At.DistanceTo(a2.At) < a1.At.DistanceTo(a2.At) + b1.At.DistanceTo(b2.At)) (a2, b2) = (b2, a2);
        return Put(doc, pieceId, FoldKind.LineToLine, [a1, a2, b1, b2, new(side)]);
    }

    /// <summary>El segundo punto encima del primero, que se queda quieto.</summary>
    public static FoldCommand MatchPoints(PatternDocument doc, int pieceId, FoldPoint stay, FoldPoint move) => Put(doc, pieceId, FoldKind.MatchPoints, [stay, move]);

    /// <summary>Por la recta entre dos puntos del borde.</summary>
    public static FoldCommand ByEdge(PatternDocument doc, int pieceId, FoldPoint a, FoldPoint b, Vec2 side) => Put(doc, pieceId, FoldKind.Edge, [a, b, new(side)]);

    /// <summary>La pinza cerrada, como cosida: la pieza se corta de la punta al otro borde y se abre por ahí.</summary>
    public static FoldCommand Dart(PatternDocument doc, int pieceId, int dartIndex)
    {
        var darts = doc.PieceOf(pieceId).Darts;
        if (dartIndex < 0 || dartIndex >= darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        var apex = doc.PointOf(darts[dartIndex].ApexPointId);
        return Put(doc, pieceId, FoldKind.Dart, [new(apex.Position, apex.Id)]);
    }

    /// <summary>Uno o dos pliegues: de cada uno, dónde empieza y el punto que va encima de él.</summary>
    public static FoldCommand Pleats(PatternDocument doc, int pieceId, IReadOnlyList<FoldPoint> points) => Put(doc, pieceId, FoldKind.Pleats, points);

    private static (FoldPoint A, FoldPoint B) Ends(PatternDocument doc, int lineId)
    {
        var line = doc.LineOf(lineId);
        return (new(doc.PointOf(line.StartPointId).Position, line.StartPointId), new(doc.PointOf(line.EndPointId).Position, line.EndPointId));
    }

    private static FoldCommand Put(PatternDocument doc, int pieceId, FoldKind kind, IReadOnlyList<FoldPoint> points)
    {
        var piece = doc.PieceOf(pieceId);
        if (doc.FoldOf(pieceId) is not null) throw new ArgumentException("Esa pieza ya está plegada: despliégala antes.");
        if (!PieceFold.CountFits(kind, points.Count)) throw new ArgumentException("Faltan puntos para plegar.");
        var local = doc.PoseOf(pieceId).Inverse();
        var fold = new PieceFold(kind, [.. points.Select(p => p with { At = local.Apply(p.At) })]);
        return new FoldCommand(pieceId, fold, FoldedView.Build(doc, piece, fold)); // si no se puede, lo dice aquí
    }

    /// <summary>Quita el pliegue. Con <paramref name="keepLines"/>, sus líneas de doblez se quedan dibujadas dentro de la pieza.</summary>
    public static ICommand Unfold(PatternDocument doc, int pieceId, bool keepLines)
    {
        doc.PieceOf(pieceId);
        if (doc.FoldOf(pieceId) is null) throw new ArgumentException("Esa pieza no está plegada.");
        return new ApplyEditCommand("Desplegar pieza", d =>
        {
            var batch = new EditBatch();
            batch.Folds[pieceId] = null;
            var piece = d.PieceOf(pieceId);
            if (!keepLines || FoldedView.Of(d, piece) is not { } view) return batch;
            var own = piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => d.LineOf(id).PointIds).Distinct().ToArray();
            var added = new List<InternalLine>();
            foreach (var (a, b) in view.FoldLines)
            {
                bool Same(IReadOnlyList<Vec2> v) => (v[0].DistanceTo(a) < 0.1 && v[^1].DistanceTo(b) < 0.1) || (v[0].DistanceTo(b) < 0.1 && v[^1].DistanceTo(a) < 0.1);
                if (piece.Internals.Any(i => d.LineOf(i.LineId) is var l && l.PointIds.Count == 2 && Same(d.LineVertices(l)))) continue;
                int End(Vec2 at)
                {
                    if (own.Where(id => d.PointOf(id).Position.DistanceTo(at) < 0.01).Select(id => (int?)id).FirstOrDefault() is int there) return there;
                    var id = batch.NewId(d);
                    batch.AddedPoints.Add((id, at, LineRecut.GradeOnContour(d, piece, at)));
                    return id;
                }
                var line = new LineEntity(batch.NewId(d), [End(a), End(b)], LineKind.Straight, null);
                batch.AddedLines.Add(line);
                added.Add(new InternalLine(line.Id, false));
            }
            if (added.Count > 0) batch.ReplacedPieces.Add(piece.WithInternals([.. piece.Internals, .. added]));
            return batch;
        });
    }
}
