namespace GebeCAD.Core.Digitizing;

/// <summary>
/// El borde de un papel por su color (1.1.0). En cada sitio se mira cómo es el papel de al lado y cómo es el suelo de al lado: la sombra de un
/// doblez, un trozo de celo o una punta estrecha se parecen más al papel, y la frontera va por donde la foto cambia de golpe.
/// </summary>
internal static class PaperEdge
{
    /// <summary>Lo más que tira un píxel hacia su lado: ninguno decide solo.</summary>
    private const float Strongest = 8;

    private const float Bond = 6;

    /// <summary>A partir de aquí un color ya no puede ser el del papel, ni en sombra.</summary>
    private const double Stranger = 14;

    /// <summary>
    /// <paramref name="rough"/>: el papel que se ve seguro, quizá mordido. <paramref name="others"/>: otros papeles. <paramref name="unit"/>: cuántos
    /// píxeles son uno de una foto de 1600.
    /// </summary>
    public static bool[] Of((byte[] Blue, byte[] Green, byte[] Red) photo, bool[] rough, bool[] others, int w, int h, double unit)
    {
        var size = w * h;
        float[][] color = [Soft(photo.Blue, w, h), Soft(photo.Green, w, h), Soft(photo.Red, w, h)];
        // Sin mordiscos: lo que queda fuera de aquí es suelo.
        var whole = Pixels.Close(rough, w, h, 14 * unit);
        var core = Pixels.Erode(rough, w, h, 4 * unit);
        var (nearWhole, nearOthers) = (Pixels.Dilate(whole, w, h, 5 * unit), Pixels.Dilate(others, w, h, 8 * unit));
        var floor = new bool[size];
        for (var i = 0; i < size; i++) floor[i] = !nearWhole[i] && !nearOthers[i];
        var (paperReach, floorReach) = ((int)Math.Round(30 * unit), (int)Math.Round(40 * unit));
        var paper = color.Select(c => Pixels.MeanWhere(c, core, w, h, paperReach)).ToArray();
        var ground = color.Select(c => Pixels.MeanWhere(c, floor, w, h, floorReach)).ToArray();
        var light = new float[size];
        var apart = new float[size];
        for (var i = 0; i < size; i++)
        {
            light[i] = (color[0][i] + color[1][i] + color[2][i]) / 3;
            var away = light[i] - ((ground[0].Mean[i] + ground[1].Mean[i] + ground[2].Mean[i]) / 3);
            apart[i] = away * away;
        }
        var grain = Pixels.MeanWhere(apart, floor, w, h, floorReach).Mean;

        // Lo movido que es cada sitio de cerca: la veta de la madera no para; el papel, ni en sombra se mueve.
        var stir = Stir(light, w, h);
        var (paperStir, groundStir) = (Pixels.MeanWhere(stir, core, w, h, paperReach).Mean, Pixels.MeanWhere(stir, floor, w, h, floorReach).Mean);

        var (sure, near) = (Pixels.Erode(rough, w, h, 3 * unit), Pixels.Dilate(whole, w, h, 30 * unit));
        // Junto al borde, lo muy oscuro puede ser un piquete: se decide, no se da por papel.
        var margin = Pixels.Erode(rough, w, h, 16 * unit);
        for (var i = 0; i < size; i++)
            if (sure[i] && !margin[i] && light[i] < 0.6 * (paper[0].Mean[i] + paper[1].Mean[i] + paper[2].Mean[i]) / 3) sure[i] = false;
        var number = new int[size];
        var pixels = new List<int>();
        for (var i = 0; i < size; i++)
        {
            number[i] = -1;
            if (sure[i] || others[i] || !(whole[i] || (near[i] && ground[0].Share[i] > 0)) || paper[0].Share[i] <= 0) continue;
            number[i] = pixels.Count;
            pixels.Add(i);
        }
        var (pull, neighbor, cap) = (new float[pixels.Count], new int[pixels.Count * MinCut.Ways], new float[pixels.Count * MinCut.Ways]);
        (int X, int Y)[] ways = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (-1, 1), (1, -1)];
        Parallel.For(0, pixels.Count, k =>
        {
            var i = pixels[k];
            var (x, y) = (i % w, i / w);
            pull[k] = Math.Clamp(Pull(i), -Strongest, Strongest);
            for (var d = 0; d < MinCut.Ways; d++)
            {
                neighbor[(k * MinCut.Ways) + d] = -1;
                var (u, v) = (x + ways[d].X, y + ways[d].Y);
                if (u < 0 || v < 0 || u >= w || v >= h) continue;
                var j = (v * w) + u;
                double gap = 0;
                for (var c = 0; c < 3; c++) gap += (color[c][i] - color[c][j]) * (color[c][i] - color[c][j]) / 3;
                var bond = (float)(Bond * (d < 4 ? 1 : 0.7071) * Math.Exp(-gap / (2 * 14 * 14)));
                if (number[j] >= 0) (neighbor[(k * MinCut.Ways) + d], cap[(k * MinCut.Ways) + d]) = (number[j], bond);
                else pull[k] += sure[j] ? bond : -bond;
            }
        });
        var solved = new MinCut(pull, neighbor, cap).Solve();
        var result = (bool[])sure.Clone();
        for (var k = 0; k < solved.Length; k++) if (solved[k]) result[pixels[k]] = true;
        return result;

        // Cuánto más se parece a un lado que al otro. El papel puede estar en sombra; el suelo tiene la veta que tenga ahí.
        float Pull(int i)
        {
            var (paperLight, groundLight) = (((paper[0].Mean[i] + paper[1].Mean[i] + paper[2].Mean[i]) / 3) + 1e-3, ((ground[0].Mean[i] + ground[1].Mean[i] + ground[2].Mean[i]) / 3) + 1e-3);
            var (like, spread) = (light[i] / paperLight, Math.Sqrt(Math.Max(36, grain[i])));
            double tintPaper = 0, tintGround = 0;
            for (var c = 0; c < 3; c++)
            {
                tintPaper += Math.Pow(color[c][i] - (paper[c].Mean[i] * like), 2) / 3;
                tintGround += Math.Pow(color[c][i] - (ground[c].Mean[i] * light[i] / groundLight), 2) / 3;
            }
            var asPaper = (tintPaper / 50) + (Math.Pow(like < 1 ? (1 - like) / 0.13 : (like - 1) / 0.10, 2) / 2) + Math.Log(5 * 0.13 * paperLight);
            var asGround = ground[0].Share[i] <= 0 ? double.MaxValue : (tintGround / 50) + (apart[i] / (2 * spread * spread)) + Math.Log(5 * spread);
            var texture = 0.0;
            var (still, busy) = (Math.Max(0.5, paperStir[i]), Math.Max(0.5, groundStir[i]));
            if (busy > 1.8 * still) texture = 3 * Math.Clamp(Math.Log(Math.Max(0.3, stir[i]) / Math.Sqrt(still * busy)) / Math.Log(Math.Sqrt(busy / still)), -1.5, 1.5);
            // Lo que no se parece ni a uno ni a otro (el fondo de un piquete, tinta) tampoco es papel.
            return (float)Math.Clamp(Math.Min(asGround, Stranger) - asPaper - texture, -100, 100);
        }
    }

    /// <summary>
    /// Cuánto cambia la luz de un píxel a otro alrededor de cada sitio. De las ventanas que lo tocan se queda con la más tranquila: así el propio borde
    /// del papel no cuenta.
    /// </summary>
    private static float[] Stir(float[] light, int w, int h)
    {
        var all = new bool[light.Length];
        Array.Fill(all, true);
        var level = Pixels.MeanWhere(light, all, w, h, 2).Mean;
        var change = new float[light.Length];
        for (var i = 0; i < change.Length; i++) change[i] = Math.Abs(light[i] - level[i]);
        var around = Pixels.MeanWhere(change, all, w, h, 2).Mean;
        var least = new float[light.Length];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var low = float.MaxValue;
                for (var dy = -3; dy <= 3; dy += 3)
                    for (var dx = -3; dx <= 3; dx += 3)
                        low = Math.Min(low, around[(Math.Clamp(y + dy, 0, h - 1) * w) + Math.Clamp(x + dx, 0, w - 1)]);
                least[(y * w) + x] = low;
            }
        });
        return least;
    }

    /// <summary>Un poco difuminado, para que el grano de la cámara no cuente.</summary>
    private static float[] Soft(byte[] from, int w, int h)
    {
        const float middle = 0.58f, side = 0.21f;
        var (across, both) = (new float[from.Length], new float[from.Length]);
        Parallel.For(0, h, y =>
        {
            var row = y * w;
            for (var x = 0; x < w; x++) across[row + x] = (from[row + x] * middle) + ((from[row + Math.Max(0, x - 1)] + from[row + Math.Min(w - 1, x + 1)]) * side);
        });
        Parallel.For(0, h, y =>
        {
            var (row, up, down) = (y * w, Math.Max(0, y - 1) * w, Math.Min(h - 1, y + 1) * w);
            for (var x = 0; x < w; x++) both[row + x] = (across[row + x] * middle) + ((across[up + x] + across[down + x]) * side);
        });
        return both;
    }
}
