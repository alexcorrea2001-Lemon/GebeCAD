namespace GebeCAD.Core.Geometry;

/// <summary>
/// Una línea con muchos puntos, repartida en trozos cortos con lo que ocupa cada uno (0.52.1). Para buscar cruces o lo más cercano, los trozos
/// que caen lejos se descartan de una vez, sin mirar sus puntos. El resultado es el mismo que mirándolos todos.
/// </summary>
internal sealed class Stretches
{
    private const int Size = 12;

    private readonly Vec2[] points;
    private readonly (Vec2 Min, Vec2 Max)[] boxes;

    public (Vec2 Min, Vec2 Max) Box { get; }

    public Stretches(Vec2[] points)
    {
        this.points = points;
        boxes = new (Vec2, Vec2)[Math.Max(0, (points.Length - 2) / Size + 1)];
        for (var k = 0; k < boxes.Length; k++) boxes[k] = Around(points.AsSpan(k * Size, Math.Min(Size + 1, points.Length - k * Size)));
        Box = Around(points);
    }

    private static (Vec2 Min, Vec2 Max) Around(ReadOnlySpan<Vec2> points)
    {
        var (x1, y1, x2, y2) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var v in points) (x1, y1, x2, y2) = (Math.Min(x1, v.X), Math.Min(y1, v.Y), Math.Max(x2, v.X), Math.Max(y2, v.Y));
        return (new Vec2(x1, y1), new Vec2(x2, y2));
    }

    /// <summary>Lo menos que puede haber del punto a ese recuadro.</summary>
    private static double To((Vec2 Min, Vec2 Max) box, Vec2 p)
    {
        var x = Math.Max(0, Math.Max(box.Min.X - p.X, p.X - box.Max.X));
        var y = Math.Max(0, Math.Max(box.Min.Y - p.Y, p.Y - box.Max.Y));
        return Math.Sqrt(x * x + y * y);
    }

    /// <summary>Lo menos que puede haber entre dos recuadros.</summary>
    public static double Between((Vec2 Min, Vec2 Max) a, (Vec2 Min, Vec2 Max) b)
    {
        var x = Math.Max(0, Math.Max(a.Min.X - b.Max.X, b.Min.X - a.Max.X));
        var y = Math.Max(0, Math.Max(a.Min.Y - b.Max.Y, b.Min.Y - a.Max.Y));
        return Math.Sqrt(x * x + y * y);
    }

    private static bool Touch((Vec2 Min, Vec2 Max) a, (Vec2 Min, Vec2 Max) b) => Between(a, b) < 1e-6;

    /// <summary>El primer cruce con la otra línea, o null si no se cruzan.</summary>
    public Vec2? FirstCross(Stretches other)
    {
        if (!Touch(Box, other.Box)) return null;
        for (var i = 1; i < points.Length; i++)
        {
            var side = Around(points.AsSpan(i - 1, 2));
            if (!Touch(side, other.Box)) continue;
            for (var k = 0; k < other.boxes.Length; k++)
            {
                if (!Touch(side, other.boxes[k])) continue;
                for (var j = k * Size + 1; j < Math.Min(other.points.Length, (k + 1) * Size + 1); j++)
                    if (Polyline.SegmentIntersection(points[i - 1], points[i], other.points[j - 1], other.points[j]) is { } hit) return hit;
            }
        }
        return null;
    }

    /// <summary>El sitio de esta línea más cercano a <paramref name="p"/> si está a menos de <paramref name="within"/>; si no, null.</summary>
    public (double Distance, Vec2 At)? Closer(Vec2 p, double within)
    {
        (double Distance, Vec2 At)? best = null;
        if (To(Box, p) - 1e-9 >= within) return null;
        for (var k = 0; k < boxes.Length; k++)
        {
            if (To(boxes[k], p) - 1e-9 >= within) continue;
            for (var j = k * Size + 1; j < Math.Min(points.Length, (k + 1) * Size + 1); j++)
            {
                var (a, side) = (points[j - 1], points[j] - points[j - 1]);
                var square = side.Dot(side);
                var q = a + side * (square <= 0 ? 0 : Math.Clamp((p - a).Dot(side) / square, 0, 1));
                var d = q.DistanceTo(p);
                if (d < within) (best, within) = ((d, q), d);
            }
        }
        if (boxes.Length == 0 && points[0].DistanceTo(p) is var only && only < within) best = (only, points[0]);
        return best;
    }

    /// <summary>Una distancia que ya se sabe que hay (de unos cuantos puntos de cada una): lo que esté más lejos no hace falta mirarlo.</summary>
    public double AtMost(Stretches other)
    {
        var (mine, its) = (Math.Max(1, points.Length / 24), Math.Max(1, other.points.Length / 24));
        var best = double.MaxValue;
        for (var i = 0; i < points.Length; i += mine)
            for (var j = 0; j < other.points.Length; j += its)
                best = Math.Min(best, points[i].DistanceTo(other.points[j]));
        return best;
    }
}
