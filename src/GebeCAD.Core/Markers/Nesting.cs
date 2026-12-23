using System.Numerics;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Markers;

/// <summary>
/// Una pieza en franjas: en cada una, de dónde a dónde llega. Siempre cubre la pieza entera, así que si dos no coinciden en ninguna franja, no se montan.
/// Lleva ya el hueco que se le deja alrededor.
/// </summary>
internal sealed class NestShape
{
    /// <summary>
    /// Lo que se ensancha cada franja (mm). Se busca con números de menos decimales, que a varios metros del principio se equivocan en alguna diezmilésima:
    /// sin este margen, dos lados rectos podían quedar montados esa pizca.
    /// </summary>
    private const double Margin = 0.005;

    /// <summary>Un trozo seguido de franjas, desde <c>First</c>.</summary>
    internal readonly record struct Run(int First, float[] Low, float[] High);

    private NestShape(Run[] runs, int rows, int bottom, int top, float left, float right) => (Runs, Rows, Bottom, Top, Left, Right) = (runs, rows, bottom, top, left, right);

    public Run[] Runs { get; }

    /// <summary>Franjas que ocupa la pieza, sin contar el hueco de alrededor.</summary>
    public int Rows { get; }

    /// <summary>Primera franja con algo y la siguiente a la última, contando el hueco.</summary>
    public int Bottom { get; }
    public int Top { get; }

    /// <summary>De dónde a dónde llega a lo largo, respecto de su esquina (con el hueco, puede empezar antes de 0).</summary>
    public float Left { get; }
    public float Right { get; }

    /// <summary>
    /// Pasa a franjas uno o varios contornos (piezas unidas). La franja 0 empieza en <paramref name="from"/>. Con <paramref name="loose"/> vale también si
    /// luego se sube hasta una franja más, para las que tienen que caer en su raya.
    /// </summary>
    public static NestShape Of(IReadOnlyList<IReadOnlyList<Vec2>> outlines, double row, double from, int count, double gap, bool loose)
    {
        var real = count + (loose ? 1 : 0);
        var pad = gap > 0 ? (int)Math.Ceiling(gap / row) + 1 : 0;
        (from, count) = (from - pad * row, real + 2 * pad);
        var rows = new List<(double Low, double High)>[count];
        for (var k = 0; k < count; k++) rows[k] = [];
        foreach (var shape in outlines)
        {
            var own = Projected(shape, row, from, count);
            for (var k = 0; k < count; k++)
                for (var m = Math.Max(0, k - pad); m <= Math.Min(count - 1, k + pad); m++)
                {
                    var apart = Math.Max(0, Math.Abs(k - m) - 1) * row;
                    if (apart > gap) continue;
                    var wide = Math.Sqrt(gap * gap - apart * apart);
                    foreach (var (low, high) in own[m]) rows[k].Add((low - wide, high + wide));
                }
        }
        if (loose)
            for (var k = count - 1; k > 0; k--) rows[k].AddRange(rows[k - 1]);
        for (var k = 0; k < count; k++) rows[k] = Joined(rows[k], row);

        var runs = new List<Run>();
        var most = rows.Max(r => r.Count);
        for (var layer = 0; layer < most; layer++)
            for (var k = 0; k < count; k++)
            {
                if (rows[k].Count <= layer) continue;
                var end = k;
                while (end < count && rows[end].Count > layer) end++;
                var (lows, highs) = (new float[end - k], new float[end - k]);
                for (var i = k; i < end; i++) (lows[i - k], highs[i - k]) = ((float)(rows[i][layer].Low - Margin), (float)(rows[i][layer].High + Margin));
                runs.Add(new Run(k - pad, lows, highs));
                k = end;
            }
        return new NestShape([.. runs], real, runs.Min(r => r.First), runs.Max(r => r.First + r.Low.Length), runs.Min(r => r.Low.Min()), runs.Max(r => r.High.Max()));
    }

    /// <summary>Lo que ocupa a lo largo el trozo de contorno que cae en cada franja, exacto: donde entra por abajo y lo que recorre cada lado dentro de ella.</summary>
    private static List<(double, double)>[] Projected(IReadOnlyList<Vec2> shape, double row, double from, int count)
    {
        var rows = new List<(double, double)>[count];
        var crossings = new List<double>[count];
        for (var k = 0; k < count; k++) (rows[k], crossings[k]) = ([], []);
        for (var i = 0; i < shape.Count; i++)
        {
            var (a, b) = (shape[i], shape[(i + 1) % shape.Count]);
            if (a.Y > b.Y) (a, b) = (b, a);
            double At(double y) => b.Y - a.Y < 1e-12 ? a.X : a.X + (b.X - a.X) * Math.Clamp((y - a.Y) / (b.Y - a.Y), 0, 1);
            var first = Math.Clamp((int)Math.Floor((a.Y - from) / row), 0, count - 1);
            var last = Math.Clamp((int)Math.Floor((b.Y - from) / row), 0, count - 1);
            for (var k = first; k <= last; k++)
            {
                var bottom = from + k * row;
                if (bottom + row < a.Y || bottom > b.Y) continue;
                if (b.Y - a.Y < 1e-12) rows[k].Add((Math.Min(a.X, b.X), Math.Max(a.X, b.X)));
                else
                {
                    var (x1, x2) = (At(Math.Max(bottom, a.Y)), At(Math.Min(bottom + row, b.Y)));
                    rows[k].Add((Math.Min(x1, x2), Math.Max(x1, x2)));
                    if (a.Y <= bottom && b.Y > bottom) crossings[k].Add(At(bottom));
                }
            }
        }
        for (var k = 0; k < count; k++)
        {
            crossings[k].Sort();
            for (var i = 0; i + 1 < crossings[k].Count; i += 2) rows[k].Add((crossings[k][i], crossings[k][i + 1]));
        }
        return rows;
    }

    /// <summary>Junta los trozos que se tocan, y los que dejan entre ellos un hueco en el que no cabe nada.</summary>
    private static List<(double Low, double High)> Joined(List<(double Low, double High)> parts, double slack)
    {
        parts.Sort();
        var list = new List<(double Low, double High)>();
        foreach (var (low, high) in parts)
            if (list.Count > 0 && low <= list[^1].High + slack * 2) list[^1] = (list[^1].Low, Math.Max(list[^1].High, high));
            else list.Add((low, high));
        return list;
    }

    /// <summary>Cuánto se montan (suma de lo que coinciden en cada franja) con la otra a <paramref name="dx"/> y <paramref name="dy"/> franjas de esta.</summary>
    public float Overlap(NestShape other, float dx, int dy)
    {
        var total = 0f;
        foreach (var a in Runs)
            foreach (var b in other.Runs)
            {
                var from = Math.Max(a.First, b.First + dy);
                var to = Math.Min(a.First + a.Low.Length, b.First + dy + b.Low.Length);
                var n = to - from;
                if (n <= 0) continue;
                var al = a.Low.AsSpan(from - a.First, n);
                var ah = a.High.AsSpan(from - a.First, n);
                var bl = b.Low.AsSpan(from - b.First - dy, n);
                var bh = b.High.AsSpan(from - b.First - dy, n);
                var i = 0;
                if (n >= Vector<float>.Count)
                {
                    var (by, sum) = (new Vector<float>(dx), Vector<float>.Zero);
                    for (; i <= n - Vector<float>.Count; i += Vector<float>.Count)
                    {
                        var high = Vector.Min(new Vector<float>(ah[i..]), new Vector<float>(bh[i..]) + by);
                        var low = Vector.Max(new Vector<float>(al[i..]), new Vector<float>(bl[i..]) + by);
                        sum += Vector.Max(high - low, Vector<float>.Zero);
                    }
                    total += Vector.Sum(sum);
                }
                for (; i < n; i++) total += Math.Max(0, Math.Min(ah[i], bh[i] + dx) - Math.Max(al[i], bl[i] + dx));
            }
        return total;
    }
}

/// <summary>Una manera de poner una pieza (girada, volteada…) y en qué sitios puede ir.</summary>
/// <param name="Row">Franja fija (media pieza en el doblez), o null si va a cualquier altura.</param>
/// <param name="MatchX">Dónde tiene que caer a lo largo: cada cuánto y desde dónde, o null si da igual.</param>
/// <param name="MatchRow">Lo mismo a lo ancho, en franjas (con decimales).</param>
internal sealed record NestPose(NestShape Shape, double Width, double Height, int? Row = null, (double Every, double From)? MatchX = null, (double Every, double From)? MatchRow = null);

/// <summary>Una pieza que hay que colocar, con sus posturas y su superficie.</summary>
internal sealed record NestItem(IReadOnlyList<NestPose> Poses, double Area);

/// <summary>Dónde ha quedado una pieza: su postura, su esquina a lo largo (mm) y a lo ancho (franjas, con decimales si tiene que casar).</summary>
internal readonly record struct NestSpot(int Pose, float X, double Row);

/// <summary>
/// Colocación automática (0.44). Primero pone las piezas de grande a pequeña donde antes quepan. Después acorta un poco la tela, deja que se monten y las va
/// separando: cada vez busca a la que estorba el sitio en el que menos se monta, y las parejas que siguen montadas pesan más, para no dar vueltas a lo
/// mismo. Si lo consigue, acorta otra vez; si no, cambia de sitio dos piezas grandes y lo vuelve a intentar hasta que se acaba el tiempo.
/// </summary>
internal sealed class Nester
{
    private readonly NestItem[] items;
    private readonly (NestShape Shape, float X, int Row)[] walls;
    private readonly int rows;
    private readonly int n;

    /// <param name="rows">Franjas útiles de la tela, de orillo a orillo.</param>
    /// <param name="walls">Lo que no se puede tocar: zonas malas y piezas que se quedan donde están.</param>
    /// <param name="shortest">Hasta donde ya llega lo que no se toca: acortar más no sirve de nada.</param>
    public Nester(IReadOnlyList<NestItem> items, int rows, IReadOnlyList<(NestShape Shape, float X, int Row)> walls, double shortest = 0)
    {
        (this.items, this.rows, this.walls) = ([.. items], rows, [.. walls]);
        n = this.items.Length;
        MinLength = Math.Max(shortest, this.items.Length == 0 ? 0 : this.items.Max(i => i.Poses.Min(p => p.Width)));
    }

    /// <summary>Por debajo de esto no se puede: la pieza más larga, o lo que ya está puesto.</summary>
    public double MinLength { get; }

    public sealed record Result(NestSpot[] Spots, double Length);

    // ---------- Primer intento ----------

    /// <summary>De grande a pequeña, cada una en el sitio en el que acaba antes. Da una marcada buena en un momento; <paramref name="shuffle"/> cambia un poco el orden.</summary>
    public Result Draft(Random? shuffle = null, CancellationToken stop = default)
    {
        var order = Enumerable.Range(0, n).OrderByDescending(i => items[i].Area * (shuffle is null ? 1 : 0.7 + 0.6 * shuffle.NextDouble())).ThenBy(i => i).ToArray();
        var spots = new NestSpot[n];
        var placed = new List<(NestShape Shape, float X, int Row)>(walls);
        var length = 0.0;
        foreach (var i in order)
        {
            NestSpot? best = null;
            var least = double.MaxValue;
            for (var v = 0; v < items[i].Poses.Count; v++)
            {
                var pose = items[i].Poses[v];
                foreach (var row in RowsOf(pose, stop.IsCancellationRequested ? 8 : 2))
                {
                    var x = FirstFree(pose, row, placed, least - pose.Width);
                    var end = x + pose.Width;
                    // A igual final, la de más abajo.
                    if (end < least - 0.05) (least, best) = (end, new NestSpot(v, (float)x, row));
                }
            }
            spots[i] = best!.Value;
            var chosen = items[i].Poses[spots[i].Pose];
            placed.Add((chosen.Shape, spots[i].X, (int)Math.Floor(spots[i].Row)));
            length = Math.Max(length, spots[i].X + chosen.Width);
        }
        return new Result(spots, length);
    }

    private IEnumerable<double> RowsOf(NestPose pose, int step)
    {
        if (pose.Row is int only)
        {
            if (pose.Height <= rows + 1e-6) yield return only;
        }
        else if (pose.MatchRow is var (every, from))
            for (var r = from - Math.Floor(from / every) * every; Fits(pose, r); r += every) yield return r;
        else
            for (var r = 0; r <= rows - pose.Shape.Rows; r += step) yield return r;
    }

    /// <summary>¿Hay alguna altura en la que quepa?</summary>
    public static bool HasRoom(NestPose pose, int rows) => new Nester([], rows, []).RowsOf(pose, rows + 1).Any();

    private bool Fits(NestPose pose, double row) => row >= -1e-6 && Math.Floor(row) + pose.Shape.Rows <= rows + (pose.MatchRow is null ? 0 : 1) && row + pose.Height <= rows + 1e-6;

    /// <summary>Lo antes que cabe a esa altura, sin pasar de <paramref name="most"/>.</summary>
    private static double FirstFree(NestPose pose, double row, List<(NestShape Shape, float X, int Row)> placed, double most)
    {
        var at = (int)Math.Floor(row);
        var spans = new List<(double From, double To)>();
        foreach (var (shape, x, r) in placed)
        {
            var dy = r - at;
            if (dy + shape.Bottom >= pose.Shape.Top || dy + shape.Top <= pose.Shape.Bottom) continue;
            foreach (var a in pose.Shape.Runs)
                foreach (var b in shape.Runs)
                {
                    var from = Math.Max(a.First, b.First + dy);
                    var to = Math.Min(a.First + a.Low.Length, b.First + dy + b.Low.Length);
                    // Las franjas seguidas dan huecos casi iguales: se juntan sobre la marcha.
                    var (low, high) = (double.MaxValue, double.MinValue);
                    for (var k = from; k < to; k++)
                    {
                        var (f, t) = (b.Low[k - b.First - dy] + x - a.High[k - a.First], b.High[k - b.First - dy] + x - a.Low[k - a.First]);
                        if (f <= high && t >= low) (low, high) = (Math.Min(low, f), Math.Max(high, t));
                        else
                        {
                            if (high > low) spans.Add((low, high));
                            (low, high) = (f, t);
                        }
                    }
                    if (high > low) spans.Add((low, high));
                }
        }
        spans.Sort();
        var free = Aligned(pose, 0);
        foreach (var (from, to) in spans)
        {
            if (free > most) break;
            if (from < free && to > free) free = Aligned(pose, to);
        }
        return free;
    }

    private static double Aligned(NestPose pose, double x) => pose.MatchX is var (every, from) ? from + Math.Ceiling((x - from) / every - 1e-9) * every : x;

    // ---------- Mejorar ----------

    /// <summary>
    /// Mejora una marcada hasta que se acaba el tiempo. <paramref name="better"/> avisa de cada una mejor que la anterior; <paramref name="done"/> dice por
    /// dónde va (0 a 1).
    /// </summary>
    public Result Improve(Result start, TimeSpan time, int workers, Action<Result>? better, Action<double>? done, CancellationToken stop, int seed = 1)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var best = start;
        var door = new Lock();
        if (n == 0) return best;
        void Take(Result r)
        {
            lock (door)
            {
                if (r.Length >= best.Length - 1e-3) return;
                best = r;
                better?.Invoke(r);
            }
        }
        double Used() => stop.IsCancellationRequested ? 1 : Math.Min(1, clock.Elapsed / time);
        Result Best()
        {
            lock (door) return best;
        }
        void Work(int id)
        {
            var search = new Search(this, new Random(seed * 7919 + id));
            search.Explore(id == 0 ? start : Draft(new Random(seed * 31 + id), stop), () => Used() / Exploring, Take);
            search.Compress(Best, () => (Used() - Exploring) / (1 - Exploring), Take);
        }
        var threads = Enumerable.Range(0, Math.Max(1, workers)).Select(id => new Thread(() => Work(id)) { IsBackground = true, Priority = ThreadPriority.BelowNormal }).ToArray();
        foreach (var t in threads) t.Start();
        while (threads.Any(t => t.IsAlive))
        {
            done?.Invoke(Used());
            threads.First(t => t.IsAlive).Join(150);
        }
        done?.Invoke(1);
        return best;
    }

    /// <summary>Parte del tiempo que se dedica a buscar por todas partes; el resto, a apurar la mejor.</summary>
    private const double Exploring = 0.75;

    /// <summary>Lo que lleva entre manos cada hilo.</summary>
    private sealed class Search
    {
        private readonly Nester nest;
        private readonly Random random;
        private readonly int n;
        private readonly NestSpot[] at;
        private readonly float[] left, right;
        private readonly int[] low, high, rowOf;
        private readonly NestShape[] shapes;
        private readonly float[] weights; // de cada pieza con cada pieza y, detrás, con cada zona fija
        private readonly float[] scale;   // lo que cuenta cada una por su tamaño
        private readonly int wide;
        private double length;

        public Search(Nester nest, Random random)
        {
            (this.nest, this.random, n) = (nest, random, nest.n);
            wide = n + nest.walls.Length;
            (at, left, right, low, high, rowOf, shapes) = (new NestSpot[n], new float[wide], new float[wide], new int[wide], new int[wide], new int[wide], new NestShape[wide]);
            weights = new float[n * wide];
            scale = new float[wide];
            for (var i = 0; i < n; i++) scale[i] = (float)Math.Pow(nest.items[i].Area, 0.25);
            for (var k = n; k < wide; k++)
            {
                var (shape, x, row) = nest.walls[k - n];
                rowOf[k] = row;
                (shapes[k], left[k], right[k], low[k], high[k], scale[k]) = (shape, x + shape.Left, x + shape.Right, row + shape.Bottom, row + shape.Top, scale.Take(n).Max());
            }
        }

        private void Put(int i, NestSpot spot)
        {
            at[i] = spot;
            var shape = nest.items[i].Poses[spot.Pose].Shape;
            shapes[i] = shape;
            (left[i], right[i]) = (spot.X + shape.Left, spot.X + shape.Right);
            rowOf[i] = (int)Math.Floor(spot.Row);
            (low[i], high[i]) = (rowOf[i] + shape.Bottom, rowOf[i] + shape.Top);
        }

        private void Load(IReadOnlyList<NestSpot> spots)
        {
            for (var i = 0; i < n; i++) Put(i, spots[i]);
        }

        /// <summary>Lo que se monta con todas las demás en ese sitio, con el peso de cada pareja. Deja de contar en cuanto pasa de <paramref name="most"/>.</summary>
        private float Cost(int i, NestShape shape, float x, int row, float most)
        {
            var (l, r, bottom, top) = (x + shape.Left, x + shape.Right, row + shape.Bottom, row + shape.Top);
            var total = 0f;
            for (var j = 0; j < wide; j++)
            {
                if (left[j] >= r || right[j] <= l || low[j] >= top || high[j] <= bottom || j == i) continue;
                var over = shape.Overlap(shapes[j], (j < n ? at[j].X : nest.walls[j - n].X) - x, rowOf[j] - row);
                if (over <= 0) continue;
                total += weights[i * wide + j] * MathF.Sqrt(over) * scale[j];
                if (total >= most) return total;
            }
            return total;
        }

        private float Now(int i, float most = float.MaxValue) => Cost(i, shapes[i], at[i].X, rowOf[i], most);

        // ---------- Mover una ----------

        private bool Random(NestPose pose, out NestSpot spot, int index)
        {
            spot = default;
            var room = length - pose.Width;
            if (room < 0) return false;
            var x = random.NextDouble() * room;
            var row = pose.Row ?? random.NextDouble() * Math.Max(0, nest.rows - pose.Height);
            return Legal(pose, x, row, index, out spot);
        }

        /// <summary>El sitio permitido más cercano: dentro de la tela, en su franja y en su raya.</summary>
        private bool Legal(NestPose pose, double x, double row, int index, out NestSpot spot)
        {
            var room = length - pose.Width;
            spot = default;
            if (room < 0) return false;
            x = Math.Clamp(x, 0, room);
            if (pose.MatchX is var (every, from))
            {
                x = from + Math.Round((x - from) / every) * every;
                if (x < -1e-6) x += every;
                if (x > room + 1e-6) x -= every;
                if (x < -1e-6) return false;
            }
            row = Math.Clamp(row, 0, Math.Max(0, nest.rows - pose.Height));
            if (pose.Row is int only) row = only;
            else if (pose.MatchRow is var (e, f))
            {
                row = f + Math.Round((row - f) / e) * e;
                if (row < -1e-6) row += e;
                if (!nest.Fits(pose, row)) row -= e;
                if (row < -1e-6 || !nest.Fits(pose, row)) return false;
            }
            else row = Math.Clamp(Math.Round(row), 0, nest.rows - pose.Shape.Rows);
            spot = new NestSpot(index, (float)x, Math.Max(0, row));
            return true;
        }

        /// <summary>Busca a la pieza un sitio en el que se monte menos: por toda la tela, cerca de donde está, y afinando los mejores.</summary>
        private bool Relocate(int i, int samples)
        {
            var item = nest.items[i];
            var now = Now(i);
            if (now <= 0) return false;
            Span<(float Cost, NestSpot Spot)> top = stackalloc (float, NestSpot)[3];
            top.Fill((float.MaxValue, default));
            top[0] = (now, at[i]);
            void Try(NestSpot spot, Span<(float Cost, NestSpot Spot)> top)
            {
                var cost = Cost(i, item.Poses[spot.Pose].Shape, spot.X, (int)Math.Floor(spot.Row), top[2].Cost);
                if (cost >= top[2].Cost) return;
                top[2] = (cost, spot);
                if (top[2].Cost < top[1].Cost) (top[1], top[2]) = (top[2], top[1]);
                if (top[1].Cost < top[0].Cost) (top[0], top[1]) = (top[1], top[0]);
            }
            for (var k = 0; k < samples; k++)
            {
                var v = random.Next(item.Poses.Count);
                if (Random(item.Poses[v], out var spot, v)) Try(spot, top);
                if (k % 3 != 0) continue;
                // Cerca de donde está, con cualquier postura.
                var pose = item.Poses[at[i].Pose];
                if (Legal(item.Poses[v], at[i].X + (random.NextDouble() - 0.5) * pose.Width * 0.6, at[i].Row + (random.NextDouble() - 0.5) * pose.Height * 0.6, v, out spot)) Try(spot, top);
            }
            var best = (Cost: now, Spot: at[i]);
            foreach (var t in top)
            {
                if (t.Cost >= float.MaxValue) break;
                var fine = Refined(i, t.Cost, t.Spot);
                if (fine.Cost < best.Cost) best = fine;
                if (best.Cost <= 0) break;
            }
            if (best.Cost >= now) return false;
            Put(i, best.Spot);
            return true;
        }

        /// <summary>Baja por la cuesta: pasos cada vez más cortos hacia donde se monte menos.</summary>
        private (float Cost, NestSpot Spot) Refined(int i, float cost, NestSpot spot)
        {
            var pose = nest.items[i].Poses[spot.Pose];
            var (stepX, stepRow) = (pose.Width * 0.08, Math.Max(1, pose.Height * 0.08));
            while (cost > 0 && (stepX > 0.15 || stepRow > 0.9))
            {
                var better = false;
                for (var way = random.Next(8); !better && way >= 0; way = -1)
                    for (var k = 0; k < 8 && !better; k++)
                    {
                        var (dx, dy) = Ways[(way + k) % 8];
                        if (dx == 0 && pose.Row is not null) continue;
                        if (!Legal(pose, spot.X + dx * stepX, spot.Row + dy * stepRow, spot.Pose, out var next) || next == spot) continue;
                        var c = Cost(i, pose.Shape, next.X, (int)Math.Floor(next.Row), cost);
                        if (c >= cost) continue;
                        (cost, spot, better) = (c, next, true);
                    }
                (stepX, stepRow) = better ? (stepX * 1.1, stepRow * 1.1) : (stepX * 0.5, stepRow * 0.5);
                if (stepX < 0.15 && stepRow > 0.9) stepX = 0.15;
                if (stepRow < 0.9 && stepX > 0.15) stepRow = 1;
                if (!better && stepX <= 0.15 && stepRow <= 1) break;
            }
            return (cost, spot);
        }

        private static readonly (int X, int Y)[] Ways = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (-1, -1), (1, -1)];

        // ---------- Separarlas ----------

        private double Loss()
        {
            var total = 0.0;
            for (var i = 0; i < n; i++)
                for (var j = i + 1; j < wide; j++) total += Pair(i, j);
            return total;
        }

        private float Pair(int i, int j)
        {
            if (left[j] >= right[i] || right[j] <= left[i] || low[j] >= high[i] || high[j] <= low[i]) return 0;
            var over = shapes[i].Overlap(shapes[j], (j < n ? at[j].X : nest.walls[j - n].X) - at[i].X, rowOf[j] - rowOf[i]);
            return over <= 0 ? 0 : MathF.Sqrt(over) * scale[i] * scale[j];
        }

        /// <summary>Las va moviendo hasta que ninguna se monta. False si después de insistir no lo consigue: deja lo menos montado que ha visto.</summary>
        private bool Separate(int samples, int patience, int strikes, Func<double> used)
        {
            Array.Fill(weights, 1);
            var (bestSpots, least) = ((NestSpot[])at.Clone(), Loss());
            if (least <= 0) return true;
            var order = Enumerable.Range(0, n).ToArray();
            for (var strike = 0; strike < strikes;)
            {
                var (before, idle) = (least, 0);
                while (idle < patience)
                {
                    if (used() >= 1) goto End;
                    random.Shuffle(order);
                    foreach (var i in order) Relocate(i, samples);
                    // Las parejas que siguen montadas pesan más; las demás se van olvidando.
                    var (loss, worst) = (0.0, 0f);
                    for (var i = 0; i < n; i++)
                        for (var j = i + 1; j < wide; j++)
                        {
                            var over = Pair(i, j);
                            pairs[i * wide + j] = over;
                            loss += over;
                            worst = Math.Max(worst, over);
                        }
                    if (loss <= 0) return true;
                    for (var i = 0; i < n; i++)
                        for (var j = i + 1; j < wide; j++)
                        {
                            var over = pairs[i * wide + j];
                            var w = weights[i * wide + j];
                            w = over > 0 ? w * (1.2f + 0.8f * over / worst) : Math.Max(1, w * 0.95f);
                            weights[i * wide + j] = w;
                            if (j < n) weights[j * wide + i] = w;
                        }
                    if (loss < least)
                    {
                        if (loss < least * 0.98) idle = 0;
                        (least, bestSpots) = (loss, (NestSpot[])at.Clone());
                    }
                    else idle++;
                }
                strike = least < before * 0.98 ? 0 : strike + 1;
                Load(bestSpots);
            }
        End:
            Load(bestSpots);
            return false;
        }

        private float[] pairs = [];

        /// <summary>Acorta la tela: por un sitio al azar, lo de la derecha se echa encima.</summary>
        private void Shrink(double to)
        {
            var (by, cut) = (length - to, random.NextDouble() * length);
            length = to;
            for (var i = 0; i < n; i++)
            {
                var pose = nest.items[i].Poses[at[i].Pose];
                var x = at[i].X + pose.Width / 2 > cut ? at[i].X - by : at[i].X;
                if (pose.Width <= length && Legal(pose, x, at[i].Row, at[i].Pose, out var spot)) Put(i, spot);
                else // en esta postura ya no cabe
                    for (var v = 0; v < nest.items[i].Poses.Count; v++)
                        if (Legal(nest.items[i].Poses[v], x, at[i].Row, v, out spot))
                        {
                            Put(i, spot);
                            break;
                        }
            }
        }

        private int Samples => 40 + 15 * Math.Min(8, nest.items.Max(i => i.Poses.Count));

        public void Explore(Result start, Func<double> used, Action<Result> found)
        {
            pairs = new float[n * wide];
            Load(start.Spots);
            length = start.Length;
            var good = ((NestSpot[])at.Clone(), length);
            found(start);
            var failed = new List<(double Loss, NestSpot[] Spots)>();
            var big = Enumerable.Range(0, n).OrderByDescending(i => nest.items[i].Area).Take(Math.Max(2, n * 3 / 5)).ToArray();
            Shrink(Math.Max(nest.MinLength, length * (1 - 0.01)));
            while (used() < 1)
            {
                if (Separate(Samples, 60, 3, used))
                {
                    good = ((NestSpot[])at.Clone(), length);
                    found(new Result(good.Item1, Extent()));
                    if (length <= nest.MinLength + 0.01) return;
                    length = Extent();
                    failed.Clear();
                    Shrink(Math.Max(nest.MinLength, length * (1 - 0.003)));
                    continue;
                }
                if (used() >= 1) break;
                failed.Add((Loss(), (NestSpot[])at.Clone()));
                failed.Sort((a, b) => a.Loss.CompareTo(b.Loss));
                // Se parte de uno de los que menos se montaban, y se cambian de sitio dos piezas grandes.
                var pick = Math.Min(failed.Count - 1, (int)Math.Abs(Gaussian() * 0.25 * failed.Count));
                Load(failed[pick].Spots);
                for (var turns = 1 + random.Next(2); turns > 0; turns--)
                {
                    var (a, b) = (big[random.Next(big.Length)], big[random.Next(big.Length)]);
                    if (a == b || Math.Abs(nest.items[a].Area - nest.items[b].Area) < 1e-6 * nest.items[a].Area) b = big[random.Next(big.Length)];
                    if (a == b) continue;
                    var (sa, sb) = (at[a], at[b]);
                    var (pa, pb) = (random.Next(nest.items[a].Poses.Count), random.Next(nest.items[b].Poses.Count));
                    if (Legal(nest.items[a].Poses[pa], sb.X, sb.Row, pa, out var na) && Legal(nest.items[b].Poses[pb], sa.X, sa.Row, pb, out var nb))
                    {
                        Put(a, na);
                        Put(b, nb);
                    }
                }
            }
        }

        private double Gaussian() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

        /// <summary>Apura la mejor: la acorta muy poco cada vez, cada vez por un sitio.</summary>
        public void Compress(Func<Result> best, Func<double> used, Action<Result> found)
        {
            pairs = new float[n * wide];
            while (used() < 1)
            {
                var from = best();
                length = from.Length;
                Load(from.Spots);
                if (length <= nest.MinLength + 0.01) return;
                var step = 0.0005 * Math.Pow(0.02, Math.Clamp(used(), 0, 1));
                Shrink(Math.Max(nest.MinLength, length * (1 - step)));
                if (Separate(Samples, 60, 2, used)) found(new Result((NestSpot[])at.Clone(), Extent()));
            }
        }

        private double Extent()
        {
            var end = 0.0;
            for (var i = 0; i < n; i++) end = Math.Max(end, at[i].X + nest.items[i].Poses[at[i].Pose].Width);
            return end;
        }
    }
}
