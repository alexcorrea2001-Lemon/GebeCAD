using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// El folio visto por la cámara: con sus cuatro esquinas se sabe desde dónde se hizo la foto. La cámara es un agujero en el centro de la
/// foto (la deformación de la lente de un móvil no se nota). Aquí la Y va hacia abajo, como en la foto.
/// </summary>
internal static class SheetView
{
    /// <summary>Lo que baila una esquina bien encontrada (píxeles de la foto reducida).</summary>
    public const double CornerNoise = 0.7;

    /// <summary>Esquinas del folio en mm, en el mismo orden que en la foto (el primer lado es el largo).</summary>
    public static Vec2[] Corners(PaperSize size) => [new(0, 0), new(size.LongMm, 0), new(size.LongMm, size.ShortMm), new(0, size.ShortMm)];

    /// <summary>De mm del suelo a píxeles centrados, para esa cámara: focal, giro (3) y sitio (3).</summary>
    public static double[] Projection(double focal, ReadOnlySpan<double> pose)
    {
        var (a, b) = Turned(pose[0], pose[1], pose[2]);
        return [focal * a.X, focal * b.X, focal * pose[3], focal * a.Y, focal * b.Y, focal * pose[4], a.Z, b.Z, pose[5]];
    }

    /// <summary>Hacia dónde miran los ejes X e Y del suelo tras girar (Rodrigues).</summary>
    private static ((double X, double Y, double Z) A, (double X, double Y, double Z) B) Turned(double x, double y, double z)
    {
        var angle = Math.Sqrt((x * x) + (y * y) + (z * z));
        if (angle < 1e-12) return ((1, 0, 0), (0, 1, 0));
        var (kx, ky, kz) = (x / angle, y / angle, z / angle);
        var (c, s) = (Math.Cos(angle), Math.Sin(angle));
        var d = 1 - c;
        return ((c + (kx * kx * d), (ky * kx * d) + (kz * s), (kz * kx * d) - (ky * s)), ((kx * ky * d) - (kz * s), c + (ky * ky * d), (kz * ky * d) + (kx * s)));
    }

    /// <summary>La cámara que mejor pone las esquinas del folio donde se ven. Devuelve [ln focal, giro, sitio] y lo que no casa.</summary>
    public static (double[] X, double Cost) Solve(IReadOnlyList<Vec2> centered, IReadOnlyList<Vec2> sheet, CameraGuess guess, double side)
    {
        var known = Math.Log(guess.Ratio * side);
        var best = (X: Array.Empty<double>(), Cost: double.MaxValue);
        // Desde arriba y un poco tumbada hacia cada lado: así no se queda en la solución que mira al revés.
        var turn = Math.Atan2(centered[1].Y - centered[0].Y, centered[1].X - centered[0].X);
        var scale = sheet[0].DistanceTo(sheet[1]) / centered[0].DistanceTo(centered[1]);
        foreach (var (tx, ty) in new[] { (0.0, 0.0), (0.35, 0), (-0.35, 0), (0, 0.35), (0, -0.35) })
        {
            var (rx, ry, rz) = Compose(tx, ty, turn);
            var middle = (sheet[0] + sheet[2]) * 0.5;
            var z = Math.Exp(known) * scale;
            var (a, b) = Turned(rx, ry, rz);
            var seen = (centered[0] + centered[2]) * 0.5;
            double[] start = [known, rx, ry, rz, (seen.X * scale) - (a.X * middle.X) - (b.X * middle.Y), (seen.Y * scale) - (a.Y * middle.X) - (b.Y * middle.Y), z - (a.Z * middle.X) - (b.Z * middle.Y)];
            var got = LeastSquares.Solve(start, x => Residuals(x, centered, sheet, known, guess.Spread));
            if (got.X[6] > 0 && got.Cost < best.Cost) best = got;
        }
        return best;
    }

    private static double[] Residuals(double[] x, IReadOnlyList<Vec2> centered, IReadOnlyList<Vec2> sheet, double known, double spread)
    {
        var m = Projection(Math.Exp(x[0]), x.AsSpan(1, 6));
        var r = new double[9];
        for (var i = 0; i < 4; i++)
        {
            var d = PhotoPlane.Apply(m, sheet[i]) - centered[i];
            (r[2 * i], r[(2 * i) + 1]) = (d.X / CornerNoise, d.Y / CornerNoise);
        }
        r[8] = (x[0] - known) / spread;
        return r;
    }

    /// <summary>Giro en el plano y luego tumbada, como un solo giro.</summary>
    private static (double X, double Y, double Z) Compose(double tx, double ty, double turn)
    {
        // Con cuaterniones: q = tumbada · giro.
        var (ch, sh) = (Math.Cos(turn / 2), Math.Sin(turn / 2));
        var tilt = Math.Sqrt((tx * tx) + (ty * ty));
        var (ct, st) = (Math.Cos(tilt / 2), tilt < 1e-12 ? 0 : Math.Sin(tilt / 2) / tilt);
        var (ax, ay) = (tx * st, ty * st);
        var (w, x, y, z) = (ct * ch, (ax * ch) + (ay * sh), (ay * ch) - (ax * sh), ct * sh);
        var v = Math.Sqrt((x * x) + (y * y) + (z * z));
        if (v < 1e-12) return (0, 0, 0);
        var k = 2 * Math.Atan2(v, w) / v;
        return (x * k, y * k, z * k);
    }

    /// <summary>
    /// Las cuatro esquinas de un papel si tiene cuatro lados rectos (null si no). Cada una sale de cruzar sus dos lados, sin contar la punta.
    /// En el sentido del reloj visto en la foto.
    /// </summary>
    public static Vec2[]? Quad(IReadOnlyList<Vec2> outline)
    {
        var ring = PaperFinder.Even(outline, 1);
        var n = ring.Length;
        var length = (double)n;
        // Las dos puntas más alejadas y, a cada lado, la que más se separa.
        var center = Polygon.Centroid(ring);
        var a = Farthest(center);
        var c = Farthest(ring[a]);
        int Farthest(Vec2 from) => Enumerable.Range(0, n).MaxBy(i => ring[i].DistanceTo(from));
        int Between(int from, int to)
        {
            var count = (to - from + n) % n;
            var d = (ring[to] - ring[from]).Normalized();
            return (from + Enumerable.Range(0, count).MaxBy(k => Math.Abs(d.Cross(ring[(from + k) % n] - ring[from])))) % n;
        }
        int[] tips = [a, Between(a, c), c, Between(c, a)];
        if (tips.Distinct().Count() != 4) return null;
        (Vec2 At, Vec2 Way) Side(int from, int to, bool first)
        {
            var count = (to - from + n) % n;
            var (s, e) = first ? (0.04, 0.45) : (0.55, 0.96);
            return FitLine([.. Enumerable.Range((int)(count * s), Math.Max(2, (int)(count * (e - s)))).Select(k => ring[(from + k) % n])]);
        }
        var result = new Vec2[4];
        for (var i = 0; i < 4; i++)
        {
            if ((tips[(i + 1) % 4] - tips[i] + n) % n < length * 0.05) return null;
            var (p, u) = Side(tips[(i + 3) % 4], tips[i], false);
            var (q, v) = Side(tips[i], tips[(i + 1) % 4], true);
            var cross = u.Cross(v);
            if (Math.Abs(cross) < 0.3) return null;
            result[i] = p + (u * ((q - p).Cross(v) / cross));
            if (result[i].DistanceTo(ring[tips[i]]) > 0.03 * length) return null;
        }
        // Que el papel sea eso y nada más: ni entrantes ni lados curvos. Un trozo de borde comido por un reflejo se perdona.
        Vec2[] closed = [.. result, result[0]];
        var away = ring.Select(p => Polyline.Closest(closed, p).Distance).Order().ToArray();
        if (away[(int)(n * 0.85)] > 0.003 * length) return null;
        return Polygon.SignedArea(result) < 0 ? [result[0], result[3], result[2], result[1]] : result;
    }

    /// <summary>Recta que mejor pasa por esos puntos, sin hacer caso a los que se salen.</summary>
    internal static (Vec2 At, Vec2 Way) FitLine(IReadOnlyList<Vec2> points)
    {
        var weights = Enumerable.Repeat(1.0, points.Count).ToArray();
        var (at, way) = (points[0], (points[^1] - points[0]).Normalized());
        for (var round = 0; round < 6; round++)
        {
            var total = weights.Sum();
            at = points.Zip(weights, (p, w) => p * w).Aggregate(Vec2.Zero, (s, p) => s + p) * (1 / total);
            double xx = 0, xy = 0, yy = 0;
            for (var i = 0; i < points.Count; i++)
            {
                var d = points[i] - at;
                (xx, xy, yy) = (xx + (weights[i] * d.X * d.X), xy + (weights[i] * d.X * d.Y), yy + (weights[i] * d.Y * d.Y));
            }
            var angle = 0.5 * Math.Atan2(2 * xy, xx - yy);
            var u = new Vec2(Math.Cos(angle), Math.Sin(angle));
            way = u.Dot(points[^1] - points[0]) < 0 ? u * -1 : u;
            var gaps = points.Select(p => Math.Abs(way.Cross(p - at))).ToArray();
            var typical = Math.Max(0.05, gaps.Order().ElementAt(gaps.Length / 2) * 1.5);
            for (var i = 0; i < weights.Length; i++) weights[i] = 1 / (1 + Math.Pow(gaps[i] / (2 * typical), 2));
        }
        return (at, way);
    }
}
