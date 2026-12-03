using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Operaciones de Modificar sobre varios puntos a la vez.</summary>
public static class PointEdits
{
    /// <summary>Mueve juntos varios puntos.</summary>
    public static ApplyEditCommand MovePoints(PatternDocument doc, IReadOnlyCollection<int> pointIds, Vec2 delta)
    {
        if (pointIds.Count == 0) throw new ArgumentException("Elige los puntos que quieres mover.");
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto mover los puntos.");
        foreach (var id in pointIds) doc.PointOf(id);
        var ids = pointIds.Distinct().ToArray();
        return new ApplyEditCommand("Mover puntos", d =>
        {
            var batch = new EditBatch();
            foreach (var id in ids) batch.MovedPoints[id] = d.PointOf(id).Position + delta;
            return batch;
        });
    }

    /// <summary>Lleva cada punto a su proyección sobre la recta que pasa por los dos de referencia.</summary>
    public static ApplyEditCommand Align(PatternDocument doc, int firstId, int secondId, IReadOnlyCollection<int> pointIds)
    {
        var a = doc.PointOf(firstId).Position;
        var b = doc.PointOf(secondId).Position;
        return AlignThrough(doc, a, b, pointIds.Where(id => id != firstId && id != secondId).ToArray());
    }

    /// <summary>Lleva cada punto a su proyección sobre la recta que pasa por dos posiciones.</summary>
    public static ApplyEditCommand AlignThrough(PatternDocument doc, Vec2 a, Vec2 b, IReadOnlyCollection<int> pointIds)
    {
        if (a.DistanceTo(b) <= LineEdits.SameSpotMm) throw new ArgumentException("Los dos puntos de referencia están en el mismo sitio.");
        var ids = pointIds.Distinct().ToArray();
        if (ids.Length == 0) throw new ArgumentException("Elige los puntos que quieres alinear.");
        foreach (var id in ids) doc.PointOf(id);
        return new ApplyEditCommand("Alinear puntos", d =>
        {
            var u = (b - a) * (1 / b.DistanceTo(a));
            var batch = new EditBatch();
            foreach (var id in ids)
            {
                var rel = d.PointOf(id).Position - a;
                batch.MovedPoints[id] = a + u * (rel.X * u.X + rel.Y * u.Y);
            }
            return batch;
        });
    }
}
