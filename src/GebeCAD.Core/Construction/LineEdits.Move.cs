using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class LineEdits
{
    /// <summary>
    /// Desplaza la línea en paralelo, hacia el lado de <paramref name="sideHint"/>. Si a un extremo llega
    /// una sola línea más y su tramo junto a ese punto es recto, esa línea se alarga o acorta en su propia
    /// dirección hasta tocar la línea movida (subir un bajo deja los costados rectos).
    /// </summary>
    public static ApplyEditCommand MoveParallel(PatternDocument doc, int lineId, double distanceMm, Vec2 sideHint)
    {
        if (!double.IsFinite(distanceMm) || distanceMm <= SameSpotMm) throw new ArgumentException("La distancia debe ser mayor que 0.");
        doc.LineOf(lineId);
        return new ApplyEditCommand("Mover paralelo", d =>
        {
            var line = d.LineOf(lineId);
            var vertices = d.LineVertices(line);
            var sign = Construct.SideSign(d.LinePolyline(line), sideHint);
            var moved = LineGeometry.OffsetVertices(vertices, line.Corners, sign * distanceMm);
            var movedPoly = LineGeometry.Sample(moved, line.Corners);
            var batch = new EditBatch();
            for (var i = 0; i < moved.Length; i++) batch.MovedPoints[line.PointIds[i]] = moved[i];
            if (line.StartPointId != line.EndPointId)
            {
                var startTangent = Polyline.AtDistance(movedPoly, 0).Tangent;
                var endTangent = Polyline.AtDistance(movedPoly, Polyline.Length(movedPoly)).Tangent;
                Follow(d, line, line.StartPointId, moved[0], startTangent, distanceMm, batch);
                Follow(d, line, line.EndPointId, moved[^1], endTangent, distanceMm, batch);
            }
            return batch;
        });
    }

    /// <summary>Lleva el extremo movido al cruce con la prolongación de su única línea vecina, si es recta.</summary>
    private static void Follow(PatternDocument doc, LineEntity line, int endId, Vec2 movedEnd, Vec2 tangent, double distance, EditBatch batch)
    {
        var others = doc.Lines.Where(o => o.Id != line.Id && o.Uses(endId)).ToArray();
        if (others.Length != 1) return;
        var nb = others[0];
        int adjacent;
        if (nb.StartPointId == endId && nb.IsCorner(1)) adjacent = nb.PointIds[1];
        else if (nb.EndPointId == endId && nb.IsCorner(nb.PointIds.Count - 2)) adjacent = nb.PointIds[^2];
        else return;
        if (line.Uses(adjacent)) return;
        var a = doc.PointOf(adjacent).Position;
        var dir = doc.PointOf(endId).Position - a;
        var cross = tangent.X * dir.Y - tangent.Y * dir.X;
        if (Math.Abs(cross) < 1e-9 * Math.Max(dir.Length, 1)) return;
        // movedEnd + tangent·s = a + dir·t
        var rel = a - movedEnd;
        var s = (rel.X * dir.Y - rel.Y * dir.X) / cross;
        var hit = movedEnd + tangent * s;
        if (hit.DistanceTo(movedEnd) > 100 * distance + 1000) return;
        batch.MovedPoints[endId] = hit;
    }

    /// <summary>Traslada la línea entera.</summary>
    public static ApplyEditCommand Translate(PatternDocument doc, int lineId, Vec2 delta)
    {
        if (!delta.IsFinite || delta.Length <= SameSpotMm) throw new ArgumentException("Indica cuánto mover la línea.");
        doc.LineOf(lineId);
        return new ApplyEditCommand("Mover línea", d =>
        {
            var batch = new EditBatch();
            foreach (var id in d.LineOf(lineId).PointIds.Distinct()) batch.MovedPoints[id] = d.PointOf(id).Position + delta;
            return batch;
        });
    }

    /// <summary>Gira la línea sobre uno de sus extremos; ángulo en grados, positivo en sentido antihorario.</summary>
    public static ApplyEditCommand Rotate(PatternDocument doc, int lineId, bool pivotAtStart, double angleDegrees)
    {
        if (!double.IsFinite(angleDegrees) || Math.Abs(Math.IEEERemainder(angleDegrees, 360)) < 1e-9)
            throw new ArgumentException("Indica un ángulo distinto de 0°.");
        doc.LineOf(lineId);
        return new ApplyEditCommand("Girar línea", d =>
        {
            var line = d.LineOf(lineId);
            var pivotId = pivotAtStart ? line.StartPointId : line.EndPointId;
            return RotateBatch(d, line, pivotId, angleDegrees * Math.PI / 180);
        });
    }

    /// <summary>Ángulo (grados) que hay que girar la línea sobre su eje para que su otro extremo apunte hacia <paramref name="target"/>.</summary>
    public static double AngleToward(PatternDocument doc, int lineId, bool pivotAtStart, Vec2 target)
    {
        var line = doc.LineOf(lineId);
        var pivot = doc.PointOf(pivotAtStart ? line.StartPointId : line.EndPointId).Position;
        var other = doc.PointOf(pivotAtStart ? line.EndPointId : line.StartPointId).Position;
        var from = other - pivot;
        var to = target - pivot;
        if (to.Length <= SameSpotMm || from.Length <= SameSpotMm) return 0;
        return Math.IEEERemainder(Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X), 2 * Math.PI) * 180 / Math.PI;
    }

    /// <summary>Gira la línea sobre un extremo hasta que el otro apunte hacia una posición (girar con el cursor).</summary>
    public static ApplyEditCommand RotateToward(PatternDocument doc, int lineId, bool pivotAtStart, Vec2 target) =>
        Rotate(doc, lineId, pivotAtStart, AngleToward(doc, lineId, pivotAtStart, target));

    private static EditBatch RotateBatch(PatternDocument doc, LineEntity line, int pivotId, double radians)
    {
        var pivot = doc.PointOf(pivotId).Position;
        var (sin, cos) = Math.SinCos(radians);
        var batch = new EditBatch();
        foreach (var id in line.PointIds.Distinct())
        {
            if (id == pivotId) continue;
            var r = doc.PointOf(id).Position - pivot;
            batch.MovedPoints[id] = pivot + new Vec2(r.X * cos - r.Y * sin, r.X * sin + r.Y * cos);
        }
        return batch;
    }

    /// <summary>Gira una recta sobre uno de sus extremos hasta dejarla paralela a otra recta, sin cambiar su largo.</summary>
    public static ApplyEditCommand MakeParallel(PatternDocument doc, int referenceLineId, int lineId, bool pivotAtStart)
    {
        if (referenceLineId == lineId) throw new ArgumentException("Elige dos líneas distintas.");
        var reference = doc.LineOf(referenceLineId);
        var line = doc.LineOf(lineId);
        if (reference.PointIds.Count != 2 || line.PointIds.Count != 2) throw new ArgumentException("Hacer paralela solo funciona con rectas.");
        return new ApplyEditCommand("Hacer paralela", d =>
        {
            var r = d.LineVertices(d.LineOf(referenceLineId));
            var l = d.LineOf(lineId);
            var v = d.LineVertices(l);
            var pivotId = pivotAtStart ? l.StartPointId : l.EndPointId;
            var dirLine = pivotAtStart ? v[1] - v[0] : v[0] - v[1];
            var dirRef = r[1] - r[0];
            var angle = Math.Atan2(dirRef.Y, dirRef.X) - Math.Atan2(dirLine.Y, dirLine.X);
            // Se elige el sentido de la referencia o el contrario: el que pide girar menos.
            angle = Math.IEEERemainder(angle, Math.PI);
            if (Math.Abs(angle) < 1e-9) throw new ArgumentException("Las líneas ya son paralelas.");
            return RotateBatch(d, l, pivotId, angle);
        });
    }
}
