using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Aviso flotante encima del lienzo, arriba y centrado: no empuja nada (el lienzo y la guía no
/// cambian de tamaño). Rojo si algo no se ha podido hacer, verde si es un resultado. Se quita solo
/// a los pocos segundos o al siguiente clic.
/// </summary>
internal sealed class AlertToast : Border
{
    private static readonly SolidColorBrush ErrorBack = Frozen(Color.FromRgb(0xFD, 0xEC, 0xEE));
    private static readonly SolidColorBrush ErrorText = Frozen(Color.FromRgb(0xB0, 0x00, 0x20));
    private static readonly SolidColorBrush OkBack = Frozen(Color.FromRgb(0xE6, 0xF5, 0xF3));
    private static readonly SolidColorBrush OkText = Frozen(Color.FromRgb(0x14, 0x75, 0x6F));

    private readonly TextBlock text = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 13 };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(7) };

    public AlertToast()
    {
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 10, 0, 0);
        MaxWidth = 620;
        Padding = new Thickness(14, 8, 14, 8);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        Child = text;
        Visibility = Visibility.Collapsed;
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.18 };
        timer.Tick += (_, _) => Hide();
    }

    /// <summary>Texto visible (vacío si está oculto). Para la prueba de humo.</summary>
    public string Text => Visibility == Visibility.Visible ? text.Text : "";

    public void Show(string message, bool error)
    {
        text.Text = message;
        text.Foreground = error ? ErrorText : OkText;
        Background = error ? ErrorBack : OkBack;
        BorderBrush = error ? ErrorText : OkText;
        Visibility = Visibility.Visible;
        timer.Stop();
        timer.Start();
    }

    public void Hide()
    {
        timer.Stop();
        Visibility = Visibility.Collapsed;
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
