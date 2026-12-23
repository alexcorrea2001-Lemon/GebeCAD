using System.Windows;
using GebeCAD.App.Tools;

namespace GebeCAD.App;

/// <summary>Medidas de la prenda (0.47): su ventana se queda abierta mientras se trabaja.</summary>
public partial class MainWindow
{
    private MeasuresWindow? measuresWindow;

    private MeasuresWindow NewMeasuresWindow() => new(editor, c => editor.TryExecute(c), (name, old) =>
    {
        PatternModeButton.IsChecked = true;
        Execute("takeMeasure");
        ((TakeMeasureTool)tools["takeMeasure"]).Prepare(name, old);
        UpdateHint();
        Activate();
        Surface.Focus();
    }, shown =>
    {
        Surface.MeasureShown = shown;
        Surface.InvalidateVisual();
    }, OrderWindow.OpenWithShell) { Owner = this };

    /// <summary>Abre la tabla, o la trae delante si ya estaba.</summary>
    private void ShowMeasures()
    {
        if (measuresWindow is { } already)
        {
            already.Refresh(force: true);
            already.Activate();
            return;
        }
        var window = measuresWindow = NewMeasuresWindow();
        window.Closed += (_, _) => measuresWindow = null;
        // Abajo a la derecha, para que tape lo menos posible del dibujo.
        var area = SystemParameters.WorkArea;
        var corner = WindowState == WindowState.Maximized ? new Point(area.Right, area.Bottom) : new Point(Left + ActualWidth, Top + ActualHeight);
        (window.Left, window.Top) = (Math.Max(area.Left, corner.X - window.Width - 24), Math.Max(area.Top, corner.Y - window.Height - 44));
        window.Show();
    }
}
