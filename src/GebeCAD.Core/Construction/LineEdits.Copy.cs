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

    /// <summary>Varias copias, cada una desplazada lo mismo que la anterior (0.30).</summary>
    public static AddGeometryCommand CopyMany(PatternDocument doc, int lineId, Vec2 delta, int count)
    {
        if (count is < 1 or > 100) throw new ArgumentException("El número de copias debe estar entre 1 y 100.");
        if (count == 1) return Copy(doc, lineId, delta);
        if (!delta.IsFinite || delta.Length <= SameSpotMm) throw new ArgumentException("Indica cuánto desplazar la copia.");
        var line = doc.LineOf(lineId);
        var vertices = doc.LineVertices(line);
        var points = new List<Vec2>();
        var lines = new List<(LineKind Kind, IReadOnlyList<VertexRef> Vertices, IReadOnlyCollection<int> Corners)>();
        for (var k = 1; k <= count; k++)
        {
            var first = points.Count;
            points.AddRange(vertices.Select(v => v + delta * k));
            lines.Add((line.Kind, vertices.Select((_, i) => VertexRef.New(first + i)).ToArray(), line.Corners.ToArray()));
        }
        return AddGeometryCommand.WithCorners(points, lines, $"{count} copias de línea");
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
        var grades = new List<IReadOnlyList<Vec2>?>();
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
                // Como en AccuMark, la copia lleva las reglas de escalado, también reflejadas (0.30).
                grades.Add(doc.PointOf(id).Grade?.Select(g => u * (2 * g.Dot(u)) - g).ToArray());
            }
        }
        if (newPoints.Count == 0) throw new ArgumentException("La línea está sobre el eje; su espejo sería ella misma.");
        return AddGeometryCommand.WithCorners(newPoints, [(line.Kind, refs, line.Corners.ToArray())], "Línea espejo", grades);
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
