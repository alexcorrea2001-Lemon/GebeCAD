using System.Globalization;

namespace GebeCAD.Core.View;

/// <summary>Raya de la regla: dónde va (píxeles), cómo es de larga (0 corta, 1 mediana, 2 la del número) y su número, si lo lleva.</summary>
public readonly record struct RulerTick(double Px, int Level, string? Label);

/// <summary>Regla en los bordes del dibujo (0.49): los números van de 1, 2 o 5 en 5 según el zoom, para que quepan sin amontonarse.</summary>
public static class RulerScale
{
    private const double LabelPx = 45, SmallPx = 5;

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <param name="firstMm">Sitio del patrón al principio de la regla (a la izquierda, o arriba).</param>
    /// <param name="up">La regla vertical: hacia abajo, los números bajan.</param>
    /// <param name="unitMm">Lo que mide la unidad de los números (10 si son centímetros).</param>
    public static IReadOnlyList<RulerTick> Ticks(double firstMm, double pixelsPerMm, double lengthPx, bool up, double unitMm)
    {
        if (!(pixelsPerMm > 0) || !(lengthPx > 0) || !double.IsFinite(firstMm)) return [];
        var step = Math.Pow(10, Math.Floor(Math.Log10(LabelPx / (pixelsPerMm * unitMm))));
        while (step * unitMm * pixelsPerMm < LabelPx - 1e-9) step *= step * unitMm * pixelsPerMm * 2 >= LabelPx - 1e-9 ? 2 : step * unitMm * pixelsPerMm * 5 >= LabelPx - 1e-9 ? 5 : 10;
        // De número a número, diez rayas, o cinco si no caben, o dos.
        var parts = new[] { 10, 5, 2 }.First(p => p == 2 || step * unitMm * pixelsPerMm / p >= SmallPx);
        var small = step / parts;
        var way = up ? -1 : 1;
        var (a, b) = (firstMm / unitMm, (firstMm + way * lengthPx / pixelsPerMm) / unitMm);
        var list = new List<RulerTick>();
        for (var i = (long)Math.Ceiling(Math.Min(a, b) / small - 1e-9); i <= Math.Floor(Math.Max(a, b) / small + 1e-9); i++)
        {
            var value = i * small;
            var px = Math.Clamp((value - a) * unitMm * pixelsPerMm * way, 0, lengthPx);
            var big = i % parts == 0;
            list.Add(new RulerTick(px, big ? 2 : parts == 10 && i % 5 == 0 ? 1 : 0, big ? (Math.Round(value, 6) + 0.0).ToString("0.######", Es) : null));
        }
        return list;
    }
}
