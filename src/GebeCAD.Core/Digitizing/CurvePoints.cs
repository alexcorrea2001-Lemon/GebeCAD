using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Con qué puntos se dibuja una línea seguida sobre el papel (0.50): los menos posibles, y cada uno en el sitio de la línea donde mejor deja la
/// curva. Una recta son dos.
/// </summary>
public static class CurvePoints
{
    private const int Most = 10;

    /// <summary>Lo que cuenta cada radián que gira la curva, frente a separarse 1 mm: para que no serpentee entre dos puntos.</summary>
    private static readonly double[] WaveMmPerRadian = [0.8, 0.25];

    /// <summary>Lo que se puede separar la curva de la línea del papel (mm): menos que el grueso de un corte de tijera.</summary>
    public static double Tolerance(double lengthMm) => Math.Clamp(lengthMm * 0.0025, 0.6, 1);

    /// <summary>Los puntos, con las dos puntas de <paramref name="path"/>. <paramref name="curve"/>: se sabe que no es una recta.
    /// <paramref name="edge"/>: lo que de verdad se ha medido, si es otra línea paralela a esta (el borde del papel, a <paramref name="outMm"/>; más de cero, a la izquierda).</summary>
    public static IReadOnlyList<Vec2> Fit(IReadOnlyList<Vec2> path, double loose = 1, bool curve = false, IReadOnlyList<Vec2>? edge = null, double outMm = 0)
    {
        // Al retocar un lado, los demás siguen igual y buscar sus puntos cuesta: se recuerdan los últimos (1.1.0).
        var hash = new HashCode();
        foreach (var p in path) hash.Add(p);
        foreach (var p in edge ?? []) hash.Add(p);
        hash.Add((loose, curve, outMm));
        var key = hash.ToHashCode();
        lock (Remembered)
            foreach (var r in Remembered)
                if (r.Key == key && r.Loose == loose && r.Curve == curve && r.OutMm == outMm && r.Path.SequenceEqual(path) && (r.Edge ?? []).SequenceEqual(edge ?? [])) return r.Points;
        var points = Search(path, loose, curve, edge, outMm);
        lock (Remembered)
        {
            Remembered.Enqueue(new Fitted(key, [.. path], loose, curve, edge is null ? null : [.. edge], outMm, points));
            if (Remembered.Count > 120) Remembered.Dequeue();
        }
        return points;
    }

    private sealed record Fitted(int Key, Vec2[] Path, double Loose, bool Curve, Vec2[]? Edge, double OutMm, IReadOnlyList<Vec2> Points);

    private static readonly Queue<Fitted> Remembered = new();

    private static IReadOnlyList<Vec2> Search(IReadOnlyList<Vec2> path, double loose, bool curve, IReadOnlyList<Vec2>? edge, double outMm)
    {
        var length = Polyline.Length(path);
        if (length < 1e-6 || path.Count <= 2) return [path[0], path[^1]];
        var count = Math.Clamp((int)(length / 2), 24, 160);
        Vec2[] even = [.. Enumerable.Range(0, count + 1).Select(i => Polyline.AtDistance(path, length * i / count).Point)];
        if (!curve && IsStraight(path)) return [path[0], path[^1]];
        var allowed = Tolerance(length) * loose;
        var normal = Enumerable.Range(0, count + 1).Select(i => (even[Math.Min(count, i + 1)] - even[Math.Max(0, i - 1)]).Normalized()).Select(t => new Vec2(-t.Y, t.X)).ToArray();
        Vec2[] Place(IReadOnlyList<Spot> chosen) => [.. chosen.Select(c => even[c.At] + (normal[c.At] * c.Aside))];
        // Lo que se separa la curva y lo que gira: una curva que serpentea entre dos puntos no es la del patrón.
        (double Gap, double Wave) Gap(IReadOnlyList<Spot> chosen)
        {
            var vertices = Place(chosen);
            var line = vertices.Length == 2 ? vertices : CatmullRom.Sample(vertices, 16);
            var worst = 0.0;
            foreach (var p in even) worst = Math.Max(worst, Polyline.Closest(line, p).Distance);
            if (edge is not null)
            {
                var beside = Beside(line, outMm);
                foreach (var p in edge) worst = Math.Max(worst, 0.8 * Polyline.Closest(beside, p).Distance);
            }
            return (worst, Turned(line));
        }

        IReadOnlyList<Spot> best = [new(0, 0), new(count, 0)];
        var gap = Gap(best).Gap;
        var turning = Turning(even);
        for (var middle = 1; middle <= Most && gap > allowed; middle++)
            // Primero la curva más tranquila; solo si así no llega, se le deja girar un poco más antes de gastar otro punto.
            foreach (var wave in WaveMmPerRadian)
            {
                double Cost(IReadOnlyList<Spot> chosen) => Gap(chosen) is var (g, w) ? g + (wave * w) : 0;
                // Se empieza con los puntos repartidos de varias maneras (por igual, o más juntos donde más gira) y se mueven hasta que no mejora.
                best = new[] { 0, 0.4, 0.75 }.Select(bend => Settle(Spread(turning, middle, bend, count), Cost, count)).MinBy(t => t.Cost).Chosen;
                gap = Gap(best).Gap;
                if (gap > 2 * allowed) continue;
                // Con el punto un pelo a un lado de la raya, la curva entera va más cerca de ella.
                best = Aside(best, Cost);
                gap = Gap(best).Gap;
                if (gap <= allowed) break;
            }
        return [path[0], .. Place(best).Skip(1).SkipLast(1), path[^1]];
    }

    /// <summary>La paralela a esa distancia, hacia la izquierda, alargada recta por cada punta: en la esquina, el corte llega más allá que la costura.</summary>
    private static Vec2[] Beside(IReadOnlyList<Vec2> line, double mm)
    {
        Vec2 Way(int i) => (line[Math.Min(line.Count - 1, i + 1)] - line[Math.Max(0, i - 1)]).Normalized();
        Vec2 Out(int i) => Way(i) is var t ? line[i] + (new Vec2(-t.Y, t.X) * mm) : line[i];
        var (reach, last) = (2.5 * Math.Abs(mm), line.Count - 1);
        return [Out(0) - (Way(0) * reach), .. Enumerable.Range(0, line.Count).Select(Out), Out(last) + (Way(last) * reach)];
    }

    /// <summary>Un punto de la curva: en qué sitio de la línea va, y cuánto a un lado de ella (mm).</summary>
    private readonly record struct Spot(int At, double Aside);

    /// <summary>Todo lo que gira una línea, a un lado y a otro, en radianes.</summary>
    private static double Turned(IReadOnlyList<Vec2> line)
    {
        var sum = 0.0;
        for (var i = 1; i < line.Count - 1; i++)
        {
            var (u, v) = (line[i] - line[i - 1], line[i + 1] - line[i]);
            sum += Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v)));
        }
        return sum;
    }

    /// <summary>Lo que ha girado la línea hasta cada punto, en radianes.</summary>
    private static double[] Turning(Vec2[] points)
    {
        const int arm = 3;
        var sum = new double[points.Length];
        for (var i = 1; i < points.Length; i++)
        {
            var (a, b) = (Math.Max(0, i - arm), Math.Min(points.Length - 1, i + arm));
            var (u, v) = (points[i] - points[a], points[b] - points[i]);
            sum[i] = sum[i - 1] + (u.Length < 1e-9 || v.Length < 1e-9 ? 0 : Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v))) / arm);
        }
        return sum;
    }

    private static Spot[] Spread(double[] turning, int middle, double bend, int count)
    {
        var total = Math.Max(turning[^1], 1e-9);
        double Place(int i) => ((1 - bend) * i / count) + (bend * turning[i] / total);
        var result = new int[middle + 2];
        (result[0], result[^1]) = (0, count);
        for (var k = 1; k <= middle; k++)
        {
            var at = (double)k / (middle + 1);
            result[k] = Math.Clamp(Enumerable.Range(1, count - 1).MinBy(i => Math.Abs(Place(i) - at)), result[k - 1] + 1, count - middle + k - 1);
        }
        return [.. result.Select(i => new Spot(i, 0))];
    }

    /// <summary>Mueve cada punto por la línea, cada vez menos, mientras la curva se acerque.</summary>
    private static (IReadOnlyList<Spot> Chosen, double Cost) Settle(Spot[] chosen, Func<IReadOnlyList<Spot>, double> costOf, int count)
    {
        var cost = costOf(chosen);
        for (var step = Math.Max(1, count / 10); step >= 1; step /= 2)
            for (var round = 0; round < 6; round++)
            {
                var better = false;
                for (var k = 1; k < chosen.Length - 1; k++)
                    foreach (var move in new[] { -step, step })
                    {
                        if (Moved(chosen, k, new Spot(chosen[k].At + move, chosen[k].Aside)) is not { } trial) continue;
                        if (costOf(trial) is var next && next < cost - 1e-6) (chosen, cost, better) = (trial, next, true);
                    }
                if (!better) break;
            }
        return (chosen, cost);
    }

    /// <summary>Los puntos con ese movido; null si queda pegado a otro: dos puntos juntos tuercen la curva.</summary>
    private static Spot[]? Moved(IReadOnlyList<Spot> chosen, int k, Spot to)
    {
        if (to.At - chosen[k - 1].At < 3 || chosen[k + 1].At - to.At < 3) return null;
        Spot[] trial = [.. chosen];
        trial[k] = to;
        return trial;
    }

    /// <summary>Aparta cada punto de la raya lo que haga falta, como mucho medio milímetro, para que la curva entera se le acerque más.</summary>
    private static IReadOnlyList<Spot> Aside(IReadOnlyList<Spot> chosen, Func<IReadOnlyList<Spot>, double> costOf)
    {
        const double most = 0.5;
        var cost = costOf(chosen);
        foreach (var step in new[] { 0.3, 0.15, 0.07 })
            for (var round = 0; round < 8; round++)
            {
                var better = false;
                for (var k = 1; k < chosen.Count - 1; k++)
                    foreach (var (along, aside) in new[] { (0, step), (0, -step), (1, 0), (-1, 0), (1, step), (1, -step), (-1, step), (-1, -step) })
                    {
                        var to = new Spot(chosen[k].At + along, chosen[k].Aside + aside);
                        if (Math.Abs(to.Aside) > most || Moved(chosen, k, to) is not { } trial) continue;
                        if (costOf(trial) is var next && next < cost - 1e-6) (chosen, cost, better) = (trial, next, true);
                    }
                if (!better) break;
            }
        return chosen;
    }

    /// <summary>
    /// ¿Es una recta? Un doblez levanta el papel y tuerce un trozo de las rectas largas, pero lo demás sigue en su sitio; una curva de verdad, aunque
    /// sea muy suave, se separa casi entera. Por eso cuenta más lo que se separa casi todo el lado que el peor sitio.
    /// </summary>
    public static bool IsStraight(IReadOnlyList<Vec2> path)
    {
        var length = path[0].DistanceTo(path[^1]);
        if (length < 1e-6) return false;
        // Contra la recta que mejor va por todos, no contra la de punta a punta: una punta torcida no engaña al lado entero.
        var (at, d) = path.Count < 6 ? (path[0], (path[^1] - path[0]) * (1 / length)) : SheetView.FitLine(path);
        var off = path.Select(p => Math.Abs(d.Cross(p - at))).ToArray();
        var worst = off.Max();
        if (worst <= Math.Clamp(length * 0.002, 0.65, 0.9)) return true;
        if (worst > Math.Clamp(length * 0.008, 0.7, 2.8)) return false;
        // Junto a las puntas no se perdona: ahí un quiebro es otro lado.
        var tip = Math.Max(1, off.Length / 10);
        if (off.Take(tip).Concat(off.TakeLast(tip)).Max() > Math.Clamp(length * 0.003, 0.9, 1.3)) return false;
        return off.Order().ElementAt((int)(off.Length * 0.8)) <= Math.Clamp(length * 0.0019, 0.35, 0.75);
    }

    /// <summary>
    /// Si la línea son dos rectas con un quiebro (el centro de un delantero en la cintura), a qué distancia de su principio está; null si es una
    /// recta o si con un punto de curva queda mejor.
    /// </summary>
    public static double? Bend(IReadOnlyList<Vec2> path)
    {
        const double shortest = 15;
        var length = Polyline.Length(path);
        if (length < 2 * shortest) return null;
        var count = Math.Clamp((int)(length / 2), 24, 240);
        Vec2[] even = [.. Enumerable.Range(0, count + 1).Select(i => Polyline.AtDistance(path, length * i / count).Point)];
        // Lo que se separa de su recta cada trozo: el peor sitio, y todo junto.
        (double Worst, double All) Off(int a, int b)
        {
            var part = even[a..(b + 1)];
            var (p, d) = SheetView.FitLine(part);
            var gaps = part.Select(q => Math.Abs(d.Cross(q - p))).ToArray();
            return (gaps.Max(), gaps.Sum(g => g * g));
        }
        if (IsStraight(even)) return null;
        var least = (int)Math.Ceiling(shortest / length * count);
        // El quiebro va donde las dos rectas dejan menos en total: con el peor sitio, un doblez lejos de aquí lo movería.
        var at = Enumerable.Range(least, Math.Max(1, count - (2 * least) + 1)).MinBy(i => Off(0, i).All + Off(i, count).All);
        var gap = Math.Max(Off(0, at).Worst, Off(at, count).Worst);
        if (!IsStraight(even[..(at + 1)]) || !IsStraight(even[at..])) return null;
        var curve = CatmullRom.Sample([even[0], even[at], even[count]], 24);
        return even.Max(p => Polyline.Closest(curve, p).Distance) < gap ? null : length * at / count;
    }
}
