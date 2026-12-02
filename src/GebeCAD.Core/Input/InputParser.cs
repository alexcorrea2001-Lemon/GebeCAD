using System.Globalization;

namespace GebeCAD.Core.Input;

/// <summary>Lectura y escritura de medidas que teclea el usuario, en centímetros.</summary>
public static partial class InputParser
{
    private const double MaxAbsMm = GebeCAD.Core.Geometry.Vec2.MaxAbsCoordinate;

    /// <summary>
    /// Acepta coma o punto decimal (no separador de miles) y operaciones de la calculadora
    /// («10+2,5», «(40-2)/4»). Devuelve milímetros.
    /// </summary>
    public static bool TryParseCm(string? text, out double mm)
    {
        mm = 0;
        if (!Calculator.TryEvaluate(text, out var cm, out var percent) || percent) return false;
        var value = cm * 10;
        if (!double.IsFinite(value) || Math.Abs(value) > MaxAbsMm) return false;
        mm = value;
        return true;
    }

    /// <summary>Milímetros → texto en cm con 2 decimales y coma: 125 → "12,50".</summary>
    public static string FormatCm(double mm)
    {
        var cm = Math.Round(mm / 10, 2, MidpointRounding.AwayFromZero);
        if (cm == 0) cm = 0;
        return cm.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
    }
}
