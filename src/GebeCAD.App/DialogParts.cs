using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GebeCAD.App;

/// <summary>Piezas comunes de las ventanas de Producción: tarjetas, rótulos, botón principal y mensaje.</summary>
internal static class DialogParts
{
    /// <summary>Pincel del tema para el código: cambia de color al pasar a claro u oscuro.</summary>
    public static Brush Res(string key) => Chrome.ThemeManager.Ui(key);

    public static readonly Brush ErrorBrush = Frozen(DialogParts.Res("ErrorBrush"));

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    public static void Setup(Window w, string title, double width)
    {
        w.Title = title;
        w.Width = width;
        w.SizeToContent = SizeToContent.Height;
        w.ResizeMode = ResizeMode.NoResize;
        w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        w.Background = Res("InspectorBackBrush");
        w.FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
    }

    public static TextBlock Caption(string text) =>
        new() { Text = text, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 3), FontSize = 12, TextWrapping = TextWrapping.Wrap };

    public static TextBlock Heading(string text) =>
        new() { Text = text, Foreground = Res("TextBrush"), FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) };

    public static TextBlock Hint(string text) =>
        new() { Text = text, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12 };

    public static Border Card(UIElement child) => new()
    {
        Background = Res("CardBrush"),
        BorderBrush = Res("CardBorderBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(14),
        Margin = new Thickness(0, 0, 0, 12),
        Child = child,
    };

    public static TextBox Box(string text = "", double? width = null) =>
        new() { Text = text, Padding = new Thickness(4, 3, 4, 3), Width = width ?? double.NaN, HorizontalAlignment = width is null ? HorizontalAlignment.Stretch : HorizontalAlignment.Left };

    public static Button Btn(string text, Action action, string? tip = null)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 0), ToolTip = tip };
        b.Click += (_, _) => action();
        return b;
    }

    public static Button PrimaryBtn(string text, Action action, string? tip = null)
    {
        var b = Btn(text, action, tip);
        // El estilo del tema conserva el color también al pasar el ratón y al pulsar; con colores puestos a mano se quedaba blanco.
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accent) b.Style = accent;
        b.FontWeight = FontWeights.SemiBold;
        b.IsDefault = true;
        return b;
    }

    /// <summary>Campo con su rótulo encima.</summary>
    public static StackPanel Field(string caption, UIElement input, double? width = null)
    {
        var p = new StackPanel { Margin = new Thickness(0, 0, 10, 8) };
        if (width is double w) p.Width = w;
        p.Children.Add(Caption(caption));
        p.Children.Add(input);
        return p;
    }

    /// <summary>Mensaje bajo el formulario: verde lo que ha ido bien, rojo los errores.</summary>
    public static void Note(TextBlock message, string text, bool error = false)
    {
        message.Text = text;
        message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        message.Foreground = error ? ErrorBrush : Res("TealBrush");
    }

    public static TextBlock Message() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 10),
        FontWeight = FontWeights.SemiBold,
        Visibility = Visibility.Collapsed,
    };
}
