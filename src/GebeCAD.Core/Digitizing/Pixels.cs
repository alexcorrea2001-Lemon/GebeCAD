namespace GebeCAD.Core.Digitizing;

/// <summary>Operaciones de imagen que usa el buscador de papel: percentiles en una ventana, engordar y adelgazar manchas, y separarlas.</summary>
internal static class Pixels
{
    /// <summary>
    /// Dos percentiles del gris en la ventana de lado 2·radius+1 alrededor de cada píxel. Una raya de lápiz ocupa poca ventana y no los
    /// mueve; la veta de la madera, sí.
    /// </summary>
    public static (byte[] Low, byte[] High) Percentiles(byte[] gray, int w, int h, int radius, double low, double high)
    {
        var (lows, highs) = (new byte[gray.Length], new byte[gray.Length]);
        Parallel.For(0, h, y =>
        {
            Span<int> counts = stackalloc int[256];
            var (y0, y1) = (Math.Max(0, y - radius), Math.Min(h - 1, y + radius));
            var rows = y1 - y0 + 1;
            var total = 0;
            for (var x = 0; x <= Math.Min(radius, w - 1); x++)
                for (var j = y0; j <= y1; j++) counts[gray[(j * w) + x]]++;
            total = rows * (Math.Min(radius, w - 1) + 1);
            // Para cada percentil, su valor y cuántos hay por debajo de él: al mover la ventana solo se corrige un poco.
            var (a, belowA, b, belowB) = (0, 0, 0, 0);
            for (var x = 0; x < w; x++)
            {
                if (x > 0)
                {
                    var (gone, fresh) = (x - radius - 1, x + radius);
                    if (gone >= 0)
                    {
                        for (var j = y0; j <= y1; j++)
                        {
                            var v = gray[(j * w) + gone];
                            counts[v]--;
                            if (v < a) belowA--;
                            if (v < b) belowB--;
                        }
                        total -= rows;
                    }
                    if (fresh < w)
                    {
                        for (var j = y0; j <= y1; j++)
                        {
                            var v = gray[(j * w) + fresh];
                            counts[v]++;
                            if (v < a) belowA++;
                            if (v < b) belowB++;
                        }
                        total += rows;
                    }
                }
                var (needA, needB) = ((int)(low * (total - 1)), (int)(high * (total - 1)));
                while (belowA > needA) belowA -= counts[--a];
                while (belowA + counts[a] <= needA) belowA += counts[a++];
                while (belowB > needB) belowB -= counts[--b];
                while (belowB + counts[b] <= needB) belowB += counts[b++];
                (lows[(y * w) + x], highs[(y * w) + x]) = ((byte)a, (byte)b);
            }
        });
        return (lows, highs);
    }

    /// <summary>Distancia al cuadrado de cada píxel al más cercano que cumple (fuera de la imagen no hay nada).</summary>
    private static int[] Distances(bool[] mask, int w, int h, bool to)
    {
        const int far = 1 << 14;
        var down = new int[mask.Length];
        Parallel.For(0, w, x =>
        {
            var d = far;
            for (var y = 0; y < h; y++) down[(y * w) + x] = d = mask[(y * w) + x] == to ? 0 : Math.Min(far, d + 1);
            d = far;
            for (var y = h - 1; y >= 0; y--)
            {
                d = mask[(y * w) + x] == to ? 0 : Math.Min(far, d + 1);
                if (d < down[(y * w) + x]) down[(y * w) + x] = d;
            }
        });
        var result = new int[mask.Length];
        Parallel.For(0, h, () => (new int[w], new double[w + 1]), (y, _, buffers) =>
        {
            var (centers, limits) = buffers;
            var row = y * w;
            double Cost(int i) => (double)down[row + i] * down[row + i];
            var k = 0;
            centers[0] = 0;
            (limits[0], limits[1]) = (double.NegativeInfinity, double.PositiveInfinity);
            for (var q = 1; q < w; q++)
            {
                double s;
                while (true)
                {
                    var p = centers[k];
                    s = (Cost(q) + ((double)q * q) - (Cost(p) + ((double)p * p))) / (2.0 * (q - p));
                    if (s > limits[k]) break;
                    k--;
                }
                centers[++k] = q;
                limits[k] = s;
                limits[k + 1] = double.PositiveInfinity;
            }
            k = 0;
            for (var q = 0; q < w; q++)
            {
                while (limits[k + 1] < q) k++;
                var p = centers[k];
                result[row + q] = (int)Math.Min(int.MaxValue / 2, ((double)(q - p) * (q - p)) + Cost(p));
            }
            return buffers;
        }, _ => { });
        return result;
    }

    public static bool[] Dilate(bool[] mask, int w, int h, double radius)
    {
        var d = Distances(mask, w, h, true);
        var limit = radius * radius;
        return Array.ConvertAll(d, v => v <= limit);
    }

    public static bool[] Erode(bool[] mask, int w, int h, double radius)
    {
        var d = Distances(mask, w, h, false);
        var limit = radius * radius;
        return Array.ConvertAll(d, v => v > limit);
    }

    /// <summary>Lo que hay de cada píxel de la mancha a lo que queda fuera de ella, al cuadrado.</summary>
    public static int[] Reach(bool[] mask, int w, int h) => Distances(mask, w, h, false);

    /// <summary>Quita lo que sobresale y es más estrecho que el doble del radio.</summary>
    public static bool[] Open(bool[] mask, int w, int h, double radius) => Dilate(Erode(mask, w, h, radius), w, h, radius);

    /// <summary>Rellena rendijas y huecos más estrechos que el doble del radio.</summary>
    public static bool[] Close(bool[] mask, int w, int h, double radius) => Erode(Dilate(mask, w, h, radius), w, h, radius);

    /// <summary>Manchas sueltas (unidas por los lados) de al menos <paramref name="least"/> píxeles, de mayor a menor: su número en el mapa, cuánto ocupan y su caja.</summary>
    public static (int[] Map, List<Blob> Blobs) Split(bool[] mask, int w, int h, int least)
    {
        var map = new int[mask.Length];
        var blobs = new List<Blob>();
        var stack = new Stack<int>();
        var next = 0;
        for (var start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || map[start] != 0) continue;
            next++;
            var (area, x0, y0, x1, y1) = (0, w, h, 0, 0);
            stack.Push(start);
            map[start] = next;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                var (x, y) = (i % w, i / w);
                area++;
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
                void Try(int j)
                {
                    if (!mask[j] || map[j] != 0) return;
                    map[j] = next;
                    stack.Push(j);
                }
                if (x > 0) Try(i - 1);
                if (x < w - 1) Try(i + 1);
                if (y > 0) Try(i - w);
                if (y < h - 1) Try(i + w);
            }
            if (area >= least) blobs.Add(new Blob(next, area, x0, y0, x1, y1));
        }
        blobs.Sort((a, b) => b.Area.CompareTo(a.Area));
        return (map, blobs);
    }

    /// <summary>La mancha sin huecos por dentro: todo lo que no se alcanza desde el borde de la imagen.</summary>
    public static bool[] Filled(bool[] mask, int w, int h)
    {
        var outside = new bool[mask.Length];
        var stack = new Stack<int>();
        void Try(int i)
        {
            if (mask[i] || outside[i]) return;
            outside[i] = true;
            stack.Push(i);
        }
        for (var x = 0; x < w; x++)
        {
            Try(x);
            Try(((h - 1) * w) + x);
        }
        for (var y = 0; y < h; y++)
        {
            Try(y * w);
            Try((y * w) + w - 1);
        }
        while (stack.Count > 0)
        {
            var i = stack.Pop();
            var (x, y) = (i % w, i / w);
            if (x > 0) Try(i - 1);
            if (x < w - 1) Try(i + 1);
            if (y > 0) Try(i - w);
            if (y < h - 1) Try(i + w);
        }
        return Array.ConvertAll(outside, o => !o);
    }

    /// <summary>Media de los valores que cuentan en la ventana de cada píxel, y qué parte de la ventana cuenta.</summary>
    public static (float[] Mean, float[] Share) MeanWhere(byte[] gray, bool[] counts, int w, int h, int radius) => MeanWhere(Array.ConvertAll(gray, g => (float)g), counts, w, h, radius);

    /// <inheritdoc cref="MeanWhere(byte[], bool[], int, int, int)"/>
    public static (float[] Mean, float[] Share) MeanWhere(float[] gray, bool[] counts, int w, int h, int radius)
    {
        var (sum, number) = (new double[(w + 1) * (h + 1)], new int[(w + 1) * (h + 1)]);
        for (var y = 0; y < h; y++)
        {
            double s = 0;
            var n = 0;
            for (var x = 0; x < w; x++)
            {
                if (counts[(y * w) + x])
                {
                    s += gray[(y * w) + x];
                    n++;
                }
                var (at, up) = (((y + 1) * (w + 1)) + x + 1, (y * (w + 1)) + x + 1);
                (sum[at], number[at]) = (sum[up] + s, number[up] + n);
            }
        }
        var (mean, share) = (new float[gray.Length], new float[gray.Length]);
        Parallel.For(0, h, y =>
        {
            var (y0, y1) = (Math.Max(0, y - radius), Math.Min(h, y + radius + 1));
            for (var x = 0; x < w; x++)
            {
                var (x0, x1) = (Math.Max(0, x - radius), Math.Min(w, x + radius + 1));
                int A = (y0 * (w + 1)) + x0, B = (y0 * (w + 1)) + x1, C = (y1 * (w + 1)) + x0, D = (y1 * (w + 1)) + x1;
                var n = number[D] - number[B] - number[C] + number[A];
                share[(y * w) + x] = (float)n / ((x1 - x0) * (y1 - y0));
                mean[(y * w) + x] = n == 0 ? 0 : (float)((sum[D] - sum[B] - sum[C] + sum[A]) / n);
            }
        });
        return (mean, share);
    }
}

/// <summary>Mancha: su número, cuántos píxeles tiene y la caja que ocupa.</summary>
internal readonly record struct Blob(int Id, int Area, int Left, int Top, int Right, int Bottom);
