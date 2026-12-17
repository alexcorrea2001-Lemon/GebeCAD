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
    private readonly TextBlock tool = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock dot = new() { Text = " · ", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock step = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) };
    private readonly TextBlock legend = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
    private readonly Button close = new()
    {
        Content = "✕",
        Width = 22,
        Height = 22,
        Padding = new Thickness(0),
        Margin = new Thickness(10, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Cursor = System.Windows.Input.Cursors.Hand,
        ToolTip = "Cerrar la guía (vuelve a salir al elegir otra herramienta)",
        Focusable = false,
    };
    private string shownTool = "";

    /// <summary>La guía se ha cerrado con su ✕: no se ve hasta que se elija otra herramienta.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Cerrar con la ✕ (0.20): se oculta hasta que se elija otra herramienta.</summary>
    public void CloseGuide()
    {
        IsClosed = true;
        Visibility = Visibility.Collapsed;
    }

    public GuideStrip()
    {
        // Rediseño 0.25: tarjeta flotante sobre el lienzo, con esquinas redondas y sombra.
        MinHeight = 34;
        Padding = new Thickness(12, 2, 8, 2);
        CornerRadius = new CornerRadius(8);
        Background = DialogParts.Res("GuideBackBrush");
        BorderBrush = (Brush)Application.Current.FindResource("CardBorderBrush");
        BorderThickness = new Thickness(1);
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Direction = 270, Opacity = 0.12 };
        dot.Foreground = DialogParts.Res("MutedTextBrush");
        tool.Foreground = (Brush)Application.Current.FindResource("TextBrush");
        step.Foreground = DialogParts.Res("TextBrush");
        legend.Foreground = (Brush)Application.Current.FindResource("MutedTextBrush");
        legend.FontSize = 11.5;
        close.Foreground = (Brush)Application.Current.FindResource("MutedTextBrush");
        close.Click += (_, _) => CloseGuide();
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(legend, Dock.Right);
        Child = new DockPanel { LastChildFill = true, Children = { close, legend, tool, dot, step } };
    }

    private void Reopen()
    {
        IsClosed = false;
        Visibility = Visibility.Visible;
    }

    /// <summary>Texto completo del paso (para la prueba de humo).</summary>
    public string StepText => step.Text;

    public void Show(string toolName, string hint, bool finish, bool popup)
    {
        // Cerrada con la ✕: vuelve a salir solo al cambiar de herramienta.
        if (toolName != shownTool) Reopen();
        shownTool = toolName;
        tool.Text = toolName;
        step.Text = Guide.StepOf(hint);
        legend.Text = Guide.Legend(finish, popup);
    }

    /// <summary>En la marcada: su propia guía, sin leyenda de valores exactos.</summary>
    public void ShowMarker(string hint)
    {
        if (shownTool != "Marcada") Reopen();
        shownTool = "Marcada";
        tool.Text = "Marcada";
        step.Text = hint;
        legend.Text = "Esc: cancelar";
    }
}
