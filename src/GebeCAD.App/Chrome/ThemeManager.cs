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
    public static bool IsDark { get; private set; }
    public static CanvasColors Canvas { get; private set; } = ThemePalette.Canvas(false);

    /// <summary>Sube cada vez que cambian los colores (el lienzo rehace sus lápices).</summary>
    public static int Version { get; private set; }

    public static event Action? Changed;

    private static bool listening;
    private static readonly Dictionary<string, SolidColorBrush> brushes = [];

    /// <summary>Pinceles que alguien congeló o cambió (no deberían; para la prueba de humo).</summary>
    public static HashSet<string> FrozenKeys { get; } = [];

    public static void Apply(AppTheme theme)
    {
        Choice = theme;
        var dark = ThemePalette.IsDark(theme, SystemIsDark());
        var app = Application.Current;
        foreach (var (key, argb) in ThemePalette.Ui(dark))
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
        IsDark = dark;
        Canvas = ThemePalette.Canvas(dark);
        Version++;
        if (!listening)
        {
            listening = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category == UserPreferenceCategory.General && Choice == AppTheme.System)
                    app.Dispatcher.BeginInvoke(() => Apply(AppTheme.System));
            };
        }
        Changed?.Invoke();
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
