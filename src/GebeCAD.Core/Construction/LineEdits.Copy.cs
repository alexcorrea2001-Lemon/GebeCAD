using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class LineEdits
{
    /// <summary>Copia la línea desplazada (con puntos nuevos y las mismas esquinas).</summary>
    public static AddGeometryCommand Copy(PatternDocument doc, int lineId, Vec2 delta)
    {
        if (!delta.IsFinite || delta.Length <= SameSpotMm) throw new ArgumentException("Indica cuánto desplazar la copia.");
        var line = doc.LineOf(lineId);
        var moved = doc.LineVertices(line).Select(v => v + delta).ToArray();
        return AddGeometryCommand.WithCorners(moved,
            [(line.Kind, moved.Select((_, i) => VertexRef.New(i)).ToArray(), line.Corners.ToArray())], "Copiar línea");
    }

    /// <summary>Copia la línea reflejada respecto a una recta. Los puntos que caen sobre el eje se reutilizan.</summary>
    public static AddGeometryCommand Mirror(PatternDocument doc, int lineId, int axisLineId)
    {
        if (lineId == axisLineId) throw new ArgumentException("Elige una línea distinta del eje.");
        var axis = doc.LineOf(axisLineId);
        if (axis.PointIds.Count != 2) throw new ArgumentException("El eje del espejo tiene que ser una recta.");
        var line = doc.LineOf(lineId);
        var a = doc.LineVertices(axis);
        var dir = a[1] - a[0];
        var u = dir * (1 / dir.Length);
        var newPoints = new List<Vec2>();
        var refs = new List<VertexRef>();
        foreach (var id in line.PointIds)
        {
            var p = doc.PointOf(id).Position;
            var rel = p - a[0];
            var foot = a[0] + u * (rel.X * u.X + rel.Y * u.Y);
            var reflected = foot * 2 - p;
            if (reflected.DistanceTo(p) <= SameSpotMm) refs.Add(VertexRef.Existing(id));
            else
            {
                refs.Add(VertexRef.New(newPoints.Count));
                newPoints.Add(reflected);
            }
        }
        if (newPoints.Count == 0) throw new ArgumentException("La línea está sobre el eje; su espejo sería ella misma.");
        return AddGeometryCommand.WithCorners(newPoints, [(line.Kind, refs, line.Corners.ToArray())], "Línea espejo");
    }

    /// <summary>
    /// Quita los puntos intermedios (que no sean esquina ni los use otra línea) cuya ausencia no
    /// separa la línea de su forma original más de la tolerancia.
    /// </summary>
    public static ApplyEditCommand Reduce(PatternDocument doc, IReadOnlyList<int> lineIds, double toleranceMm = 0.5)
    {
        if (!double.IsFinite(toleranceMm) || toleranceMm <= 0 || toleranceMm > 50)
            throw new ArgumentException("La tolerancia debe estar entre 0 y 50 mm.");
        if (lineIds.Count == 0) throw new ArgumentException("Elige al menos una línea.");
        ReduceBatch(doc, lineIds, toleranceMm, out var removed);
        if (removed == 0) throw new ArgumentException("No había puntos que quitar sin cambiar la forma.");
        return new ApplyEditCommand("Reducir puntos", d => ReduceBatch(d, lineIds, toleranceMm, out _));
    }

    private static EditBatch ReduceBatch(PatternDocument doc, IReadOnlyList<int> lineIds, double tol, out int removed)
    {
        const int segments = 16;
        var batch = new EditBatch();
        removed = 0;
        foreach (var lineId in lineIds.Distinct())
        {
            var line = doc.LineOf(lineId);
            var ids = line.PointIds.ToList();
            var corners = line.Corners.ToHashSet();
            var original = LineGeometry.Sample(doc.LineVertices(line), line.Corners, segments);
            var changed = true;
            while (changed)
            {
                changed = false;
                for (var k = 1; k < ids.Count - 1; k++)
                {
                    var id = ids[k];
                    if (corners.Contains(k) || ids.Count(x => x == id) > 1) continue;
                    if (doc.Lines.Any(o => o.Id != lineId && o.Uses(id))) continue;
                    var tryIds = ids.Where((_, i) => i != k).ToArray();
                    var tryCorners = corners.Select(c => c > k ? c - 1 : c).ToHashSet();
                    var shape = LineGeometry.Sample(tryIds.Select(x => doc.PointOf(x).Position).ToArray(), tryCorners, segments);
                    if (LineParts.Deviation(shape, original) > tol) continue;
                    ids = tryIds.ToList();
                    corners = tryCorners;
                    batch.RemovedPoints.Add(id);
                    removed++;
                    changed = true;
                    k--;
                }
            }
            if (ids.Count == line.PointIds.Count) continue;
            var updated = line.WithPoints(ids, corners);
            batch.ReplacedLines.Add(updated);
            ClampNotches(doc, batch, lineId, Polyline.Length(LineGeometry.Sample(ids.Select(x => doc.PointOf(x).Position).ToArray(), updated.Corners)));
        }
        batch.Note = removed == 1 ? "Se ha quitado 1 punto." : $"Se han quitado {removed} puntos.";
        return batch;
    }
}
