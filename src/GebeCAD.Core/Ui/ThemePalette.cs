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

    // 0.26: el oscuro pasa de azul marino a gris carbón neutro (como el modo oscuro de Windows).
    private static readonly Dictionary<string, (uint Light, uint Dark)> UiColors = new()
    {
        // Texto
        ["TextBrush"] = (0xFF1F2933, 0xFFE6E6E6),
        ["NavyBrush"] = (0xFF172C45, 0xFFF2F2F2),
        ["MutedTextBrush"] = (0xFF5A6673, 0xFFA6A6A6),
        // Fondos
        ["ChromeBackBrush"] = (0xFFFFFFFF, 0xFF202020),
        ["StatusBackBrush"] = (0xFFFFFFFF, 0xFF202020),
        ["RailBackBrush"] = (0xFFFFFFFF, 0xFF1C1C1C),
        ["InspectorBackBrush"] = (0xFFF5F7F9, 0xFF1C1C1C),
        ["CardBrush"] = (0xFFFFFFFF, 0xFF2B2B2B),
        ["CardBorderBrush"] = (0xFFE3E7EB, 0xFF3A3A3A),
        ["PopupBackBrush"] = (0xFFFFFFFF, 0xFF2B2B2B),
        ["PopupBorderBrush"] = (0xFFD5DBE1, 0xFF454545),
        ["GuideBackBrush"] = (0xFFFFFFFF, 0xFF2B2B2B),
        ["SegmentBackBrush"] = (0xFFEEF1F4, 0xFF2E2E2E),
        ["HoverBrush"] = (0xFFEEF1F4, 0xFF333333),
        ["PressedBrush"] = (0xFFE2E8ED, 0xFF3D3D3D),
        // Barra izquierda
        ["RailTextBrush"] = (0xFF2A3A4E, 0xFFD6D6D6),
        ["RailSectionBrush"] = (0xFF7A8796, 0xFF909090),
        ["IconBrush"] = (0xFF24364F, 0xFFD6D6D6),
        // Avisos
        ["ErrorBrush"] = (0xFFB42318, 0xFFFF8A7E),
        ["ErrorBackBrush"] = (0xFFFDECEE, 0xFF3A2224),
        ["OkTextBrush"] = (0xFF14756F, 0xFF6FDCCF),
        ["OkBackBrush"] = (0xFFE6F5F3, 0xFF17302E),
        ["WarnBrush"] = (0xFF8A5A00, 0xFFE6B450),
        ["ResultBrush"] = (0xFF005AA0, 0xFF7FB8FF),
        // Colores del logo (marca)
        ["TealBrush"] = (0xFF178A82, 0xFF3CC4B9),
        ["TealLightBrush"] = (0xFF5FD3C8, 0xFF5FD3C8),
        ["NavyLightBrush"] = (0xFF22405F, 0xFF2E2E2E),
    };

    /// <summary>Colores de acento que se pueden elegir en Ajustes (0.26). «Como Windows» toma el de Windows.</summary>
    public static IReadOnlyList<string> AccentNames { get; } = ["Como Windows", "Azul", "Verde azulado", "Verde", "Morado", "Naranja", "Grafito"];

    public const string SystemAccent = "Como Windows";
    public const string DefaultAccent = "Azul";

    // Color de partida de cada acento, para el modo claro y para el oscuro (en el oscuro, algo más luminoso).
    private static readonly Dictionary<string, (uint Light, uint Dark)> AccentBases = new()
    {
        ["Azul"] = (0xFF1F6FE0, 0xFF2563D9),
        ["Verde azulado"] = (0xFF0F7F76, 0xFF14A394),
        ["Verde"] = (0xFF2E7D32, 0xFF2FA346),
        ["Morado"] = (0xFF7442C8, 0xFF8B5CF6),
        ["Naranja"] = (0xFFC2410C, 0xFFEA7A1E),
        ["Grafito"] = (0xFF4B5563, 0xFF8A939E),
    };

    /// <summary>Colores de la app para el modo pedido, con el acento azul (clave del pincel → ARGB).</summary>
    public static IReadOnlyDictionary<string, uint> Ui(bool dark) => Ui(dark, DefaultAccent);

    /// <summary>
    /// Colores de la app con el acento elegido. <paramref name="systemAccent"/>: el color de acento de Windows (para
    /// «Como Windows»; null si no se pudo leer, y entonces azul). Los tonos que salen del acento (al pasar el ratón,
    /// suave, como texto) se calculan para que todo se lea, sea cual sea el color de partida.
    /// </summary>
    public static IReadOnlyDictionary<string, uint> Ui(bool dark, string? accent, uint? systemAccent = null)
    {
        var colors = UiColors.ToDictionary(kv => kv.Key, kv => dark ? kv.Value.Dark : kv.Value.Light);
        var start = accent == SystemAccent && systemAccent is uint sys ? sys | 0xFF000000
            : AccentBases.TryGetValue(accent ?? "", out var b) ? (dark ? b.Dark : b.Light)
            : dark ? AccentBases[DefaultAccent].Dark : AccentBases[DefaultAccent].Light;
        foreach (var (key, value) in AccentColors(start, dark, colors)) colors[key] = value;
        return colors;
    }

    private const uint White = 0xFFFFFFFF;
    private const uint Ink = 0xFF111111;
    private const uint Black = 0xFF000000;

    /// <summary>Mezcla dos colores opacos: t = 0, el primero; t = 1, el segundo.</summary>
    public static uint Mix(uint a, uint b, double t)
    {
        byte Ch(int shift) => (byte)Math.Round(((a >> shift) & 0xFF) * (1 - t) + ((b >> shift) & 0xFF) * t);
        return 0xFF000000 | ((uint)Ch(16) << 16) | ((uint)Ch(8) << 8) | Ch(0);
    }

    /// <summary>Acerca <paramref name="color"/> a <paramref name="toward"/> hasta que contraste con cada fondo lo pedido.</summary>
    private static uint Until(uint color, uint toward, double min, params uint[] backs)
    {
        for (var i = 0; i < 60 && backs.Any(back => Contrast(color, back) < min); i++) color = Mix(color, toward, 0.08);
        return color;
    }

    private static Dictionary<string, uint> AccentColors(uint start, bool dark, IReadOnlyDictionary<string, uint> ui)
    {
        var (chrome, card) = (ui["ChromeBackBrush"], ui["CardBrush"]);
        // El botón tiene que verse sobre el fondo (3:1, como cualquier control).
        var accent = Until(start, dark ? White : Black, 3, card);
        // Texto blanco si se lee (oscureciéndolo un poco si hace falta); si no, texto oscuro.
        var darker = Until(accent, Black, 4.5, White);
        uint onAccent;
        if (Contrast(darker, accent) < 1.35 || Contrast(Ink, accent) < 4.5)
        {
            accent = darker;
            onAccent = White;
        }
        else onAccent = Ink;
        // Al pasar el ratón: hacia donde el texto se lee aún mejor.
        var hover = Mix(accent, onAccent == White ? Black : White, 0.14);
        var soft = dark ? Mix(card, accent, 0.30) : Mix(White, accent, 0.12);
        while (Contrast(ui["TextBrush"], soft) < 4.5) soft = Mix(soft, dark ? card : White, 0.1);
        var text = Until(start, dark ? White : Black, 4.5, chrome, card);
        var modeBack = dark ? accent : soft;
        var modeText = dark ? onAccent : Until(text, Black, 4.5, soft);
        return new()
        {
            ["AccentBrush"] = accent,
            ["AccentHoverBrush"] = hover,
            ["AccentSoftBrush"] = soft,
            ["AccentTextBrush"] = text,
            ["OnAccentBrush"] = onAccent,
            ["ModeOnBackBrush"] = modeBack,
            ["ModeOnTextBrush"] = modeText,
        };
    }

    private static readonly CanvasColors LightCanvas = new(
        Background: 0xFFFFFFFF, GridMinor: 0xFFF1F4F7, GridMajor: 0xFFDCE3EA, GridMetre: 0xFFC3CCD5, Axis: 0xFF9AA6B2,
        Line: 0xFF2F4D9E, Point: 0xFF2F55B8, Cut: 0xFF2B47A0, Sew: 0xFF1F9E92, Notch: 0xFF2B47A0, Grain: 0xFF34507A, PieceLabel: 0xFF172C45,
        Label: 0xFF5A6673, LabelStrong: 0xFF172C45, LabelBack: 0xE6FFFFFF, Dimension: 0xFF5A6673, Selected: 0xFF159A6E, SelectedFill: 0x14159A6E, Hover: 0xFFD9780F,
        DartAxis: 0xFF7A8692, Match: 0xFF7B3FB5, Gather: 0xFFC06A2B, Error: 0xFFD63B3B, DartPress: 0xFFC25E00, Preview: 0xFF178A82, PreviewText: 0xFF172C45, PreviewBack: 0xDDFFFFFF, Arrow: 0xFFE06C3C);

    private static readonly CanvasColors DarkCanvas = new(
        Background: 0xFF1E1E1E, GridMinor: 0xFF262626, GridMajor: 0xFF333333, GridMetre: 0xFF454545, Axis: 0xFF5C5C5C,
        Line: 0xFF5B8DEF, Point: 0xFF5B8FF5, Cut: 0xFF4FC8F2, Sew: 0xFF5FD3E6, Notch: 0xFF4FC8F2, Grain: 0xFFB0B0B0, PieceLabel: 0xFFE6E6E6,
        Label: 0xFFA8A8A8, LabelStrong: 0xFFE6E6E6, LabelBack: 0xD91E1E1E, Dimension: 0xFFBDBDBD, Selected: 0xFF3CD6A8, SelectedFill: 0x183CD6A8, Hover: 0xFFF5A623,
        DartAxis: 0xFF8C8C8C, Match: 0xFFB58CF0, Gather: 0xFFF0A060, Error: 0xFFFF6B6B, DartPress: 0xFFF59E3C, Preview: 0xFF3CD6C8, PreviewText: 0xFFE6E6E6, PreviewBack: 0xDD2B2B2B, Arrow: 0xFFF08A5C);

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
