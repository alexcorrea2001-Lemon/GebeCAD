using System.Globalization;

namespace GebeCAD.Core.Input;

/// <summary>Unidad en la que el usuario escribe y lee las medidas. Internamente todo va en mm.</summary>
public sealed class LengthUnit
{
    public static readonly LengthUnit Cm = new("cm", "cm", 10, 2);
    public static readonly LengthUnit Mm = new("mm", "mm", 1, 1);

    private LengthUnit(string code, string symbol, double mmPerUnit, int decimals)
    {
        Code = code;
        Symbol = symbol;
        MmPerUnit = mmPerUnit;
        Decimals = decimals;
    }

    public string Code { get; }
    public string Symbol { get; }
    public double MmPerUnit { get; }
    public int Decimals { get; }

    public static LengthUnit FromCode(string? code) => code == Mm.Code ? Mm : Cm;

    /// <summary>Acepta coma o punto decimal. Devuelve milímetros.</summary>
    public bool TryParse(string? text, out double mm)
    {
        // InputParser lee centímetros (multiplica por 10); se reutiliza su validación.
        if (!InputParser.TryParseCm(text, out var tenTimes))
        {
            mm = 0;
            return false;
        }
        mm = tenTimes / 10 * MmPerUnit;
        return true;
    }

    /// <summary>Milímetros → texto en esta unidad, con coma decimal: 125 → "12,50" (cm) o "125,0" (mm).</summary>
    public string Format(double mm)
    {
        var value = Math.Round(mm / MmPerUnit, Decimals, MidpointRounding.AwayFromZero);
        if (value == 0) value = 0;
        return value.ToString("F" + Decimals, CultureInfo.InvariantCulture).Replace('.', ',');
    }
}
