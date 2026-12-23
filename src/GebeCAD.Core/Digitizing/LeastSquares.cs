namespace GebeCAD.Core.Digitizing;

/// <summary>Ajuste por mínimos cuadrados (Levenberg-Marquardt) con pocas incógnitas: el que coloca la cámara.</summary>
internal static class LeastSquares
{
    /// <summary>La solución y la suma de los cuadrados que quedan.</summary>
    public static (double[] X, double Cost) Solve(double[] start, Func<double[], double[]> residuals, int rounds = 40)
    {
        var x = (double[])start.Clone();
        var r = residuals(x);
        var cost = r.Sum(v => v * v);
        var (n, damping) = (x.Length, 1e-3);
        for (var round = 0; round < rounds; round++)
        {
            var jacobian = new double[n][];
            for (var j = 0; j < n; j++)
            {
                var step = 1e-6 * Math.Max(1, Math.Abs(x[j]));
                var moved = (double[])x.Clone();
                moved[j] += step;
                var up = residuals(moved);
                moved[j] = x[j] - step;
                var down = residuals(moved);
                jacobian[j] = [.. up.Zip(down, (a, b) => (a - b) / (2 * step))];
            }
            var normal = new double[n, n];
            var right = new double[n];
            for (var i = 0; i < n; i++)
            {
                for (var j = i; j < n; j++) normal[i, j] = normal[j, i] = Dot(jacobian[i], jacobian[j]);
                right[i] = -Dot(jacobian[i], r);
            }
            var (improved, small) = (false, false);
            for (var attempt = 0; attempt < 12 && !improved; attempt++)
            {
                var damped = (double[,])normal.Clone();
                for (var i = 0; i < n; i++) damped[i, i] += (damping * normal[i, i]) + 1e-12;
                var step = Linear(damped, right);
                var trial = x.Zip(step, (a, b) => a + b).ToArray();
                var next = residuals(trial);
                var value = next.Sum(v => v * v);
                if (double.IsFinite(value) && value <= cost)
                {
                    small = cost - value < 1e-10 * (1 + cost);
                    (x, r, cost, improved) = (trial, next, value, true);
                    damping = Math.Max(1e-10, damping / 5);
                }
                else damping *= 6;
            }
            if (!improved || small) break;
        }
        return (x, cost);
    }

    private static double Dot(double[] a, double[] b)
    {
        var s = 0.0;
        for (var i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    /// <summary>Sistema de ecuaciones por Gauss con pivote.</summary>
    public static double[] Linear(double[,] a, double[] b)
    {
        var n = b.Length;
        var y = (double[])b.Clone();
        for (var k = 0; k < n; k++)
        {
            var p = k;
            for (var i = k + 1; i < n; i++) if (Math.Abs(a[i, k]) > Math.Abs(a[p, k])) p = i;
            if (Math.Abs(a[p, k]) < 1e-300) continue;
            if (p != k)
            {
                for (var j = 0; j < n; j++) (a[k, j], a[p, j]) = (a[p, j], a[k, j]);
                (y[k], y[p]) = (y[p], y[k]);
            }
            for (var i = k + 1; i < n; i++)
            {
                var f = a[i, k] / a[k, k];
                if (f == 0) continue;
                for (var j = k; j < n; j++) a[i, j] -= f * a[k, j];
                y[i] -= f * y[k];
            }
        }
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = i + 1; j < n; j++) y[i] -= a[i, j] * y[j];
            y[i] = Math.Abs(a[i, i]) < 1e-300 ? 0 : y[i] / a[i, i];
        }
        return y;
    }
}
