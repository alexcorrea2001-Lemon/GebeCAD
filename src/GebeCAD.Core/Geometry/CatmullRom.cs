namespace GebeCAD.Core.Geometry;

/// <summary>
/// Curva que pasa por todos los puntos dados (Catmull-Rom centrípeta, sin bucles ni picos).
/// En los extremos se prolonga con una parábola por los tres últimos puntos, para que la
/// curva no se aplane al final.
/// </summary>
public static class CatmullRom
{
    public const int DefaultSegmentsPerSpan = 64;

    /// <summary>Muestrea la curva en una polilínea. Incluye exactamente los puntos de paso.</summary>
    public static IReadOnlyList<Vec2> Sample(IReadOnlyList<Vec2> through, int segmentsPerSpan = DefaultSegmentsPerSpan)
    {
        if (segmentsPerSpan < 1) throw new ArgumentOutOfRangeException(nameof(segmentsPerSpan));
        var p = Polyline.Dedupe(through);
        if (p.Count <= 2) return p;

        var result = new List<Vec2>((p.Count - 1) * segmentsPerSpan + 1) { p[0] };
        for (var i = 0; i < p.Count - 1; i++)
        {
            var p0 = i > 0 ? p[i - 1] : p.Count >= 3 ? p[0] * 3 - p[1] * 3 + p[2] : p[0] * 2 - p[1];
            var p1 = p[i];
            var p2 = p[i + 1];
            var p3 = i + 2 < p.Count ? p[i + 2] : p[^1] * 3 - p[^2] * 3 + p[^3];

            var t0 = 0.0;
            var t1 = t0 + Knot(p0, p1);
            var t2 = t1 + Knot(p1, p2);
            var t3 = t2 + Knot(p2, p3);
            for (var k = 1; k <= segmentsPerSpan; k++)
            {
                if (k == segmentsPerSpan) { result.Add(p2); break; }
                var t = t1 + (t2 - t1) * k / segmentsPerSpan;
                var a1 = Lerp(p0, p1, t0, t1, t);
                var a2 = Lerp(p1, p2, t1, t2, t);
                var a3 = Lerp(p2, p3, t2, t3, t);
                var b1 = Lerp(a1, a2, t0, t2, t);
                var b2 = Lerp(a2, a3, t1, t3, t);
                result.Add(Lerp(b1, b2, t1, t2, t));
            }
        }
        return result;
    }

    private static double Knot(Vec2 a, Vec2 b) => Math.Max(Math.Sqrt(a.DistanceTo(b)), 1e-9);

    private static Vec2 Lerp(Vec2 a, Vec2 b, double ta, double tb, double t) =>
        a * ((tb - t) / (tb - ta)) + b * ((t - ta) / (tb - ta));
}
