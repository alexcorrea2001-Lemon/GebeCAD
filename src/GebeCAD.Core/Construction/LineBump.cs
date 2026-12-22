using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Topar con una línea (0.30): cuánto se mueve o se gira una línea hasta que toca a otra.</summary>
public static class LineBump
{
    /// <summary>Lo que hay que mover la línea en esa dirección hasta tocar a la otra; null si no la toca.</summary>
    public static double? Distance(PatternDocument doc, int lineId, Vec2 direction, int targetLineId)
    {
        if (lineId == targetLineId) throw new ArgumentException("Elige otra línea con la que topar.");
        if (!direction.IsFinite || direction.Length < 1e-9) return null;
        var u = direction.Normalized();
        var (mine, target) = (doc.LinePolyline(doc.LineOf(lineId)), doc.LinePolyline(doc.LineOf(targetLineId)));
        // El primer choque es siempre de un vértice de una contra un tramo de la otra.
        return Min(Hits(mine, target, u).Concat(Hits(target, mine, u * -1)));
    }

    private static IEnumerable<double> Hits(IReadOnlyList<Vec2> from, IReadOnlyList<Vec2> to, Vec2 u)
    {
        foreach (var p in from)
            for (var i = 1; i < to.Count; i++)
            {
                var s = to[i] - to[i - 1];
                var denom = u.Cross(s);
                if (Math.Abs(denom) < 1e-12 * Math.Max(1, s.Length)) continue;
                var rel = to[i - 1] - p;
                var (t, k) = (rel.Cross(s) / denom, rel.Cross(u) / denom);
                if (k is >= -1e-9 and <= 1 + 1e-9 && t > LineEdits.SameSpotMm) yield return t;
            }
    }

    /// <summary>Grados que hay que girar la línea sobre ese eje, en ese sentido, hasta tocar a la otra (negativo = horario); null si no la toca.</summary>
    public static double? Angle(PatternDocument doc, int lineId, Vec2 pivot, int targetLineId, bool counterClockwise)
    {
        if (lineId == targetLineId) throw new ArgumentException("Elige otra línea con la que topar.");
        var (mine, target) = (doc.LinePolyline(doc.LineOf(lineId)), doc.LinePolyline(doc.LineOf(targetLineId)));
        var sign = counterClockwise ? 1 : -1;
        var best = Min(Turns(mine, target, pivot, sign).Concat(Turns(target, mine, pivot, -sign)));
        return best is double a ? a * sign : null;
    }

    /// <summary>Giros (grados, positivos en el sentido pedido) que llevan cada vértice de una sobre la otra.</summary>
    private static IEnumerable<double> Turns(IReadOnlyList<Vec2> from, IReadOnlyList<Vec2> to, Vec2 pivot, int sign)
    {
        foreach (var p in from)
        {
            var r = p.DistanceTo(pivot);
            if (r < LineEdits.SameSpotMm) continue;
            var a0 = Math.Atan2(p.Y - pivot.Y, p.X - pivot.X);
            for (var i = 1; i < to.Count; i++)
            {
                var a = to[i - 1] - pivot;
                var d = to[i] - to[i - 1];
                var (qa, qb, qc) = (d.Dot(d), 2 * a.Dot(d), a.Dot(a) - r * r);
                if (qa < 1e-12) continue;
                var disc = qb * qb - 4 * qa * qc;
                // Rozar en la punta justa cuenta: por redondeo puede salir un pelo negativo.
                if (disc < -1e-6 * qa * r * r) continue;
                var root = Math.Sqrt(Math.Max(disc, 0));
                foreach (var t in new[] { (-qb - root) / (2 * qa), (-qb + root) / (2 * qa) })
                {
                    if (t is < -1e-7 or > 1 + 1e-7) continue;
                    var hit = a + d * t;
                    var turn = (Math.Atan2(hit.Y, hit.X) - a0) * sign * 180 / Math.PI;
                    turn = (turn % 360 + 360) % 360;
                    if (turn is > 1e-3 and < 360 - 1e-3) yield return turn;
                }
            }
        }
    }

    private static double? Min(IEnumerable<double> values)
    {
        double? best = null;
        foreach (var v in values) if (best is null || v < best) best = v;
        return best;
    }
}
