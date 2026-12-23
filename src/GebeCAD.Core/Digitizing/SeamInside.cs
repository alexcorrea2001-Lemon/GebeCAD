using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// La costura que va por dentro del borde del papel (0.50): se sigue todo el borde a la distancia del margen, y las esquinas van donde se
/// cruzan las dos costuras. Los puntos de cada curva se eligen después, sobre esta línea.
/// </summary>
internal static class SeamInside
{
    /// <summary>El camino de cada lado, de esquina a esquina; null si el margen no cabe.</summary>
    public static IReadOnlyList<IReadOnlyList<Vec2>>? Paths(IReadOnlyList<TracedSide> sides, IReadOnlyList<double> margins)
    {
        var n = sides.Count;
        var way = Polygon.SignedArea([.. sides.SelectMany(s => s.Points.Skip(1))]) > 0 ? 1.0 : -1.0;
        Vec2 In(Vec2 t) => new Vec2(-t.Y, t.X) * way;

        // El borde de cada lado metido su margen. Fuera lo que queda más cerca de algún borde que lo que toca: pasada la esquina, o en una
        // curva más cerrada que el margen.
        var inner = new List<Vec2>[n];
        for (var i = 0; i < n; i++)
        {
            // Con la raya de lápiz a la vista no hay nada que meter: la costura es ella.
            if (sides[i].Seam is { } seam)
            {
                inner[i] = [.. seam];
                continue;
            }
            var (before, after) = ((i + n - 1) % n, (i + 1) % n);
            var points = PaperEven(sides[i].Points);
            inner[i] = [];
            for (var k = 0; k < points.Count; k++)
            {
                var p = points[k] + (In((points[Math.Min(points.Count - 1, k + 1)] - points[Math.Max(0, k - 1)]).Normalized()) * margins[i]);
                if (Near(sides[i], p) < margins[i] - 0.05 || Near(sides[before], p) < margins[before] - 0.05 || Near(sides[after], p) < margins[after] - 0.05) continue;
                inner[i].Add(p);
            }
            if (inner[i].Count < 2) return null;
        }

        // La esquina, donde se cruzan las dos costuras seguidas un poco más allá de donde acaban.
        var corners = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var before = (i + n - 1) % n;
            var ((a, ta), (b, tb)) = (End(inner[before], sides[before], true), End(inner[i], sides[i], false));
            var cross = ta.Cross(tb);
            corners[i] = Math.Abs(cross) < 0.05 ? (a + b) * 0.5 : a + (ta * ((b - a).Cross(tb) / cross));
        }

        var paths = new List<IReadOnlyList<Vec2>>();
        for (var i = 0; i < n; i++)
        {
            var (from, to) = (corners[i], corners[(i + 1) % n]);
            var points = sides[i].Points;
            if ((to - from).Dot(points[^1] - points[0]) <= 0) return null;
            paths.Add([from, .. Between(inner[i], from, to), to]);
        }
        return paths;
    }

    private static double Near(TracedSide side, Vec2 p) => Polyline.Closest(side.Points, p).Distance;

    /// <summary>Puntos cada 2 mm, también en las rectas.</summary>
    private static IReadOnlyList<Vec2> PaperEven(IReadOnlyList<Vec2> points)
    {
        var length = Polyline.Length(points);
        var count = Math.Max(2, (int)Math.Ceiling(length / 2));
        return [.. Enumerable.Range(0, count + 1).Select(k => Polyline.AtDistance(points, length * k / count).Point)];
    }

    /// <summary>Lo que hay de una esquina a la otra: la raya suele pasarse un poco.</summary>
    private static IEnumerable<Vec2> Between(IReadOnlyList<Vec2> path, Vec2 from, Vec2 to)
    {
        var (start, end) = (Polyline.Closest(path, from).Along, Polyline.Closest(path, to).Along);
        var along = 0.0;
        for (var i = 0; i < path.Count; i++)
        {
            if (i > 0) along += path[i].DistanceTo(path[i - 1]);
            if (along > start + 1 && along < end - 1 && path[i].DistanceTo(from) > 1.5 && path[i].DistanceTo(to) > 1.5) yield return path[i];
        }
    }

    /// <summary>Dónde acaba (o empieza) ese camino y hacia dónde va ahí. En una recta, con la recta entera.</summary>
    private static (Vec2 At, Vec2 Way) End(IReadOnlyList<Vec2> path, TracedSide side, bool last)
    {
        var tip = last ? path[^1] : path[0];
        Vec2[] near = side.IsStraight ? [.. path.Where(p => p.DistanceTo(path[0]) > 3 && p.DistanceTo(path[^1]) > 3)]
            : side.Seam is null ? [] : [.. path.Where(p => p.DistanceTo(tip) is > 1.5 and < 9)];
        if (near.Length < 4) near = last ? [.. path.TakeLast(5)] : [.. path.Take(5)];
        var (at, way) = SheetView.FitLine(near);
        return side.IsStraight || side.Seam is not null ? (at, way) : (tip, way);
    }
}
