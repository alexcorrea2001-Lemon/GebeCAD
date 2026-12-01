using System.Text.RegularExpressions;
using GebeCAD.Core.Input;

namespace GebeCAD.App;

/// <summary>Unidad elegida en Ajustes para escribir y mostrar medidas (cm o mm).</summary>
internal static partial class Units
{
    public static LengthUnit Current { get; set; } = LengthUnit.Cm;

    public static string Symbol => Current.Symbol;

    public static string Format(double mm) => Current.Format(mm);

    public static bool TryParse(string? text, out double mm) => Current.TryParse(text, out mm);

    /// <summary>Sustituye «cm» por la unidad actual en un texto de la interfaz (no toca «cm²»).</summary>
    public static string Text(string text) => CmWord().Replace(text, Symbol);

    [GeneratedRegex(@"\b(cm|mm)\b(?!²)")]
    private static partial Regex CmWord();
}
