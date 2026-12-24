using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Cómo se interpreta el valor de Cambiar largo.</summary>
public enum LengthMode
{
    /// <summary>Se suma al largo actual (negativo acorta).</summary>
    Add,

    /// <summary>Es el largo final.</summary>
    Total,
}

public static partial class LineEdits
{
    /// <summary>
    /// Cambia el largo de la línea moviendo uno de sus extremos (las líneas que lo usan lo siguen).
    /// Al acortar se recorta por la propia línea; al alargar, un tramo recto sigue su dirección y uno
    /// curvo se prolonga por la tangente final hasta el largo pedido.
    /// </summary>
    public static ApplyEditCommand ChangeLength(PatternDocument doc, int lineId, bool atStart, LengthMode mode, double valueMm)
    {
        var line = doc.LineOf(lineId);
        var length = doc.LineLength(line);
        if (!double.IsFinite(valueMm)) throw new ArgumentException("El valor no es válido.");
        var target = mode == LengthMode.Add ? length + valueMm : valueMm;
        if (target <= 0.1) throw new ArgumentException("La línea quedaría sin largo.");
        if (Math.Abs(target - length) <= SameSpotMm) throw new ArgumentException("La línea ya tiene ese largo.");
        return new ApplyEditCommand("Cambiar largo", d => LengthBatch(d, d.LineOf(lineId), atStart, target));
    }

    /// <summary>
    /// Lo mismo por las dos puntas a la vez (0.54): la cantidad se añade (o se quita) en cada una; con el largo total, la diferencia se reparte a medias.
    /// </summary>
    public static ICommand ChangeLengthBoth(PatternDocument doc, int lineId, LengthMode mode, double valueMm)
    {
        var length = doc.LineLength(doc.LineOf(lineId));
        if (!double.IsFinite(valueMm)) throw new ArgumentException("El valor no es válido.");
        var each = mode == LengthMode.Add ? valueMm : (valueMm - length) / 2;
        if (length + 2 * each <= 0.1) throw new ArgumentException("La línea quedaría sin largo.");
        if (Math.Abs(each) <= SameSpotMm / 2) throw new ArgumentException("La línea ya tiene ese largo.");
        return new SequenceCommand("Cambiar largo por las dos puntas",
            d => ChangeLength(d, lineId, true, LengthMode.Total, length + each), d => ChangeLength(d, lineId, false, LengthMode.Total, length + 2 * each));
    }

    /// <summary>Alarga la línea por las dos puntas hasta las que tenga delante (0.54).</summary>
    public static ICommand ExtendBoth(PatternDocument doc, int lineId)
    {
        ExtendTo(doc, lineId, true);
        return new SequenceCommand("Alargar hasta las líneas", d => ExtendTo(d, lineId, true), d => ExtendTo(d, lineId, false));
    }

    /// <summary>
    /// Largo que tendría la línea si el extremo elegido se lleva hasta donde apunta el ratón: la
    /// proyección del cursor sobre la línea prolongada por ese extremo.
    /// </summary>
    public static double LengthToward(PatternDocument doc, int lineId, bool atStart, Vec2 cursor)
    {
        var line = doc.LineOf(lineId);
        var poly = doc.LinePolyline(line).ToList();
        if (atStart) poly.Reverse();
        var length = Polyline.Length(poly);
        var (_, tangent) = Polyline.AtDistance(poly, length);
        poly.Add(poly[^1] + tangent * 100000);
        return Math.Max(Polyline.Closest(poly, cursor).Along, 0);
    }

    /// <summary>
    /// Alarga la línea por ese extremo hasta que toque la que tiene delante (0.49), o la que se diga: esa puede también cruzarla, y entonces la acorta
    /// hasta ahí. <paramref name="near"/>: si se encuentran en varios sitios, el más cercano a ese.
    /// </summary>
    public static ApplyEditCommand ExtendTo(PatternDocument doc, int lineId, bool atStart, int? targetId = null, Vec2? near = null)
    {
        var line = doc.LineOf(lineId);
        var poly = doc.LinePolyline(line).ToList();
        if (atStart) poly.Reverse();
        var length = Polyline.Length(poly);
        var end = poly[^1];
        Vec2[] ray = [end, end + Polyline.AtDistance(poly, length).Tangent * 100000];
        var hits = new List<(double Length, Vec2 At)>();
        if (targetId is int target)
        {
            if (target == lineId) throw new ArgumentException("Elige otra línea: hasta dónde se alarga.");
            var wall = doc.LinePolyline(doc.LineOf(target));
            hits.AddRange(Polyline.Intersections(ray, wall).Select(p => (length + p.DistanceTo(end), p)));
            hits.AddRange(Polyline.Intersections(poly, wall).Select(p => (Polyline.Closest(poly, p).Along, p)));
        }
        else
        {
            var hidden = doc.UntouchableGeometry().Lines;
            hits.AddRange(doc.Lines.Where(l => l.Id != lineId && !hidden.Contains(l.Id)).SelectMany(l => Polyline.Intersections(ray, doc.LinePolyline(l))).Select(p => (length + p.DistanceTo(end), p)));
        }
        hits.RemoveAll(h => Math.Abs(h.Length - length) <= SameSpotMm || h.Length <= 0.1);
        if (hits.Count == 0)
            throw new ArgumentException(targetId is null ? "Por ese lado no hay ninguna línea en el camino." : "Esas dos líneas no se encuentran, ni alargando la primera por ese lado.");
        var to = near is { } at ? hits.MinBy(h => h.At.DistanceTo(at)) : hits.MinBy(h => Math.Abs(h.Length - length));
        return new ApplyEditCommand("Alargar hasta la línea", d =>
        {
            var batch = LengthBatch(d, d.LineOf(lineId), atStart, to.Length);
            // Una curva alargada cambia un poco de forma: se fija la punta justo en la otra línea.
            batch.MovedPoints[atStart ? line.StartPointId : line.EndPointId] = to.At;
            return batch;
        });
    }

    private static EditBatch LengthBatch(PatternDocument doc, LineEntity line, bool atStart, double target)
    {
        var batch = new EditBatch();
        var n = line.PointIds.Count;
        // Se trabaja siempre «por el fin»: si se cambia el inicio, se recorre la línea al revés.
        var ids = atStart ? line.PointIds.Reverse().ToArray() : line.PointIds.ToArray();
        var corners = (atStart ? line.Corners.Select(c => n - 1 - c) : line.Corners).ToHashSet();
        var vertices = ids.Select(id => doc.PointOf(id).Position).ToArray();
        var poly = LineGeometry.Sample(vertices, corners);
        var length = Polyline.Length(poly);
        var endId = ids[^1];
        int[] newIds;
        HashSet<int> newCorners;

        if (target < length)
        {
            var alongs = LineGeometry.VertexAlongs(vertices, corners);
            var keep = Enumerable.Range(0, n - 1).Where(i => alongs[i] < target - SameSpotMm).ToArray();
            var (part, _) = Polyline.Split(poly, target);
            batch.MovedPoints[endId] = part[^1];
            var kept = keep.Select(i => ids[i]).Append(endId).ToArray();
            var keptCorners = corners.Where(c => c < keep.Length).ToHashSet();
            // El último punto conservado: si era esquina, lo sigue siendo (salvo que pase a ser extremo).
            (newIds, newCorners) = LineParts.KeepShape(doc, batch, kept, keptCorners.Where(c => c < kept.Length - 1).ToArray(), part);
            foreach (var removed in ids.Except(newIds))
                if (!doc.Lines.Any(o => o.Id != line.Id && o.Uses(removed))) batch.RemovedPoints.Add(removed);
        }
        else
        {
            var straightEnd = n == 2 || corners.Contains(n - 2);
            var end = vertices[^1];
            if (straightEnd)
            {
                var u = (vertices[^1] - vertices[^2]) * (1 / vertices[^1].DistanceTo(vertices[^2]));
                batch.MovedPoints[endId] = end + u * (target - length);
            }
            else
            {
                var (_, tangent) = Polyline.AtDistance(poly, length);
                double LengthWith(double dist)
                {
                    var moved = vertices.ToArray();
                    moved[^1] = end + tangent * dist;
                    return Polyline.Length(LineGeometry.Sample(moved, corners));
                }
                double lo = 0, hi = Math.Max(target - length, 1);
                for (var i = 0; i < 30 && LengthWith(hi) < target; i++) hi *= 2;
                for (var i = 0; i < 60 && hi - lo > 1e-6; i++)
                {
                    var mid = (lo + hi) / 2;
                    if (LengthWith(mid) < target) lo = mid;
                    else hi = mid;
                }
                batch.MovedPoints[endId] = end + tangent * ((lo + hi) / 2);
            }
            newIds = ids;
            newCorners = corners;
        }

        var count = newIds.Length;
        var finalIds = atStart ? newIds.Reverse().ToArray() : newIds;
        var finalCorners = atStart ? newCorners.Select(c => count - 1 - c).ToArray() : newCorners.ToArray();
        var updated = line.WithPoints(finalIds, finalCorners);
        batch.ReplacedLines.Add(updated);

        // Piquetes: se miden desde el inicio; si el que cambia es el inicio, se desplazan.
        var shift = atStart ? target - length : 0;
        foreach (var piece in doc.Pieces.Where(p => p.UsesLine(line.Id)))
        {
            var notches = piece.Notches
                .Select(nt => nt.LineId == line.Id ? nt with { AlongMm = nt.AlongMm + shift } : nt)
                .Where(nt => nt.LineId != line.Id || (nt.AlongMm >= 0 && nt.AlongMm <= target))
                .ToArray();
            if (!notches.SequenceEqual(piece.Notches)) batch.ReplacedPieces.Add(piece.WithNotches(notches));
        }
        return batch;
    }
}
