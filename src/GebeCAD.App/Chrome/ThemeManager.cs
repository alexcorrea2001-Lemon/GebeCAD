using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Ui;
using Microsoft.Win32;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Modo claro u oscuro (0.25). Los pinceles de la app (TextBrush, CardBrush…) son siempre los mismos objetos y solo
/// cambia su color, así todo lo que ya los usa cambia a la vez. El lienzo pide sus colores a <see cref="Canvas"/>.
/// </summary>
internal static class ThemeManager
{
    public static AppTheme Choice { get; private set; } = AppTheme.Light;

    /// <summary>Color de acento elegido (0.26): uno de <see cref="ThemePalette.AccentNames"/>.</summary>
    public static string Accent { get; private set; } = ThemePalette.DefaultAccent;
    public static bool IsDark { get; private set; }
    public static CanvasColors Canvas { get; private set; } = ThemePalette.Canvas(false);

    /// <summary>Sube cada vez que cambian los colores (el lienzo rehace sus lápices).</summary>
    public static int Version { get; private set; }

    public static event Action? Changed;

    private static bool listening;
    private static readonly Dictionary<string, SolidColorBrush> brushes = [];

    /// <summary>Pinceles que alguien congeló o cambió (no deberían; para la prueba de humo).</summary>
    public static HashSet<string> FrozenKeys { get; } = [];

    /// <summary>Cambia claro u oscuro y deja el acento como está.</summary>
    public static void Apply(AppTheme theme) => Apply(theme, Accent);

    public static void Apply(AppTheme theme, string accent)
    {
        Choice = theme;
        Accent = ThemePalette.AccentNames.Contains(accent) ? accent : ThemePalette.DefaultAccent;
        var dark = ThemePalette.IsDark(theme, SystemIsDark());
        var app = Application.Current;
        var palette = ThemePalette.Ui(dark, Accent, Accent == ThemePalette.SystemAccent ? SystemAccentColor() : null);
        foreach (var (key, argb) in palette)
        {
            var color = ToColor(argb);
            // Los pinceles del código (Res) son nuestros y se cambian de color; WPF congela los de los recursos de la
            // aplicación, así que allí va uno nuevo en cada cambio (los DynamicResource lo recogen).
            if (brushes.TryGetValue(key, out var brush) && !brush.IsFrozen) brush.Color = color;
            else
            {
                if (brush is not null) FrozenKeys.Add(key);
                brushes[key] = new SolidColorBrush(color);
            }
            app.Resources[key] = new SolidColorBrush(color);
        }
        if (dark != IsDark || Version == 0) app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
        UseAccentInWindowsControls(app, palette);
        IsDark = dark;
        Canvas = ThemePalette.Canvas(dark);
        Version++;
        if (!listening)
        {
            listening = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                // Cambió el modo de Windows o su color de acento: se vuelve a aplicar si se sigue a Windows.
                if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle
                    && (Choice == AppTheme.System || Accent == ThemePalette.SystemAccent))
                    app.Dispatcher.BeginInvoke(() => Apply(Choice, Accent));
            };
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// 0.26: los controles con el aspecto de Windows (botón «Aplicar», casillas, botones de opción, la raya del campo
    /// activo) toman el acento de GEBECAD y no el de Windows. Los recursos propios de la aplicación tapan los del tema.
    /// </summary>
    private static void UseAccentInWindowsControls(Application app, IReadOnlyDictionary<string, uint> palette)
    {
        var (accent, hover, on, text) = (ToColor(palette["AccentBrush"]), ToColor(palette["AccentHoverBrush"]),
            ToColor(palette["OnAccentBrush"]), ToColor(palette["AccentTextBrush"]));
        foreach (var key in new[] { "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
                     "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3" })
            app.Resources[key] = accent;
        app.Resources["AccentFillColorDefaultBrush"] = new SolidColorBrush(accent);
        app.Resources["AccentFillColorSecondaryBrush"] = new SolidColorBrush(hover);
        app.Resources["AccentFillColorTertiaryBrush"] = new SolidColorBrush(hover);
        app.Resources["TextOnAccentFillColorPrimaryBrush"] = new SolidColorBrush(on);
        app.Resources["TextOnAccentFillColorSecondaryBrush"] = new SolidColorBrush(on);
        foreach (var key in new[] { "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush" })
            app.Resources[key] = new SolidColorBrush(text);
    }

    /// <summary>¿Windows está en modo oscuro para las aplicaciones?</summary>
    public static bool SystemIsDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or System.IO.IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Color de acento de Windows (ARGB), o null si no se puede leer.</summary>
    public static uint? SystemAccentColor()
    {
        try
        {
            // Windows lo guarda como 0xAABBGGRR.
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr)
            {
                var v = unchecked((uint)abgr);
                return 0xFF000000 | ((v & 0xFF) << 16) | (v & 0xFF00) | ((v >> 16) & 0xFF);
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or System.IO.IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }

    public static Color ToColor(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>Pincel congelado del color dado (para el lienzo).</summary>
    public static SolidColorBrush Brush(uint argb)
    {
        var b = new SolidColorBrush(ToColor(argb));
        b.Freeze();
        return b;
    }

    /// <summary>Lápiz congelado; con <paramref name="dashes"/>, discontinuo.</summary>
    public static Pen Pen(uint argb, double thickness, double[]? dashes = null)
    {
        var p = new Pen(Brush(argb), thickness);
        if (dashes is not null) p.DashStyle = new DashStyle(dashes, 0);
        p.Freeze();
        return p;
    }

    /// <summary>Pincel de la app para el código: siempre el mismo objeto, cambia de color con el modo.</summary>
    public static Brush Ui(string key) => brushes.TryGetValue(key, out var b) ? b : (Brush)Application.Current.FindResource(key);
}
