using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Papel encontrado en la foto. <c>Outline</c>: su borde cerrado, en píxeles de la foto original (Y hacia abajo). <c>CutOff</c>: se sale de la foto.</summary>
public sealed record PaperOutline(IReadOnlyList<Vec2> Outline, bool CutOff)
{
    /// <summary>Piquetes cortados en el borde (1.1.0): dónde está la boca de cada uno, en los mismos píxeles.</summary>
    public IReadOnlyList<Vec2> Notches { get; init; } = [];

    /// <summary>Rayas de lápiz que llegan hasta el borde y siguen por dentro: no son cortes, pero pueden marcar un piquete.</summary>
    public IReadOnlyList<Vec2> Strokes { get; init; } = [];
}

/// <summary>
/// Busca los papeles de una foto hecha encima de una mesa o del suelo (0.50). El papel es claro y liso; la veta del suelo, los reflejos
/// y las juntas de las tablas, no. El borde se afina después hasta la fracción de píxel.
/// </summary>
public static class PaperFinder
{
    /// <summary>Un papel ocupa al menos esta parte de la foto.</summary>
    private const double SmallestShare = 0.004;

    /// <summary>Los papeles de la foto, de mayor a menor. Se buscan una vez: cambiar el folio o la medida no obliga a repetirlo.</summary>
    public static IReadOnlyList<PaperOutline> Find(PhotoImage photo) => photo.Papers ??= Search(photo);

    private static IReadOnlyList<PaperOutline> Search(PhotoImage photo)
    {
        var (w, h, gray) = (photo.Width, photo.Height, photo.Gray);
        // Claro y liso en una ventana de 11. Las rayas de lápiz ocupan menos de un tercio y no cuentan.
        var (low, high) = Pixels.Percentiles(gray, w, h, 5, 0.32, 0.88);
        var around = Brightest(low, w, h);
        var sure = new bool[gray.Length];
        for (var i = 0; i < sure.Length; i++) sure[i] = high[i] - low[i] <= 9 && low[i] > 95 && low[i] > 0.70 * around[i];
        sure = Pixels.Close(Pixels.Open(sure, w, h, 6), w, h, 4);
        var (map, blobs) = Pixels.Split(sure, w, h, (int)(SmallestShare * gray.Length));
        if (blobs.Count == 0) return [];

        var narrow = Pixels.Percentiles(gray, w, h, 2, 0.32, 0.5).Low;
        var (calmLow, calmHigh) = Pixels.Percentiles(gray, w, h, 3, 0.32, 0.88);
        var found = new List<PaperOutline>();
        var unit = Math.Max(w, h) / 1600.0;
        foreach (var blob in blobs.Take(40))
        {
            var air = (int)Math.Ceiling(60 * unit);
            var (x0, y0) = (Math.Max(0, blob.Left - air), Math.Max(0, blob.Top - air));
            var (cw, ch) = (Math.Min(w, blob.Right + air + 1) - x0, Math.Min(h, blob.Bottom + air + 1) - y0);
            T[] Crop<T>(Func<int, T> of)
            {
                var part = new T[cw * ch];
                for (var y = 0; y < ch; y++)
                    for (var x = 0; x < cw; x++) part[(y * cw) + x] = of(((y + y0) * w) + x + x0);
                return part;
            }
            var mine = Pixels.Filled(Crop(i => map[i] == blob.Id), cw, ch);
            var others = Crop(i => map[i] != 0 && map[i] != blob.Id);
            var part = Crop(i => gray[i]);

            // Segundo repaso junto al borde: lo que es del color del papel que tiene al lado también es papel, si es liso (un reflejo no lo es).
            var core = Pixels.Erode(mine, cw, ch, 4);
            var (paper, share) = Pixels.MeanWhere(part, core, cw, ch, 30);
            var near = Pixels.Dilate(mine, cw, ch, 20);
            var touch = Pixels.Dilate(mine, cw, ch, 3);
            var (local, a, b) = (Crop(i => narrow[i]), Crop(i => calmLow[i]), Crop(i => calmHigh[i]));
            var all = new bool[part.Length];
            for (var i = 0; i < all.Length; i++)
                all[i] = core[i] || (near[i] && !others[i] && share[i] > 0.01 && (touch[i] || b[i] - a[i] <= 20) && local[i] > paper[i] - Math.Max(16, 0.11 * paper[i]));
            all = Pixels.Open(Pixels.Close(all, cw, ch, 4), cw, ch, 7);
            var (parts, pieces) = Pixels.Split(all, cw, ch, 1);
            if (pieces.Count == 0) continue;
            all = Pixels.Filled(Array.ConvertAll(parts, p => p == pieces[0].Id), cw, ch);

            // Lo que falta por una sombra, un celo o una punta estrecha (1.1.0): se reparte lo dudoso por el color del papel y del suelo de ahí.
            all = PaperEdge.Of((Crop(i => photo.Color.Blue[i]), Crop(i => photo.Color.Green[i]), Crop(i => photo.Color.Red[i])), all, others, cw, ch, unit);
            (parts, pieces) = Pixels.Split(all, cw, ch, 1);
            all = Pixels.Filled(Array.ConvertAll(parts, p => p == pieces[0].Id), cw, ch);
            var (notches, strokes, blind) = Notches(all, part, cw, ch, unit);
            var ring = Trace(all, cw, ch);
            if (ring.Count < 40) continue;
            Vec2[] outline = [.. ring.Select(p => new Vec2(p.X + x0, p.Y + y0))];
            var cut = outline.Count(p => p.X < 3 || p.Y < 3 || p.X > w - 4 || p.Y > h - 4) > 12;
            // Una mancha de luz del suelo no acaba de golpe (1.1.0).
            if (Crisp(photo, outline, unit) < 0.6) continue;
            outline = Refine(photo, outline, p => blind[(Math.Clamp((int)Math.Round(p.Y) - y0, 0, ch - 1) * cw) + Math.Clamp((int)Math.Round(p.X) - x0, 0, cw - 1)]);
            found.Add(new PaperOutline([.. outline.Select(photo.ToOriginal)], cut) { Notches = [.. notches.Select(p => photo.ToOriginal(p + new Vec2(x0, y0)))], Strokes = [.. strokes.Select(p => photo.ToOriginal(p + new Vec2(x0, y0)))] });
        }
        return found;
    }

    /// <summary>La parte del borde marcada de golpe, sin contar lo que toca el canto de la foto. En un papel, casi todo; en una mancha de luz del suelo, poco.</summary>
    private static double Crisp(PhotoImage photo, Vec2[] ring, double unit)
    {
        var n = ring.Length;
        var (sharp, all) = (0, 0);
        var reach = 2.5 * unit;
        for (var i = 0; i < n; i += 2)
        {
            var (t, p) = ((ring[(i + 4) % n] - ring[(i + n - 4) % n]).Normalized(), ring[i]);
            if (p.X < 6 || p.Y < 6 || p.X > photo.Width - 7 || p.Y > photo.Height - 7) continue;
            var normal = new Vec2(t.Y, -t.X) * reach;
            all++;
            // Media de un trocito a lo largo del borde: la veta no cuenta como cambio.
            var gap = 0.0;
            for (var k = -4; k <= 4; k++) gap += photo.At(p.X + normal.X + (t.X * k), p.Y + normal.Y + (t.Y * k)) - photo.At(p.X - normal.X + (t.X * k), p.Y - normal.Y + (t.Y * k));
            if (Math.Abs(gap) / 9 > 14) sharp++;
        }
        return all == 0 ? 0 : (double)sharp / all;
    }

    /// <summary>
    /// Los piquetes: cortes estrechos que entran en el papel. Se tapan en la mancha, para que el borde pase recto por encima, y se devuelve la
    /// boca de cada uno y dónde no hay que fiarse de la luz al afinar el borde.
    /// </summary>
    private static (List<Vec2> Mouths, List<Vec2> Strokes, bool[] Blind) Notches(bool[] paper, byte[] gray, int w, int h, double unit)
    {
        var closed = Pixels.Close(paper, w, h, 4 * unit);
        var gaps = new bool[paper.Length];
        for (var i = 0; i < gaps.Length; i++) gaps[i] = closed[i] && !paper[i];
        var (map, blobs) = Pixels.Split(gaps, w, h, 4);
        var outside = Pixels.Reach(closed, w, h);
        var (mouths, strokes) = (new List<Vec2>(), new List<Vec2>());
        var filled = new bool[paper.Length];
        foreach (var blob in blobs)
        {
            var (deep, mouth, count, tip) = (0.0, Vec2.Zero, 0, Vec2.Zero);
            var inside = new List<int>();
            for (var y = blob.Top; y <= blob.Bottom; y++)
                for (var x = blob.Left; x <= blob.Right; x++)
                {
                    var i = (y * w) + x;
                    if (map[i] != blob.Id) continue;
                    inside.Add(i);
                    var d = Math.Sqrt(outside[i]);
                    if (d > deep) (deep, tip) = (d, new Vec2(x, y));
                    if (d >= 1.5) continue;
                    mouth += new Vec2(x, y);
                    count++;
                }
            // Un rincón o el temblor de la tijera entran poco.
            if (count == 0 || deep < 4 * unit) continue;
            mouth *= 1.0 / count;
            foreach (var i in inside) filled[i] = paper[i] = true;
            (GoesOn(mouth, tip) ? strokes : mouths).Add(mouth);
        }
        return (mouths, strokes, Pixels.Dilate(filled, w, h, 3 * unit));

        // Una raya de lápiz que llega al borde y sigue igual por dentro no es un corte.
        bool GoesOn(Vec2 from, Vec2 to)
        {
            var way = (to - from).Normalized();
            var side = new Vec2(-way.Y, way.X);
            double Light(Vec2 p) => gray[(Math.Clamp((int)Math.Round(p.Y), 0, h - 1) * w) + Math.Clamp((int)Math.Round(p.X), 0, w - 1)];
            double White(Vec2 p) => Math.Min(Light(p + (side * (6 * unit))), Light(p - (side * (6 * unit))));
            double Dark(Vec2 p) => White(p) - Enumerable.Range(-2, 5).Min(k => Light(p + (side * k)));
            var cut = Enumerable.Range(1, 5).Select(k => Dark(from + ((to - from) * (k / 6.0)))).Order().ElementAt(2);
            // Un corte se ve mucho más oscuro que un lápiz.
            return cut < 0.46 * White(to) && Enumerable.Range(3, 10).Count(k => Dark(to + (way * (k * unit))) > 0.5 * cut) >= 5;
        }
    }

    /// <summary>El blanco de alrededor de cada sitio: con él se sabe si algo es claro, haya luz o sombra.</summary>
    private static byte[] Brightest(byte[] low, int w, int h)
    {
        const int step = 8;
        var (sw, sh) = ((w + step - 1) / step, (h + step - 1) / step);
        var small = new double[sw * sh];
        for (var y = 0; y < sh; y++)
            for (var x = 0; x < sw; x++)
            {
                var (sum, n) = (0, 0);
                for (var j = y * step; j < Math.Min(h, (y + 1) * step); j += 2)
                    for (var i = x * step; i < Math.Min(w, (x + 1) * step); i += 2, n++) sum += low[(j * w) + i];
                small[(y * sw) + x] = (double)sum / n;
            }
        double[] Window(double[] from, int radius, Func<IEnumerable<double>, double> pick, bool across)
        {
            var to = new double[from.Length];
            for (var y = 0; y < sh; y++)
                for (var x = 0; x < sw; x++)
                {
                    var (at, count) = across ? (x, sw) : (y, sh);
                    var (yy, xx) = (y, x);
                    to[(y * sw) + x] = pick(Enumerable.Range(Math.Max(0, at - radius), Math.Min(count - 1, at + radius) - Math.Max(0, at - radius) + 1).Select(k => across ? from[(yy * sw) + k] : from[(k * sw) + xx]));
                }
            return to;
        }
        double[] Both(double[] from, int radius, Func<IEnumerable<double>, double> pick) => Window(Window(from, radius, pick, true), radius, pick, false);
        small = Both(Both(Both(small, 2, Enumerable.Min), 13, Enumerable.Max), 7, Enumerable.Average);
        var full = new byte[w * h];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++) full[(y * w) + x] = (byte)Math.Clamp(small[(y / step * sw) + (x / step)], 0, 255);
        });
        return full;
    }

    /// <summary>Recorre el borde de la mancha por fuera de sus píxeles, dejándola a la derecha.</summary>
    private static List<Vec2> Trace(bool[] mask, int w, int h)
    {
        bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && mask[(y * w) + x];
        var start = Array.IndexOf(mask, true);
        if (start < 0) return [];
        var (x, y) = (start % w, start / w);
        var (sx, sy) = (x, y);
        // Se anda por las esquinas de los píxeles: hacia el este al principio, con la mancha debajo.
        var (dx, dy) = (1, 0);
        var ring = new List<Vec2>();
        do
        {
            ring.Add(new Vec2(x - 0.5 + (dx * 0.5), y - 0.5 + (dy * 0.5)));
            (x, y) = (x + dx, y + dy);
            // Píxeles que quedan delante: a la izquierda y a la derecha de por donde se va.
            var (left, right) = (In(x + ((dx + dy - 1) / 2), y + ((dy - dx - 1) / 2)), In(x + ((dx - dy - 1) / 2), y + ((dy + dx - 1) / 2)));
            if (left) (dx, dy) = (dy, -dx);
            else if (!right) (dx, dy) = (-dy, dx);
        }
        while ((x != sx || y != sy || dx != 1 || dy != 0) && ring.Count < mask.Length);
        return ring;
    }

    /// <summary>
    /// Lleva cada punto del borde al sitio exacto donde el papel pasa a suelo. Se mira un poco a cada lado y se elige el camino que mejor deja
    /// lo claro dentro y lo oscuro fuera sin dar saltos.
    /// </summary>
    private static Vec2[] Refine(PhotoImage photo, IReadOnlyList<Vec2> traced, Func<Vec2, bool> blindAt)
    {
        const int reach = 14;       // medios píxeles a cada lado
        const int offsets = (2 * reach) + 1;
        var ring = Smooth(Even(traced, 1), 2);
        var n = ring.Length;
        var normals = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var t = (ring[(i + 4) % n] - ring[(i + n - 4) % n]).Normalized();
            normals[i] = new Vec2(t.Y, -t.X);
        }
        // En la imagen la Y va hacia abajo: con la mancha a la derecha, la normal así puesta sale hacia fuera.
        if (Polygon.SignedArea(ring) < 0) for (var i = 0; i < n; i++) normals[i] *= -1;

        // Encima de un piquete la luz no dice nada: el borde sigue como venía.
        var blind = Array.ConvertAll(ring, p => blindAt(p));
        var light = new double[n, offsets];
        var (inside, outside) = (new double[n], new double[n]);
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < offsets; k++)
            {
                var p = ring[i] + (normals[i] * ((k - reach) * 0.5));
                light[i, k] = photo.At(p.X, p.Y);
            }
            for (var k = 0; k < 6; k++) inside[i] += light[i, k] / 6;
            for (var k = offsets - 8; k < offsets; k++) outside[i] += light[i, k] / 8;
        }
        (inside, outside) = (Median(inside, 9), Median(outside, 12));

        // Lo que cuesta poner el borde en cada sitio: lo oscuro que deja dentro y lo claro que deja fuera.
        var cost = new double[n, offsets];
        for (var i = 0; i < n; i++)
        {
            if (blind[i]) continue;
            var drop = Math.Max(30, inside[i] - outside[i]);
            var dark = new double[offsets];
            for (var k = 0; k < offsets; k++) dark[k] = Math.Clamp((inside[i] - light[i, k]) / drop, 0, 1);
            var (before, after) = (0.0, dark.Sum(d => 1 - d));
            for (var k = 0; k < offsets; k++)
            {
                after -= 1 - dark[k];
                cost[i, k] = before + after + (0.5 * Math.Abs((2 * dark[k]) - 1) * 0.5);
                before += dark[k];
            }
        }
        var lap = Math.Min(60, n / 2);
        var steps = n + (2 * lap);
        var best = new double[offsets];
        var from = new sbyte[steps, offsets];
        for (var s = 0; s < steps; s++)
        {
            var i = s % n;
            var next = new double[offsets];
            for (var k = 0; k < offsets; k++)
            {
                var (value, way) = (best[k], 0);
                if (k > 0 && best[k - 1] + 0.7 < value) (value, way) = (best[k - 1] + 0.7, -1);
                if (k < offsets - 1 && best[k + 1] + 0.7 < value) (value, way) = (best[k + 1] + 0.7, 1);
                next[k] = value + cost[i, k];
                from[s, k] = (sbyte)way;
            }
            best = next;
        }
        var at = Array.IndexOf(best, best.Min());
        var shift = new double[n];
        for (var s = steps - 1; s >= lap; s--)
        {
            if (s < n + lap) shift[s % n] = (at - reach) * 0.5;
            at += from[s, at];
        }
        // Entre los dos medios píxeles, donde la luz va justo por la mitad.
        for (var i = 0; i < n; i++)
        {
            if (blind[i]) continue;
            var half = (inside[i] + outside[i]) / 2;
            var k0 = (int)Math.Round(shift[i] * 2) + reach;
            for (var d = 0; d <= 3; d++)
            {
                var done = false;
                foreach (var k in new[] { k0 + d, k0 - d - 1 })
                    if (k >= 0 && k + 1 < offsets && light[i, k] >= half && light[i, k + 1] < half)
                    {
                        shift[i] = (k - reach + ((light[i, k] - half) / (light[i, k] - light[i, k + 1]))) * 0.5;
                        done = true;
                        break;
                    }
                if (done) break;
            }
        }
        for (var i = 0; i < n; i++)
        {
            if (!blind[i] || blind[(i + n - 1) % n]) continue;
            var end = 1;
            while (end < n && blind[(i + end) % n]) end++;
            var (before, after) = (shift[(i + n - 1) % n], shift[(i + end) % n]);
            for (var k = 0; k < end; k++) shift[(i + k) % n] = before + ((after - before) * (k + 1) / (end + 1));
        }
        shift = Mean(Median(shift, 3), 2);
        return [.. Enumerable.Range(0, n).Select(i => ring[i] + (normals[i] * shift[i]))];
    }

    /// <summary>Puntos seguidos por el contorno cerrado, cada <paramref name="step"/>.</summary>
    internal static Vec2[] Even(IReadOnlyList<Vec2> ring, double step)
    {
        var length = Polygon.Perimeter(ring);
        var n = Math.Max(8, (int)Math.Round(length / step));
        var gap = length / n;
        var result = new Vec2[n];
        var (walked, k) = (0.0, 0);
        for (var i = 0; i < ring.Count && k < n; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
            var d = a.DistanceTo(b);
            while (k < n && k * gap <= walked + d + 1e-9)
            {
                result[k] = d < 1e-12 ? a : a + ((b - a) * Math.Clamp(((k * gap) - walked) / d, 0, 1));
                k++;
            }
            walked += d;
        }
        for (; k < n; k++) result[k] = ring[0];
        return result;
    }

    private static Vec2[] Smooth(Vec2[] ring, int radius)
    {
        var n = ring.Length;
        var result = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var (sum, weight) = (Vec2.Zero, 0.0);
            for (var k = -radius * 2; k <= radius * 2; k++)
            {
                var g = Math.Exp(-0.5 * k * k / ((double)radius * radius));
                sum += ring[(i + k + n) % n] * g;
                weight += g;
            }
            result[i] = sum * (1 / weight);
        }
        return result;
    }

    private static double[] Median(double[] values, int radius)
    {
        var n = values.Length;
        var window = new double[(2 * radius) + 1];
        var result = new double[n];
        for (var i = 0; i < n; i++)
        {
            for (var k = -radius; k <= radius; k++) window[k + radius] = values[(((i + k) % n) + n) % n];
            Array.Sort(window);
            result[i] = window[radius];
        }
        return result;
    }

    private static double[] Mean(double[] values, int radius)
    {
        var n = values.Length;
        var result = new double[n];
        for (var i = 0; i < n; i++)
        {
            for (var k = -radius; k <= radius; k++) result[i] += values[(((i + k) % n) + n) % n];
            result[i] /= (2 * radius) + 1;
        }
        return result;
    }
}
