namespace GebeCAD.Core.Geometry;

/// <summary>Agrandar un contorno por sus cuatro lados (0.51).</summary>
public static partial class Polygon
{
    /// <summary>
    /// El contorno agrandado lo que se diga hacia cada lado: por donde quiera que se corra la pieza dentro de ese margen, no se sale de él. Vale con entrantes;
    /// los que se cierran del todo quedan rellenos. En sentido antihorario.
    /// </summary>
    public static IReadOnlyList<Vec2> Expanded(IReadOnlyList<Vec2> outline, double left, double right, double bottom, double top,
        IReadOnlyList<(Vec2 From, Vec2 To)>? only = null)
    {
        if (left == 0 && right == 0 && bottom == 0 && top == 0) return outline;
        Vec2[] shape = [.. outline.Where((v, i) => v.DistanceTo(outline[(i + 1) % outline.Count]) > 1e-9)];
        if (shape.Length < 3) return outline;
        if (SignedArea(shape) < 0) Array.Reverse(shape);
        if (only is { Count: > 0 })
        {
            // Solo en esos tramos (0.54), que van en el sentido del reloj: aquí se recorre al revés, de su fin a su principio.
            var ring = shape.ToList();
            foreach (var p in only.SelectMany(s => new[] { s.From, s.To })) Insert(ring, p);
            var active = new bool[ring.Count];
            foreach (var (from, to) in only)
            {
                var (i, end) = (Nearest(ring, to), Nearest(ring, from));
                for (; i != end; i = (i + 1) % ring.Count) active[i] = true;
            }
            var part = Swept([.. ring], left, right, bottom, top, active);
            return Outside(part) ?? [.. Swept(shape, left, right, bottom, top)];
        }
        var swept = Swept(shape, left, right, bottom, top);
        // Si algo no cuadra (contornos que se tocan a sí mismos), el de fuera de todos: ocupa de más, nunca de menos.
        return Outside(swept) ?? [.. Swept(Hull(shape), left, right, bottom, top)];
    }

    private static int Nearest(List<Vec2> ring, Vec2 p) => Enumerable.Range(0, ring.Count).MinBy(i => ring[i].DistanceTo(p));

    /// <summary>Mete en el contorno el sitio de él más cercano a ese punto.</summary>
    private static void Insert(List<Vec2> ring, Vec2 p)
    {
        var best = Enumerable.Range(0, ring.Count).Select(i => (I: i, Hit: Polyline.Closest([ring[i], ring[(i + 1) % ring.Count]], p))).MinBy(x => x.Hit.Distance);
        if (ring[best.I].DistanceTo(best.Hit.Point) > 1e-6 && ring[(best.I + 1) % ring.Count].DistanceTo(best.Hit.Point) > 1e-6) ring.Insert(best.I + 1, best.Hit.Point);
    }

    /// <summary>
    /// Cada lado, corrido hasta la esquina del margen que mira hacia su lado de fuera, y en cada esquina de la pieza, el trozo de margen que va de una a otra.
    /// En los entrantes la línea se cruza consigo misma: lo de dentro sobra.
    /// </summary>
    private static List<Vec2> Swept(Vec2[] shape, double left, double right, double bottom, double top, bool[]? active = null)
    {
        // Las esquinas del margen, en sentido antihorario desde abajo a la derecha.
        Vec2[] corners = [new(right, -bottom), new(right, top), new(-left, top), new(-left, -bottom)];
        // Hacia qué esquina va un lado: según a qué cuarto mire su normal. Un lado recto va de una esquina a la siguiente: se queda en la primera.
        static int Corner(Vec2 d) => d.X > 0 ? d.Y >= 0 ? 0 : 3 : d.X < 0 ? d.Y <= 0 ? 2 : 1 : d.Y > 0 ? 1 : 3;
        var n = shape.Length;
        var path = new List<Vec2>();
        void Add(Vec2 v)
        {
            if (path.Count == 0 || path[^1].DistanceTo(v) > 1e-9) path.Add(v);
        }
        for (var i = 0; i < n; i++)
        {
            var (before, at, after) = (shape[(i + n - 1) % n], shape[i], shape[(i + 1) % n]);
            var (from, to) = (Corner(at - before), Corner(after - at));
            if (active is not null && !(active[(i + n - 1) % n] && active[i]))
            {
                // Punta de un tramo con hueco, o un sitio sin él: ahí el hueco acaba a escuadra con el borde, sin pasar de él.
                Vec2 Square(Vec2 d, int corner) => new Vec2(d.Y, -d.X).Normalized() is var normal ? at + normal * corners[corner].Dot(normal) : at;
                if (active[(i + n - 1) % n]) Add(Square(at - before, from));
                Add(at);
                if (active[i]) Add(Square(after - at, to));
                continue;
            }
            var turn = (at - before).Cross(after - at);
            var steps = (to - from + 4) % 4;
            // En un entrante se vuelve por donde se vino.
            if (turn < 0 && steps > 0) steps -= 4;
            Add(at + corners[from]);
            for (var k = Math.Sign(steps); k != 0 && Math.Abs(k) <= Math.Abs(steps); k += Math.Sign(steps)) Add(at + corners[(from + k + 8) % 4]);
        }
        while (path.Count > 1 && path[^1].DistanceTo(path[0]) <= 1e-9) path.RemoveAt(path.Count - 1);
        return path;
    }

    /// <summary>El borde de fuera de una línea cerrada que se cruza consigo misma, en sentido antihorario; null si no se consigue seguir.</summary>
    private static Vec2[]? Outside(List<Vec2> path)
    {
        var n = path.Count;
        var cuts = new List<double>[n];
        for (var i = 0; i < n; i++) cuts[i] = [0, 1];
        for (var i = 0; i < n; i++)
        {
            var (p, d) = (path[i], path[(i + 1) % n] - path[i]);
            for (var j = i + 1; j < n; j++)
            {
                var (q, e) = (path[j], path[(j + 1) % n] - path[j]);
                if (Math.Max(p.X, p.X + d.X) < Math.Min(q.X, q.X + e.X) - 1e-6 || Math.Max(q.X, q.X + e.X) < Math.Min(p.X, p.X + d.X) - 1e-6
                    || Math.Max(p.Y, p.Y + d.Y) < Math.Min(q.Y, q.Y + e.Y) - 1e-6 || Math.Max(q.Y, q.Y + e.Y) < Math.Min(p.Y, p.Y + d.Y) - 1e-6) continue;
                var den = d.Cross(e);
                if (Math.Abs(den) > 1e-12 * d.Length * e.Length)
                {
                    var (t, u) = ((q - p).Cross(e) / den, (q - p).Cross(d) / den);
                    if (t < -1e-9 || t > 1 + 1e-9 || u < -1e-9 || u > 1 + 1e-9) continue;
                    cuts[i].Add(Math.Clamp(t, 0, 1));
                    cuts[j].Add(Math.Clamp(u, 0, 1));
                }
                else if (Math.Abs((q - p).Cross(d)) <= 1e-7 * d.Length)
                {
                    // Uno encima del otro: se parten donde empieza y acaba cada uno.
                    foreach (var v in new[] { q, q + e }) if ((v - p).Dot(d) / d.Dot(d) is > 0 and < 1 and var t) cuts[i].Add(t);
                    foreach (var v in new[] { p, p + d }) if ((v - q).Dot(e) / e.Dot(e) is > 0 and < 1 and var t) cuts[j].Add(t);
                }
            }
        }

        // Los cruces, sin repetir: los que caen en el mismo sitio son el mismo.
        const double near = 1e-5;
        var nodes = new List<Vec2>();
        var grid = new Dictionary<(long, long), List<int>>();
        int Node(Vec2 v)
        {
            var (x, y) = ((long)Math.Floor(v.X / near), (long)Math.Floor(v.Y / near));
            for (var a = x - 1; a <= x + 1; a++)
                for (var b = y - 1; b <= y + 1; b++)
                    if (grid.TryGetValue((a, b), out var there))
                        foreach (var k in there)
                            if (nodes[k].DistanceTo(v) < near) return k;
            nodes.Add(v);
            if (!grid.TryGetValue((x, y), out var cell)) grid[(x, y)] = cell = [];
            cell.Add(nodes.Count - 1);
            return nodes.Count - 1;
        }
        var ways = new List<HashSet<int>>();
        for (var i = 0; i < n; i++)
        {
            var (p, d) = (path[i], path[(i + 1) % n] - path[i]);
            cuts[i].Sort();
            var last = -1;
            foreach (var t in cuts[i])
            {
                var now = Node(p + d * t);
                while (ways.Count < nodes.Count) ways.Add([]);
                if (last >= 0 && now != last)
                {
                    ways[last].Add(now);
                    ways[now].Add(last);
                }
                last = now;
            }
        }

        // Desde el punto más bajo, siempre por la derecha.
        var start = Enumerable.Range(0, nodes.Count).MinBy(k => (nodes[k].Y, nodes[k].X));
        var (from, came) = (start, new Vec2(1, 0));
        var around = new List<Vec2>();
        for (var guard = 0; guard <= 4 * nodes.Count; guard++)
        {
            if (around.Count > 0 && from == start) break;
            around.Add(nodes[from]);
            var back = came * -1;
            var (best, sharpest) = (-1, double.MaxValue);
            foreach (var k in ways[from])
            {
                var way = nodes[k] - nodes[from];
                var angle = Math.Atan2(back.Cross(way), back.Dot(way));
                if (angle <= 1e-9) angle += Math.Tau; // volver por donde se vino, lo último
                if (angle < sharpest) (best, sharpest) = (k, angle);
            }
            if (best < 0) return null;
            (came, from) = (nodes[best] - nodes[from], best);
        }
        if (from != start) return null;
        // Los puntos que caen en medio de un lado recto sobran.
        Vec2[] clean = [.. around.Where((v, i) =>
        {
            var (a, b) = (v - around[(i + around.Count - 1) % around.Count], around[(i + 1) % around.Count] - v);
            return Math.Abs(a.Cross(b)) > 1e-7 * a.Length * b.Length || a.Dot(b) < 0;
        })];
        return clean.Length >= 3 && SignedArea(clean) > 0 ? clean : null;
    }

    /// <summary>El contorno sin entrantes, como una goma alrededor.</summary>
    private static Vec2[] Hull(Vec2[] points)
    {
        Vec2[] sorted = [.. points.OrderBy(v => v.X).ThenBy(v => v.Y)];
        List<Vec2> Half(IEnumerable<Vec2> way)
        {
            var list = new List<Vec2>();
            foreach (var v in way)
            {
                while (list.Count > 1 && (list[^1] - list[^2]).Cross(v - list[^1]) <= 0) list.RemoveAt(list.Count - 1);
                list.Add(v);
            }
            list.RemoveAt(list.Count - 1);
            return list;
        }
        return [.. Half(sorted), .. Half(sorted.Reverse())];
    }
}
