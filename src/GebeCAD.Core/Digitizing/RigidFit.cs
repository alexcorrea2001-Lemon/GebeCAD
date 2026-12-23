using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Pone un contorno encima de otro moviéndolo y girándolo, sin estirarlo ni darle la vuelta.</summary>
public static class RigidFit
{
    /// <summary>El movimiento que mejor lleva <paramref name="from"/> sobre <paramref name="to"/> (contornos cerrados).</summary>
    public static Affine2 Onto(IReadOnlyList<Vec2> from, IReadOnlyList<Vec2> to) => Best(from, to).Move;

    /// <summary>El movimiento y lo que se separa de media.</summary>
    public static (Affine2 Move, double Gap) Best(IReadOnlyList<Vec2> from, IReadOnlyList<Vec2> to)
    {
        var points = PaperFinder.Even(from, Polygon.Perimeter(from) / 160);
        var target = PaperFinder.Even(to, Polygon.Perimeter(to) / 400);
        Vec2[] ring = [.. target, target[0]];
        var (a, b) = (Polygon.Centroid(from), Polygon.Centroid(to));
        var tries = Enumerable.Range(0, 48).Select(k => Improve(Affine2.Translation(a * -1).Then(Affine2.Rotation(Vec2.Zero, k * Math.PI / 24)).Then(Affine2.Translation(b)), points, ring, 6)).OrderBy(t => t.Gap).Take(4);
        return tries.Select(t => Improve(t.Move, points, ring, 60)).MinBy(t => t.Gap);
    }

    private static (Affine2 Move, double Gap) Improve(Affine2 move, Vec2[] points, Vec2[] ring, int rounds)
    {
        var gap = double.MaxValue;
        for (var round = 0; round < rounds; round++)
        {
            var moved = points.Select(move.Apply).ToArray();
            var hits = moved.Select(p => Polyline.Closest(ring, p)).ToArray();
            var now = hits.Average(h => h.Distance);
            if (gap - now < 1e-7 && round > 2) break;
            gap = now;
            var (ca, cb) = (Mean(moved), Mean(hits.Select(h => h.Point)));
            double c = 0, s = 0;
            for (var i = 0; i < moved.Length; i++)
            {
                var (u, v) = (moved[i] - ca, hits[i].Point - cb);
                (c, s) = (c + u.Dot(v), s + u.Cross(v));
            }
            move = move.Then(Affine2.Rotation(ca, Math.Atan2(s, c))).Then(Affine2.Translation(cb - ca));
        }
        return (move, points.Average(p => Polyline.Closest(ring, move.Apply(p)).Distance));
    }

    private static Vec2 Mean(IEnumerable<Vec2> points)
    {
        var (sum, n) = (Vec2.Zero, 0);
        foreach (var p in points) (sum, n) = (sum + p, n + 1);
        return sum * (1.0 / n);
    }
}
