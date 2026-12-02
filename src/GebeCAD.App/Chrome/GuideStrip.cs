using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Guía del paso, siempre visible encima del lienzo: herramienta, qué hacer ahora y qué hace cada botón.
/// </summary>
internal sealed class GuideStrip : Border
{
    private readonly TextBlock tool = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBlock step = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock legend = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };

    public GuideStrip()
    {
        Height = 30;
        Padding = new Thickness(12, 0, 12, 0);
        Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xF6, 0xF5));
        BorderBrush = (Brush)Application.Current.FindResource("CardBorderBrush");
        BorderThickness = new Thickness(0, 0, 0, 1);
        tool.Foreground = (Brush)Application.Current.FindResource("NavyBrush");
        step.Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x33));
        legend.Foreground = (Brush)Application.Current.FindResource("MutedTextBrush");
        legend.FontSize = 11.5;
        DockPanel.SetDock(legend, Dock.Right);
        Child = new DockPanel { LastChildFill = true, Children = { legend, tool, step } };
    }

    /// <summary>Texto completo del paso (para la prueba de humo).</summary>
    public string StepText => step.Text;

    public void Show(string toolName, string hint, bool finish, bool popup)
    {
        tool.Text = toolName;
        step.Text = Guide.StepOf(hint);
        step.ToolTip = step.Text;
        legend.Text = Guide.Legend(finish, popup);
    }

    /// <summary>En la marcada: su propia guía, sin leyenda de valores exactos.</summary>
    public void ShowMarker(string hint)
    {
        tool.Text = "Marcada";
        step.Text = hint;
        step.ToolTip = hint;
        legend.Text = "Esc: cancelar";
    }
}
