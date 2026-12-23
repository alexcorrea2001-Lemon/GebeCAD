using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Sigue una raya de lápiz en la foto sabiendo más o menos por dónde va (0.50). La raya de la costura se traza con regla y con plantilla: es más
/// exacta que el borde, que se corta a tijera.
/// </summary>
internal static class PencilTracer
{
    private const double StepMm = 1;
    private const double AcrossMm = 0.2;

    /// <summary>
    /// El camino de la raya, un punto por milímetro, o null si no se ve en casi todo el recorrido. Busca hasta <paramref name="reach"/> mm a cada
    /// lado de <paramref name="guess"/>.
    /// </summary>
    public static IReadOnlyList<Vec2>? Follow(IReadOnlyList<(PhotoImage Photo, PhotoPlane Plane)> views, IReadOnlyList<Vec2> guess, double reach)
    {
        var length = Polyline.Length(guess);
        var n = (int)Math.Round(length / StepMm) + 1;
        if (n < 12) return null;
        var half = (int)Math.Round(reach / AcrossMm);
        var width = (2 * half) + 1;
        var (at, normal) = (new Vec2[n], new Vec2[n]);
        for (var i = 0; i < n; i++)
        {
            at[i] = Polyline.AtDistance(guess, length * i / (n - 1)).Point;
            // La dirección, mirando un poco a cada lado: que un tropiezo de la línea no la tuerza.
            var (a, b) = (Polyline.AtDistance(guess, (length * i / (n - 1)) - 4).Point, Polyline.AtDistance(guess, (length * i / (n - 1)) + 4).Point);
            var t = (b - a).Normalized();
            normal[i] = new Vec2(-t.Y, t.X);
        }

        // Con dos fotos, la media de las dos: un doblez levantado tuerce la raya hacia un lado distinto en cada una.
        var seen = views.Select(v => Trace(Darkness(v.Photo, v.Plane, at, normal, half))).Where(t => t.Weight.Count(w => w > 1.5) >= 0.55 * n).ToArray();
        if (seen.Length == 0) return null;
        var (shift, weight) = seen[0];
        foreach (var (other, trust) in seen.Skip(1))
            for (var i = 0; i < n; i++)
            {
                // Si se separan mucho, en una de las dos se ha ido a otra raya: vale la de la primera.
                if (Math.Abs(other[i] - shift[i]) > 2.5 || weight[i] + trust[i] < 1e-9) continue;
                var (a, b) = (Math.Min(weight[i], 6), Math.Min(trust[i], 6));
                if (a + b > 1e-9) (shift[i], weight[i]) = (((shift[i] * a) + (other[i] * b)) / (a + b), Math.Max(weight[i], trust[i]));
            }

        // Sin el temblor: en cada sitio, la recta que mejor va por lo que hay alrededor; donde no se ve, la que dejan los de al lado.
        shift = Steady(shift, weight);
        return [.. Enumerable.Range(0, n).Select(i => at[i] + (normal[i] * shift[i]))];
    }

    /// <summary>El camino más oscuro de un lado a otro: cuánto se separa de lo esperado en cada sitio (mm) y cuánto se ve ahí.</summary>
    private static (double[] Shift, double[] Weight) Trace(double[,] dark)
    {
        var (n, width) = (dark.GetLength(0), dark.GetLength(1));
        var half = width / 2;
        // El camino más oscuro sin dar saltos. Cuanto más lejos de donde se la espera, menos cuenta: que no se vaya a una raya auxiliar más marcada.
        var best = new double[width];
        var from = new sbyte[n, width];
        for (var i = 0; i < n; i++)
        {
            var next = new double[width];
            for (var k = 0; k < width; k++)
            {
                var (value, way) = (double.MinValue, 0);
                for (var d = -2; d <= 2; d++)
                {
                    if (k + d < 0 || k + d >= width) continue;
                    if (best[k + d] - (1.2 * d * d) is var v && v > value) (value, way) = (v, d);
                }
                var off = (k - half) * AcrossMm;
                next[k] = value + Math.Min(dark[i, k], 16) - (0.55 * off * off);
                from[i, k] = (sbyte)way;
            }
            best = next;
        }
        var chosen = new int[n];
        var here = Array.IndexOf(best, best.Max());
        for (var i = n - 1; i >= 0; i--)
        {
            chosen[i] = here;
            here += from[i, here];
        }

        // En cada sitio, el centro de la raya y cuánto se ve.
        var (shift, weight) = (new double[n], new double[n]);
        for (var i = 0; i < n; i++)
        {
            double sum = 0, total = 0;
            for (var k = Math.Max(0, chosen[i] - 3); k <= Math.Min(width - 1, chosen[i] + 3); k++) (sum, total) = (sum + (dark[i, k] * k), total + dark[i, k]);
            shift[i] = ((total > 0 ? sum / total : chosen[i]) - half) * AcrossMm;
            weight[i] = Math.Max(0, dark[i, chosen[i]] - 2.5);
        }
        return (shift, weight);
    }

    /// <summary>Cuánto más oscuro que el papel de sus dos lados es cada sitio, mirando un trocito a lo largo: así las rayas que cruzan no cuentan.</summary>
    private static double[,] Darkness(PhotoImage photo, PhotoPlane plane, Vec2[] at, Vec2[] normal, int half)
    {
        const int air = 9; // 1,8 mm
        var (n, width) = (at.Length, (2 * half) + 1);
        var light = new double[n, width + (2 * air)];
        for (var i = 0; i < n; i++)
            for (var k = 0; k < width + (2 * air); k++)
            {
                var p = photo.FromOriginal(plane.ToPixel(at[i] + (normal[i] * ((k - half - air) * AcrossMm))));
                light[i, k] = photo.At(p.X, p.Y);
            }
        var single = new double[n, width];
        for (var i = 0; i < n; i++)
            for (var k = 0; k < width; k++)
            {
                var c = k + air;
                var here = (light[i, c - 1] + light[i, c] + light[i, c + 1]) / 3;
                var (one, other) = ((light[i, c - 9] + light[i, c - 8] + light[i, c - 7] + light[i, c - 6]) / 4, (light[i, c + 6] + light[i, c + 7] + light[i, c + 8] + light[i, c + 9]) / 4);
                single[i, k] = Math.Clamp(Math.Min(one, other) - here, 0, 40);
            }
        // A lo largo se queda la mediana de cinco: un trazo que cruza solo oscurece uno o dos.
        var dark = new double[n, width];
        Span<double> five = stackalloc double[5];
        for (var i = 0; i < n; i++)
            for (var k = 0; k < width; k++)
            {
                for (var d = -2; d <= 2; d++) five[d + 2] = single[Math.Clamp(i + d, 0, n - 1), k];
                five.Sort();
                dark[i, k] = five[2];
            }
        return dark;
    }

    private static double[] Steady(double[] values, double[] weights)
    {
        const double sigma = 3.5;
        const int reach = 11;
        var n = values.Length;
        var trust = (double[])weights.Clone();
        var result = new double[n];
        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < n; i++)
            {
                double w = 0, t1 = 0, t2 = 0, v = 0, tv = 0;
                for (var span = reach; ; span *= 2)
                {
                    for (var d = -span; d <= span; d++)
                    {
                        if (i + d < 0 || i + d >= n) continue;
                        var g = Math.Exp(-0.5 * d * d / (sigma * sigma * span * span / (reach * reach))) * trust[i + d];
                        (w, t1, t2, v, tv) = (w + g, t1 + (g * d), t2 + (g * d * d), v + (g * values[i + d]), tv + (g * d * values[i + d]));
                    }
                    if (w > 6 || span > n) break;
                    (w, t1, t2, v, tv) = (0, 0, 0, 0, 0);
                }
                // Donde la raya no se ve por un lado, mejor seguir igual que inventar una pendiente.
                t2 += 40;
                var det = (w * t2) - (t1 * t1);
                result[i] = w < 1e-9 ? values[i] : det < 1e-6 * w * w ? v / w : ((v * t2) - (tv * t1)) / det;
            }
            for (var i = 0; i < n; i++) trust[i] = weights[i] / (1 + Math.Pow((values[i] - result[i]) / 0.6, 2));
        }
        return result;
    }
}
