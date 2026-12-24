namespace GebeCAD.Core.Geometry;

/// <summary>Polígonos cerrados dados por sus vértices (sin repetir el primero al final).</summary>
public static partial class Polygon
{
    /// <summary>Área con signo: positiva si los vértices van en sentido antihorario.</summary>
    public static double SignedArea(IReadOnlyList<Vec2> pts)
    {
        double sum = 0;
        for (var i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }
        return sum / 2;
    }

    public static bool Contains(IReadOnlyList<Vec2> pts, Vec2 p)
    {
        return Contains(Polyline.AsSpan(pts), p);
    }

    private static bool Contains(ReadOnlySpan<Vec2> pts, Vec2 p)
    {
        var inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            var a = pts[i];
            var b = pts[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    public static Vec2 Centroid(IReadOnlyList<Vec2> pts)
    {
        var area = SignedArea(pts);
        if (Math.Abs(area) < 1e-12)
            return new Vec2(pts.Average(p => p.X), pts.Average(p => p.Y));
        double cx = 0, cy = 0;
        for (var i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            var cross = a.X * b.Y - b.X * a.Y;
            cx += (a.X + b.X) * cross;
            cy += (a.Y + b.Y) * cross;
        }
        return new Vec2(cx / (6 * area), cy / (6 * area));
    }

    /// <summary>Perímetro del polígono cerrado.</summary>
    public static double Perimeter(IReadOnlyList<Vec2> pts) =>
        pts.Count < 2 ? 0 : Polyline.Length(pts) + pts[^1].DistanceTo(pts[0]);
}
