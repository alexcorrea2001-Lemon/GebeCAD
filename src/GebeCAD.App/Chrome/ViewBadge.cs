using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Rótulo abajo del lienzo (0.48) mientras no se ve todo: qué falta a la vista y un botón para volver a verlo. Así nadie da por borrado lo que
/// solo está oculto.
/// </summary>
internal sealed class ViewBadge : Border
{
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal };

    public ViewBadge()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(0, 0, 0, 16);
        Padding = new Thickness(16, 7, 8, 7);
        CornerRadius = new CornerRadius(18);
        BorderThickness = new Thickness(1);
        Child = row;
        Visibility = Visibility.Collapsed;
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = 0.18 };
    }

    /// <summary>Lo que se lee (vacío si está oculto). Para la prueba de humo.</summary>
    public string Text => Visibility == Visibility.Visible ? string.Join(" ", row.Children.OfType<TextBlock>().Select(t => t.Text)) : "";

    public void Show(IReadOnlyList<(string Text, string Button, Action Click)> parts)
    {
        Visibility = parts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        row.Children.Clear();
        if (parts.Count == 0) return;
        (Background, BorderBrush) = (DialogParts.Res("CardBrush"), DialogParts.Res("AccentBrush"));
        for (var i = 0; i < parts.Count; i++)
        {
            var (text, button, click) = parts[i];
            row.Children.Add(new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = DialogParts.Res("TextBrush"), Margin = new Thickness(i == 0 ? 0 : 14, 0, 10, 0) });
            var b = new Button { Content = button, Padding = new Thickness(12, 3, 12, 3), Focusable = false };
            b.Click += (_, _) => click();
            row.Children.Add(b);
        }
    }
}
