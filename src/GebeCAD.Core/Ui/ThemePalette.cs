namespace GebeCAD.Core.Ui;

/// <summary>Apariencia elegida en Ajustes: como Windows, clara u oscura.</summary>
public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>Colores del lienzo (ARGB). Los dos modos tienen los mismos.</summary>
public sealed record CanvasColors(
    uint Background, uint GridMinor, uint GridMajor, uint GridMetre, uint Axis,
    uint Line, uint Point, uint Cut, uint Sew, uint Notch, uint Grain, uint PieceLabel,
    uint Label, uint LabelStrong, uint LabelBack, uint Dimension, uint Selected, uint SelectedFill, uint Hover,
    uint DartAxis, uint Match, uint Gather, uint Error, uint DartPress, uint Preview, uint PreviewText, uint PreviewBack, uint Arrow);

/// <summary>
/// Colores de la app (0.25, rediseño): un solo sitio para el modo claro y el oscuro. Los nombres son las claves de los
/// pinceles de la app; el valor es ARGB.
/// </summary>
public static class ThemePalette
{
    public static bool IsDark(AppTheme theme, bool systemDark) => theme == AppTheme.Dark || (theme == AppTheme.System && systemDark);

    private static readonly Dictionary<string, (uint Light, uint Dark)> UiColors = new()
    {
        // Texto
        ["TextBrush"] = (0xFF1F2933, 0xFFE3EAF2),
        ["NavyBrush"] = (0xFF172C45, 0xFFF1F5FA),
        ["MutedTextBrush"] = (0xFF5A6673, 0xFF9AABC0),
        // Fondos
        ["ChromeBackBrush"] = (0xFFFFFFFF, 0xFF111C2E),
        ["StatusBackBrush"] = (0xFFFFFFFF, 0xFF111C2E),
        ["RailBackBrush"] = (0xFFFFFFFF, 0xFF0F1928),
        ["InspectorBackBrush"] = (0xFFF5F7F9, 0xFF0F1928),
        ["CardBrush"] = (0xFFFFFFFF, 0xFF16223A),
        ["CardBorderBrush"] = (0xFFE3E7EB, 0xFF26364F),
        ["PopupBackBrush"] = (0xFFFFFFFF, 0xFF16223A),
        ["PopupBorderBrush"] = (0xFFD5DBE1, 0xFF2B3D57),
        ["GuideBackBrush"] = (0xFFFFFFFF, 0xFF16223A),
        ["SegmentBackBrush"] = (0xFFEEF1F4, 0xFF18253A),
        ["HoverBrush"] = (0xFFEEF1F4, 0xFF1C2B43),
        ["PressedBrush"] = (0xFFE2E8ED, 0xFF253650),
        // Barra izquierda
        ["RailTextBrush"] = (0xFF2A3A4E, 0xFFC9D6E3),
        ["RailSectionBrush"] = (0xFF7A8796, 0xFF7F97B0),
        // Acento (azul) y selector Patrón | Marcada
        ["AccentBrush"] = (0xFF1F6FE0, 0xFF2F74E8),
        ["AccentHoverBrush"] = (0xFF185BC0, 0xFF4A88F0),
        ["AccentSoftBrush"] = (0xFFE4EEFE, 0xFF1D3557),
        ["AccentTextBrush"] = (0xFF1A5BC8, 0xFF7FB0FF),
        ["OnAccentBrush"] = (0xFFFFFFFF, 0xFFFFFFFF),
        ["ModeOnBackBrush"] = (0xFFDCE8FD, 0xFF2F74E8),
        ["ModeOnTextBrush"] = (0xFF1A55BB, 0xFFFFFFFF),
        ["IconBrush"] = (0xFF24364F, 0xFFC9D6E3),
        // Avisos
        ["ErrorBrush"] = (0xFFB42318, 0xFFFF8A7E),
        ["ErrorBackBrush"] = (0xFFFDECEE, 0xFF3A1D24),
        ["OkTextBrush"] = (0xFF14756F, 0xFF6FDCCF),
        ["OkBackBrush"] = (0xFFE6F5F3, 0xFF133332),
        ["WarnBrush"] = (0xFF8A5A00, 0xFFE6B450),
        ["ResultBrush"] = (0xFF005AA0, 0xFF7FB8FF),
        // Colores del logo (marca)
        ["TealBrush"] = (0xFF178A82, 0xFF3CC4B9),
        ["TealLightBrush"] = (0xFF5FD3C8, 0xFF5FD3C8),
        ["NavyLightBrush"] = (0xFF22405F, 0xFF22324A),
    };

    /// <summary>Colores de la app para el modo pedido (clave del pincel → ARGB).</summary>
    public static IReadOnlyDictionary<string, uint> Ui(bool dark) => UiColors.ToDictionary(kv => kv.Key, kv => dark ? kv.Value.Dark : kv.Value.Light);

    private static readonly CanvasColors LightCanvas = new(
        Background: 0xFFFFFFFF, GridMinor: 0xFFF1F4F7, GridMajor: 0xFFDCE3EA, GridMetre: 0xFFC3CCD5, Axis: 0xFF9AA6B2,
        Line: 0xFF2F4D9E, Point: 0xFF2F55B8, Cut: 0xFF2B47A0, Sew: 0xFF1F9E92, Notch: 0xFF2B47A0, Grain: 0xFF34507A, PieceLabel: 0xFF172C45,
        Label: 0xFF5A6673, LabelStrong: 0xFF172C45, LabelBack: 0xE6FFFFFF, Dimension: 0xFF5A6673, Selected: 0xFF159A6E, SelectedFill: 0x14159A6E, Hover: 0xFFD9780F,
        DartAxis: 0xFF7A8692, Match: 0xFF7B3FB5, Gather: 0xFFC06A2B, Error: 0xFFD63B3B, DartPress: 0xFFC25E00, Preview: 0xFF178A82, PreviewText: 0xFF172C45, PreviewBack: 0xDDFFFFFF, Arrow: 0xFFE06C3C);

    private static readonly CanvasColors DarkCanvas = new(
        Background: 0xFF0D1829, GridMinor: 0xFF132136, GridMajor: 0xFF1E3049, GridMetre: 0xFF2B4262, Axis: 0xFF3E5677,
        Line: 0xFF5B8DEF, Point: 0xFF5B8FF5, Cut: 0xFF4FC8F2, Sew: 0xFF5FD3E6, Notch: 0xFF4FC8F2, Grain: 0xFF9CB3D1, PieceLabel: 0xFFE3EAF2,
        Label: 0xFF9AABC0, LabelStrong: 0xFFE3EAF2, LabelBack: 0xD90D1829, Dimension: 0xFFB4C1D1, Selected: 0xFF3CD6A8, SelectedFill: 0x183CD6A8, Hover: 0xFFF5A623,
        DartAxis: 0xFF7F93AD, Match: 0xFFB58CF0, Gather: 0xFFF0A060, Error: 0xFFFF6B6B, DartPress: 0xFFF59E3C, Preview: 0xFF3CD6C8, PreviewText: 0xFFE3EAF2, PreviewBack: 0xDD16223A, Arrow: 0xFFF08A5C);

    public static CanvasColors Canvas(bool dark) => dark ? DarkCanvas : LightCanvas;

    /// <summary>Luminancia relativa (WCAG) de un color opaco.</summary>
    public static double Luminance(uint argb)
    {
        static double Channel(uint v)
        {
            var c = v / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel((argb >> 16) & 0xFF) + 0.7152 * Channel((argb >> 8) & 0xFF) + 0.0722 * Channel(argb & 0xFF);
    }

    /// <summary>Contraste WCAG entre dos colores (1 a 21).</summary>
    public static double Contrast(uint a, uint b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
