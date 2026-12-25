using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Por dónde va la costura de cada lado del papel (1.1.0). <c>Paths</c>: su camino, de esquina a esquina; null en los lados que son solo la punta de
/// una esquina (más cortos que el margen): ahí la costura pasa de un vecino al otro. <c>Refused</c>: lados donde el margen no cabe y se quedan sin él.
/// </summary>
internal sealed record SeamPlan(IReadOnlyList<IReadOnlyList<Vec2>?> Paths, IReadOnlyList<int> Refused);

/// <summary>
/// La costura que va por dentro del borde del papel (0.50): se sigue todo el borde a la distancia del margen, y las esquinas van donde se
/// cruzan las dos costuras. Los puntos de cada curva se eligen después, sobre esta línea.
/// </summary>
internal static class SeamInside
{
    /// <summary>Un lado puede ser la punta de una esquina si no pasa de tantas veces el margen, ni de estos mm.</summary>
    private const double TipMargins = 3, LongestTipMm = 45;

    /// <summary>Siempre hay costura: lo que no cabe se quita de donde menos estorba, y se dice cuál es.</summary>
    public static SeamPlan Plan(IReadOnlyList<TracedSide> sides, IReadOnlyList<double> margins)
    {
        var n = sides.Count;
        double[] left = [.. margins];
        var kept = Enumerable.Range(0, n).Where(i => !sides[i].IsTip).ToList();
        if (kept.Count < 3) kept = [.. Enumerable.Range(0, n)];
        var refused = new List<int>();
        for (var round = 0; round < 3 * n; round++)
        {
            var (paths, wrong) = Try(sides, left, kept);
            if (wrong.Count == 0) return new SeamPlan(paths, refused);
            // El más corto de los que fallan, o de sus vecinos: es el que estorba.
            bool IsTip(int k)
            {
                var (side, before, after) = (kept[k], kept[(k + kept.Count - 1) % kept.Count], kept[(k + 1) % kept.Count]);
                return kept.Count > 3 && left[side] > 0 && sides[side].Drawn is null && sides[side].LengthMm < Math.Min(LongestTipMm, TipMargins * Math.Max(left[side], Math.Min(left[before], left[after])));
            }
            var near = wrong.Concat(wrong.SelectMany(k => new[] { (k + 1) % kept.Count, (k + kept.Count - 1) % kept.Count })).Distinct().ToArray();
            var tips = (wrong.Any(IsTip) ? wrong.Where(IsTip) : near.Where(IsTip)).ToArray();
            if (tips.Length > 0)
            {
                kept.RemoveAt(tips.MinBy(k => sides[kept[k]].LengthMm));
                continue;
            }
            var bad = near.Where(k => left[kept[k]] > 0).ToArray();
            if (bad.Length == 0) break;
            var culprit = kept[bad.MinBy(k => (wrong.Contains(k) ? 0 : 1, sides[kept[k]].LengthMm))];
            left[culprit] = 0;
            refused.Add(culprit);
        }
        // Nada cabe: la costura es el borde.
        return new SeamPlan([.. sides.Select(s => s.Points)], [.. Enumerable.Range(0, n).Where(i => margins[i] > 0)]);
    }

    /// <summary>El camino de cada lado que cuenta, y cuáles de ellos (por su orden) no caben.</summary>
    private static (IReadOnlyList<Vec2>?[] Paths, List<int> Wrong) Try(IReadOnlyList<TracedSide> sides, IReadOnlyList<double> margins, IReadOnlyList<int> kept)
    {
        var n = kept.Count;
        var way = Polygon.SignedArea([.. sides.SelectMany(s => s.Points.Skip(1))]) > 0 ? 1.0 : -1.0;
        Vec2 In(Vec2 t) => new Vec2(-t.Y, t.X) * way;
        TracedSide Side(int k) => sides[kept[k]];
        double Margin(int k) => margins[kept[k]];

        // El borde de cada lado metido su margen. Fuera lo que queda más cerca de algún borde que lo que toca: pasada la esquina, o en una
        // curva más cerrada que el margen.
        var (inner, wrong) = (new List<Vec2>[n], new List<int>());
        for (var i = 0; i < n; i++)
        {
            if (Side(i).DrawnPath is { } drawn)
            {
                inner[i] = [.. drawn];
                continue;
            }
            // Con la raya de lápiz a la vista no hay nada que meter: la costura es ella.
            if (Side(i).Seam is { } seam && Margin(i) > 0)
            {
                inner[i] = [.. seam];
                continue;
            }
            var (before, after) = ((i + n - 1) % n, (i + 1) % n);
            var points = PaperEven(Side(i).Points);
            inner[i] = [];
            for (var k = 0; k < points.Count; k++)
            {
                var p = points[k] + (In((points[Math.Min(points.Count - 1, k + 1)] - points[Math.Max(0, k - 1)]).Normalized()) * Margin(i));
                if (Near(Side(i), p) < Margin(i) - 0.05 || Near(Side(before), p) < Margin(before) - 0.05 || Near(Side(after), p) < Margin(after) - 0.05) continue;
                inner[i].Add(p);
            }
            if (inner[i].Count < 2) wrong.Add(i);
        }
        if (wrong.Count > 0) return ([], wrong);

        // La esquina, donde se cruzan las dos costuras seguidas un poco más allá de donde acaban.
        var corners = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var before = (i + n - 1) % n;
            if ((Side(i).Drawn?[0] ?? Side(before).Drawn?[^1]) is { } hand)
            {
                corners[i] = hand;
                continue;
            }
            var ((a, ta), (b, tb)) = (End(inner[before], Side(before), true), End(inner[i], Side(i), false));
            var cross = ta.Cross(tb);
            corners[i] = Math.Abs(cross) < 0.05 ? (inner[before][^1] + inner[i][0]) * 0.5 : a + (ta * ((b - a).Cross(tb) / cross));
        }

        var paths = new IReadOnlyList<Vec2>?[sides.Count];
        for (var i = 0; i < n; i++)
        {
            var (from, to) = (corners[i], corners[(i + 1) % n]);
            var points = Side(i).Points;
            if (Side(i).Drawn is not null) paths[kept[i]] = inner[i];
            else if ((to - from).Dot(points[^1] - points[0]) <= 0) wrong.Add(i);
            else paths[kept[i]] = [from, .. Between(inner[i], from, to), to];
        }
        return (paths, wrong);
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
