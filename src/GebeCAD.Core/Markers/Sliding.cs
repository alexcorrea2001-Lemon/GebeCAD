using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Markers;

/// <summary>
/// Hasta dónde se puede deslizar una pieza en línea recta sin montarse en otra (0.42). Es exacto: dos contornos solo pueden empezar o dejar de
/// tocarse cuando una esquina de uno llega a un lado del otro (o, con separación, a esa distancia del lado), así que basta con mirar qué pasa entre
/// uno y otro de esos momentos.
/// </summary>
internal static class Sliding
{
    internal static long TTouch, THits, NHits, NPairs, NReach, NTimes, TReach, TStart;
    private const double Tiny = 1e-6;

    /// <summary>Trozo mínimo que se mira (mm). Un roce más corto que esto no se tiene en cuenta por el camino, pero donde se acaba nunca se monta.</summary>
    private const double Chunk = 0.2;

    /// <summary>
    /// Lo que se puede avanzar en esa dirección hasta tocar algo, o null si en <paramref name="max"/> no hay nada en el camino. Se supone que al
    /// empezar no se monta en nada.
    /// </summary>
    public static double? Reach(IReadOnlyList<IReadOnlyList<Vec2>> moving, IReadOnlyList<(IReadOnlyList<Vec2> Shape, double Gap)> others, Vec2 direction, double max)
    {
        NReach++;
        double? best = null;
        foreach (var a in moving)
            // Primero lo más cercano: lo que quede detrás ya no hay que mirarlo.
            foreach (var (b, gap) in others.OrderBy(o => Range(o.Shape, direction).Low))
                if (Blocked(a, b, gap, direction, best ?? max, firstOnly: true) is [var first, ..]) best = first.From;
        return best;
    }

    /// <summary>Lo mínimo que hay que avanzar en esa dirección para no montarse en nada, o null si en <paramref name="max"/> no se consigue.</summary>
    public static double? Escape(IReadOnlyList<IReadOnlyList<Vec2>> moving, IReadOnlyList<(IReadOnlyList<Vec2> Shape, double Gap)> others, Vec2 direction, double max)
    {
        var walls = new List<(double From, double To)>();
        foreach (var a in moving)
            foreach (var (b, gap) in others)
                walls.AddRange(Blocked(a, b, gap, direction, max, firstOnly: false));
        walls.Sort();
        var at = 0.0;
        foreach (var (from, to) in walls)
        {
            if (from > at + Tiny) break;
            at = Math.Max(at, to);
        }
        return at < max - Tiny ? at : null;
    }

    /// <summary>¿Se montan, o están más cerca que la separación?</summary>
    public static bool Clash(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, double gap) => MarkerGeometry.Overlaps(a, b) || (gap > 0 && MarkerGeometry.TooClose(a, b, gap));

    /// <summary>Tramos del recorrido de <paramref name="a"/> en los que se monta en <paramref name="b"/> (todos, o el primero).</summary>
    private static List<(double From, double To)> Blocked(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, double gap, Vec2 d, double max, bool firstOnly)
    {
        var found = new List<(double From, double To)>();
        // A los lados del camino o detrás: no estorba.
        var side = new Vec2(-d.Y, d.X);
        var ((aLow, aHigh), (bLow, bHigh)) = (Range(a, side), Range(b, side));
        if (aHigh + gap <= bLow || bHigh + gap <= aLow) return found;
        var ((aBack, aFront), (bBack, bFront)) = (Range(a, d), Range(b, d));
        if (bFront + gap <= aBack || bBack - gap >= aFront + max) return found;

        var last = Math.Min(max, bFront + gap - aBack + 1);
        NPairs++;
        var c0 = System.Diagnostics.Stopwatch.GetTimestamp();
        var touches = new List<double> { last };
        Touches(a, b, gap, d, side, last, touches);
        Touches(b, a, gap, d * -1, side, last, touches);
        touches.Sort();
        // Sin repetidos: entre dos seguidos siempre hay un hueco que mirar.
        var times = new List<double> { 0 };
        foreach (var t in touches)
            if (t - times[^1] > Tiny) times.Add(t);
        TTouch += System.Diagnostics.Stopwatch.GetTimestamp() - c0;
        NTimes += times.Count;

        bool Hits(double t)
        {
            var by = d * t;
            var moved = new Vec2[a.Count];
            for (var i = 0; i < moved.Length; i++) moved[i] = a[i] + by;
            var c1 = System.Diagnostics.Stopwatch.GetTimestamp();
            var r = Clash(moved, b, gap);
            THits += System.Diagnostics.Stopwatch.GetTimestamp() - c1;
            NHits++;
            return r;
        }
        // Entre dos toques seguidos no cambia nada: basta con mirar en medio. Con curvas los toques van muy juntos, así que se miran por trozos y, donde
        // cambia, se busca entre qué dos toques. Al buscar solo el primero se empieza sin montarse en nada.
        var (before, was) = (0, !firstOnly && Hits(0));
        if (was) found.Add((0, last));
        var from = 0;
        for (var i = 1; i < times.Count; i++)
        {
            if (times[i] - times[from] < Chunk && i < times.Count - 1) continue;
            // El último hueco del trozo es el que se mira: el que acaba en este toque.
            var now = Hits((times[i - 1] + times[i]) / 2);
            if (now != was)
            {
                var at = times[Change(before, i - 1, now)];
                if (now) found.Add((at, last));
                else found[^1] = (found[^1].From, at);
                if (firstOnly) return found;
            }
            (before, was, from) = (i - 1, now, i);
        }
        return found;

        // El toque a partir del cual está como dice «now», sabiendo que en el hueco que sigue a «low» aún no lo estaba y en el de «high», sí.
        int Change(int low, int high, bool now)
        {
            while (low < high)
            {
                var half = (low + high) / 2;
                if (Hits((times[half] + times[half + 1]) / 2) == now) high = half;
                else low = half + 1;
            }
            return low;
        }
    }

    private static (double Low, double High) Range(IReadOnlyList<Vec2> shape, Vec2 axis)
    {
        var (low, high) = (double.MaxValue, double.MinValue);
        for (var i = 0; i < shape.Count; i++)
        {
            var t = shape[i].Dot(axis);
            low = Math.Min(low, t);
            high = Math.Max(high, t);
        }
        return (low, high);
    }

    /// <summary>Cuándo llega cada esquina de <paramref name="corners"/>, moviéndose según <paramref name="d"/>, a los lados de <paramref name="sides"/> (o a esa distancia).</summary>
    private static void Touches(IReadOnlyList<Vec2> corners, IReadOnlyList<Vec2> sides, double gap, Vec2 d, Vec2 side, double max, List<double> times)
    {
        void Add(double t)
        {
            if (t > Tiny && t < max) times.Add(t);
        }
        // A un lado solo pueden llegar las esquinas que pasan a su altura: con las esquinas ordenadas se va derecho a ellas.
        var sorted = corners.ToArray();
        var keys = new double[sorted.Length];
        for (var i = 0; i < keys.Length; i++) keys[i] = sorted[i].Dot(side);
        Array.Sort(keys, sorted);
        for (var j = 0; j < sides.Count; j++)
        {
            var (q1, q2) = (sides[j], sides[(j + 1) % sides.Count]);
            var s = q2 - q1;
            var length = s.Length;
            if (length < 1e-9) continue;
            var den = d.Cross(s);
            var parallel = Math.Abs(den) < 1e-12 * length;
            var off = new Vec2(-s.Y, s.X) * (gap / length);
            var (h1, h2) = (q1.Dot(side), q2.Dot(side));
            var (low, high) = (Math.Min(h1, h2) - gap - 0.02, Math.Max(h1, h2) + gap + 0.02);
            var start = Array.BinarySearch(keys, low);
            if (start < 0) start = ~start;
            while (start > 0 && keys[start - 1] >= low) start--;
            for (var i = start; i < sorted.Length && keys[i] <= high; i++)
            {
                var p = sorted[i];
                if (gap > 0)
                {
                    if (!parallel)
                    {
                        Side(q1 + off);
                        Side(q1 - off);
                    }
                    // Las puntas: a esa distancia, un círculo.
                    var to = q1 - p;
                    var along = to.Dot(d);
                    var rest = gap * gap - (to.Dot(to) - along * along);
                    if (rest < 0) continue;
                    var half = Math.Sqrt(rest);
                    Add(along - half);
                    Add(along + half);
                }
                else if (!parallel) Side(q1);
                else if (Math.Abs((q1 - p).Cross(d)) < 0.02)
                {
                    Add((q1 - p).Dot(d));
                    Add((q2 - p).Dot(d));
                }

                void Side(Vec2 from)
                {
                    var u = (from - p).Cross(d) / den;
                    if (u is >= -1e-9 and <= 1 + 1e-9) Add((from - p).Cross(s) / den);
                }
            }
        }
    }
}
