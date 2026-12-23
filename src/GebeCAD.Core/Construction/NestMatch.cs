using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Construction;

/// <summary>Contorno cerrado de una pieza en una talla (sin repetir el primer punto) y cuáles de sus puntos son esquinas.</summary>
public sealed record Ring(IReadOnlyList<Vec2> Points, IReadOnlyList<int> Corners);

/// <summary>
/// 0.46: dónde cae cada punto de un contorno en el de la misma pieza en otra talla. Se casan las esquinas en orden (por su sitio
/// en la pieza y su ángulo) y lo que hay entre dos esquinas va en proporción.
/// </summary>
public static class NestMatch
{
    /// <summary>Puntos donde el contorno cambia de dirección más de esos grados.</summary>
    public static int[] CornersOf(IReadOnlyList<Vec2> pts, double degrees, bool closed = true) =>
        [.. Enumerable.Range(0, pts.Count).Where(i => (closed || (i > 0 && i < pts.Count - 1)) && Math.Abs(TurnAt(pts, i)) > degrees)];

    /// <summary>Giro del contorno en ese punto, en grados (positivo, hacia la izquierda).</summary>
    public static double TurnAt(IReadOnlyList<Vec2> pts, int i)
    {
        var n = pts.Count;
        var a = pts[i] - pts[(i - 1 + n) % n];
        var b = pts[(i + 1) % n] - pts[i];
        return Math.Atan2(a.X * b.Y - a.Y * b.X, a.Dot(b)) * 180 / Math.PI;
    }

    /// <summary>
    /// Donde una recta larga sigue en curva sin apenas girar (el costado que entra en la sisa): también hay que partir ahí, porque una curva
    /// que pasara por las dos se saldría de la recta.
    /// </summary>
    public static bool StraightMeetsCurve(IReadOnlyList<Vec2> ring, int i)
    {
        var n = ring.Count;
        var (before, after) = (ring[(i - 1 + n) % n].DistanceTo(ring[i]), ring[i].DistanceTo(ring[(i + 1) % n]));
        var (longest, shortest) = (Math.Max(before, after), Math.Min(before, after));
        // Dos rectas largas que giran un poco: una curva dibujada así se separaría de sus cuerdas demasiado para ser una curva.
        if (shortest * Math.Abs(TurnAt(ring, i)) * Math.PI / 180 / 8 > 0.6) return true;
        if (longest < 15 || longest < 4 * shortest) return false;
        // Un punto de más en medio de una recta no es nada de eso.
        return Math.Abs(TurnAt(ring, i)) > 0.02 || Math.Abs(TurnAt(ring, (after < before ? i + 1 : i - 1 + n) % n)) > 0.02;
    }

    /// <summary>Por dónde se parte un contorno en líneas: sus esquinas y donde una recta entra en una curva. Al menos dos sitios.</summary>
    public static int[] LineEnds(IReadOnlyList<Vec2> ring)
    {
        int[] ends = [.. Enumerable.Range(0, ring.Count).Where(i => Math.Abs(TurnAt(ring, i)) > 15 || StraightMeetsCurve(ring, i))];
        return ends.Length >= 2 ? ends : ends.Length == 1 ? [.. new[] { ends[0], (ends[0] + (ring.Count / 2)) % ring.Count }.Order()] : [0, ring.Count / 2];
    }

    /// <summary>Sitio de cada punto de <paramref name="a"/> en <paramref name="b"/>.</summary>
    public static Vec2[] Closed(Ring a, Ring b)
    {
        // Lo normal en un archivo: los mismos puntos en el mismo orden.
        if (a.Points.Count == b.Points.Count && SameOrder(a, b)) return [.. b.Points];
        if (Polygon.SignedArea(a.Points) * Polygon.SignedArea(b.Points) < 0)
        {
            var n = b.Points.Count;
            b = new Ring([.. b.Points.Reverse()], [.. b.Corners.Select(i => n - 1 - i).Order()]);
        }
        var pairs = Pairs(a, b);
        if (pairs.Count < 2) pairs = ByPlace(a, b);
        var result = new Vec2[a.Points.Count];
        for (var k = 0; k < pairs.Count; k++)
        {
            var (from, to) = (pairs[k], pairs[(k + 1) % pairs.Count]);
            var mine = Between(a.Points, from.A, to.A);
            var theirs = Between(b.Points, from.B, to.B);
            var placed = Spread([.. mine.Select(i => a.Points[i])], [.. theirs.Select(i => b.Points[i])]);
            for (var i = 0; i < mine.Count; i++) result[mine[i]] = placed[i];
        }
        return result;
    }

    /// <summary>Lo mismo con una línea abierta: las puntas con las puntas (en el sentido en que mejor casan).</summary>
    public static Vec2[] Open(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var (da, db) = (a[^1] - a[0], b[^1] - b[0]);
        var straight = a[0].DistanceTo(b[0]) + a[^1].DistanceTo(b[^1]);
        var turned = a[0].DistanceTo(b[^1]) + a[^1].DistanceTo(b[0]);
        // Al revés solo si apuntan en sentidos contrarios: un desplazamiento grande no engaña.
        if (da.Dot(db) < 0 && turned < straight) b = [.. b.Reverse()];
        if (a.Count == b.Count) return [.. b];
        var (ca, cb) = (CornersOf(a, 20, closed: false), CornersOf(b, 20, closed: false));
        if (ca.Length != cb.Length || ca.Length == 0) return Spread(a, b);
        var result = new List<Vec2>();
        int[] ma = [0, .. ca, a.Count - 1], mb = [0, .. cb, b.Count - 1];
        for (var k = 0; k + 1 < ma.Length; k++)
        {
            var part = Spread([.. a.Skip(ma[k]).Take(ma[k + 1] - ma[k] + 1)], [.. b.Skip(mb[k]).Take(mb[k + 1] - mb[k] + 1)]);
            result.AddRange(k == 0 ? part : part.Skip(1));
        }
        return [.. result];
    }

    /// <summary>
    /// Las tallas que no se conocen (null): entre dos que sí, a partes iguales; por los extremos, con el mismo salto que las dos últimas
    /// conocidas. Si solo se conoce una, todas son como ella.
    /// </summary>
    public static Vec2[][] Fill(IReadOnlyList<Vec2[]?> known)
    {
        var have = Enumerable.Range(0, known.Count).Where(k => known[k] is not null).ToArray();
        return [.. Enumerable.Range(0, known.Count).Select(k =>
        {
            if (known[k] is { } own) return own;
            if (have.Length == 1) return known[have[0]]!;
            var after = Array.FindIndex(have, h => h > k);
            var (a, b) = after <= 0 ? after == 0 ? (have[0], have[1]) : (have[^2], have[^1]) : (have[after - 1], have[after]);
            var t = (double)(k - a) / (b - a);
            return [.. known[a]!.Zip(known[b]!, (p, q) => p + (q - p) * t)];
        })];
    }

    /// <summary>Entre dos esquinas casadas: punto a punto si hay los mismos; si no, a la misma parte del camino.</summary>
    private static Vec2[] Spread(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        if (a.Count == b.Count) return [.. b];
        var (la, lb) = (Polyline.Length(a), Polyline.Length(b));
        var result = new Vec2[a.Count];
        var walked = 0.0;
        for (var i = 0; i < a.Count; i++)
        {
            if (i > 0) walked += a[i - 1].DistanceTo(a[i]);
            result[i] = i == 0 ? b[0] : i == a.Count - 1 ? b[^1] : Polyline.AtDistance(b, la < 1e-9 ? 0 : walked / la * lb).Point;
        }
        return result;
    }

    private static List<int> Between(IReadOnlyList<Vec2> pts, int from, int to)
    {
        var list = new List<int> { from };
        for (var i = (from + 1) % pts.Count; i != to; i = (i + 1) % pts.Count) list.Add(i);
        list.Add(to);
        return list;
    }

    /// <summary>¿El punto i de uno es el i del otro? Las esquinas tienen que girar parecido y estar a la misma parte del perímetro.</summary>
    private static bool SameOrder(Ring a, Ring b)
    {
        if (Polygon.SignedArea(a.Points) * Polygon.SignedArea(b.Points) < 0) return false;
        var (pa, pb) = (Parts(a.Points), Parts(b.Points));
        var (na, nb) = (Placed(a.Points), Placed(b.Points));
        IReadOnlyList<int> look = a.Corners.Count >= 2 ? a.Corners : [0, a.Points.Count / 3, a.Points.Count * 2 / 3];
        return look.All(i => Math.Abs(pa[i] - pb[i]) < 0.03 && na[i].DistanceTo(nb[i]) < 0.15
            && Math.Abs(Wrap(TurnAt(a.Points, i) - TurnAt(b.Points, i))) < 20);
    }

    private static double Wrap(double degrees) => degrees > 180 ? degrees - 360 : degrees < -180 ? degrees + 360 : degrees;

    /// <summary>A qué parte del perímetro (0 a 1) está cada punto.</summary>
    private static double[] Parts(IReadOnlyList<Vec2> pts)
    {
        var total = Polygon.Perimeter(pts);
        var result = new double[pts.Count];
        for (var i = 1; i < pts.Count; i++) result[i] = result[i - 1] + pts[i - 1].DistanceTo(pts[i]) / total;
        return result;
    }

    /// <summary>Los puntos con el centro de la pieza en el 0 y como si la pieza midiera 1 × 1 de superficie: se puede comparar entre tallas.</summary>
    private static Vec2[] Placed(IReadOnlyList<Vec2> pts)
    {
        var center = Polygon.Centroid(pts);
        var size = Math.Sqrt(Math.Max(Math.Abs(Polygon.SignedArea(pts)), 1e-9));
        return [.. pts.Select(p => (p - center) * (1 / size))];
    }

    private const double Skip = 0.12;

    /// <summary>
    /// Pareja de cada esquina, en orden alrededor de la pieza y dejando fuera las que solo están en una de las dos. Se prueba a
    /// empezar por cada una de las esquinas más marcadas de la primera con todas las de la segunda.
    /// </summary>
    private static List<(int A, int B)> Pairs(Ring a, Ring b)
    {
        var (ca, cb) = (a.Corners, b.Corners);
        if (ca.Count == 0 || cb.Count == 0) return [];
        var (pa, pb) = (Placed(a.Points), Placed(b.Points));
        var (ta, tb) = (ca.Select(i => TurnAt(a.Points, i)).ToArray(), cb.Select(i => TurnAt(b.Points, i)).ToArray());
        double Cost(int i, int j) => 8 * (pa[ca[i]] - pb[cb[j]]).Dot(pa[ca[i]] - pb[cb[j]]) + 0.3 * Math.Pow(Wrap(ta[i] - tb[j]) / 90, 2);
        static double Lost(double turn) => 0.02 + Skip * Math.Min(1, Math.Abs(turn) / 45);

        var (n, m) = (ca.Count, cb.Count);
        var starts = Enumerable.Range(0, n).OrderByDescending(i => Math.Abs(ta[i])).ThenBy(i => i).Take(3).ToArray();
        var best = double.MaxValue;
        List<(int, int)> found = [];
        foreach (var i0 in starts)
            foreach (var j0 in Enumerable.Range(0, m).OrderBy(j => Cost(i0, j)).Take(6))
            {
                if (Cost(i0, j0) > 2) continue;
                // cost[i, j]: lo mejor casando las i primeras (desde i0) con las j primeras (desde j0); la primera, con la primera.
                var cost = new double[n, m];
                var step = new byte[n, m];
                for (var i = 0; i < n; i++)
                    for (var j = 0; j < m; j++)
                    {
                        if (i == 0 && j == 0)
                        {
                            cost[0, 0] = Cost(i0, j0);
                            continue;
                        }
                        cost[i, j] = double.MaxValue;
                        if (i > 0 && j > 0) (cost[i, j], step[i, j]) = (cost[i - 1, j - 1] + Cost((i0 + i) % n, (j0 + j) % m), 1);
                        if (i > 0 && cost[i - 1, j] + Lost(ta[(i0 + i) % n]) is var skipA && skipA < cost[i, j]) (cost[i, j], step[i, j]) = (skipA, 2);
                        if (j > 0 && cost[i, j - 1] + Lost(tb[(j0 + j) % m]) is var skipB && skipB < cost[i, j]) (cost[i, j], step[i, j]) = (skipB, 3);
                    }
                if (cost[n - 1, m - 1] >= best) continue;
                best = cost[n - 1, m - 1];
                found = [];
                for (var (i, j) = (n - 1, m - 1); ;)
                {
                    if (i == 0 && j == 0)
                    {
                        found.Add((ca[i0], cb[j0]));
                        break;
                    }
                    switch (step[i, j])
                    {
                        case 1:
                            found.Add((ca[(i0 + i--) % n], cb[(j0 + j--) % m]));
                            break;
                        case 2:
                            i--;
                            break;
                        default:
                            j--;
                            break;
                    }
                }
                found.Reverse();
            }
        return found;
    }

    /// <summary>Sin esquinas (un círculo): cuatro puntos repartidos se casan con los que están en el mismo sitio de la otra.</summary>
    private static List<(int A, int B)> ByPlace(Ring a, Ring b)
    {
        var (pa, pb) = (Placed(a.Points), Placed(b.Points));
        var n = a.Points.Count;
        var list = new List<(int A, int B)>();
        foreach (var i in Enumerable.Range(0, 4).Select(q => q * n / 4).Distinct())
        {
            var j = Enumerable.Range(0, pb.Length).MinBy(x => pb[x].DistanceTo(pa[i]));
            if (list.All(p => p.B != j)) list.Add((i, j));
        }
        // Tienen que ir en el mismo orden en las dos; si no, basta con dos puntos enfrentados.
        var turn = list.FindIndex(p => p.B == list.Min(x => x.B));
        var ordered = Enumerable.Range(0, list.Count).Select(k => list[(turn + k) % list.Count].B).ToArray();
        if (ordered.Zip(ordered.Skip(1)).All(p => p.First < p.Second) && list.Count >= 2) return list;
        var start = Enumerable.Range(0, pb.Length).MinBy(x => pb[x].DistanceTo(pa[0]));
        return [(0, start), (n / 2, (start + (pb.Length / 2)) % pb.Length)];
    }
}

/// <summary>0.46: con qué puntos de una línea de muchos puntos basta para que la curva sea la misma en todas las tallas.</summary>
public static class CurveFit
{
    /// <summary>
    /// Índices de los puntos que se quedan (los de <paramref name="keep"/>, siempre), hasta que la curva por ellos no se separe de la
    /// original más de la tolerancia en ninguna talla. Las listas llevan los mismos puntos en el mismo orden.
    /// </summary>
    public static IReadOnlyList<int> Vertices(IReadOnlyList<IReadOnlyList<Vec2>> sizes, IReadOnlyList<int> keep, double toleranceMm)
    {
        var n = sizes[0].Count;
        // Con unos 80 puntos repartidos sobra para comprobar la forma.
        var every = Math.Max(1, n / 80);
        (int Index, double Distance) Worst(IReadOnlyCollection<int> chosen)
        {
            var (worst, distance) = (-1, toleranceMm);
            foreach (var size in sizes)
            {
                var vertices = chosen.Select(i => size[i]).ToArray();
                var curve = vertices.Length == 2 ? vertices : CatmullRom.Sample(vertices, 24);
                for (var i = every; i < n - 1; i += every)
                {
                    if (chosen.Contains(i)) continue;
                    var d = Polyline.Closest(curve, size[i]).Distance;
                    if (d > distance) (worst, distance) = (i, d);
                }
            }
            return (worst, distance);
        }

        // Primero, puntos bien repartidos: por igual a lo largo de la línea o más juntos donde más gira (una sisa). Con los menos posibles.
        var (length, turning) = (new double[n], new double[n]);
        for (var i = 1; i < n; i++)
        {
            length[i] = length[i - 1] + sizes[0][i - 1].DistanceTo(sizes[0][i]);
            turning[i] = turning[i - 1] + (i < n - 1 ? Math.Abs(NestMatch.TurnAt(sizes[0], i)) : 0);
        }
        for (var spans = 1; spans <= 10; spans++)
            foreach (var bend in spans == 1 || turning[^1] < 5 ? [0.0] : new[] { 0, 0.35, 0.6, 0.8 })
            {
                double Place(int i) => (1 - bend) * length[i] / Math.Max(length[^1], 1e-9) + bend * turning[i] / Math.Max(turning[^1], 1e-9);
                var even = new SortedSet<int>(keep);
                for (var k = 1; k < spans; k++)
                {
                    // Donde ya hay uno de los que se quedan, no se pone otro al lado.
                    var at = (double)k / spans;
                    if (keep.All(i => Math.Abs(Place(i) - at) > 0.5 / spans)) even.Add(Enumerable.Range(0, n).MinBy(i => Math.Abs(Place(i) - at)));
                }
                if (Worst(even).Index < 0) return [.. even];
            }

        // Si la curva cambia mucho en un sitio: un punto donde más se separa, hasta que no se separe; y luego fuera los que sobren.
        var chosen = new SortedSet<int>(keep);
        while (chosen.Count < Math.Min(n, 60) && Worst(chosen) is { Index: >= 0 } w) chosen.Add(w.Index);
        foreach (var i in chosen.Except(keep).ToArray())
        {
            chosen.Remove(i);
            if (Worst(chosen).Index >= 0) chosen.Add(i);
        }
        return [.. chosen];
    }
}
