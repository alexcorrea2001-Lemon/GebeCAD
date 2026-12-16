using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GebeCAD.Core.Commands;

namespace GebeCAD.App;

/// <summary>
/// 0.18.1: lista de cotas en el panel derecho (con Medir o con cotas elegidas). Cada una se puede elegir
/// (y borrar con Supr) o borrar con su botón.
/// </summary>
public partial class MainWindow
{
    private void RefreshDimensionsCard()
    {
        var doc = editor.Document;
        var show = doc.Dimensions.Count > 0 && (currentTool == "measure" || editor.SelectedDimensions.Count > 0);
        DimensionsBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DimensionsPanel.Children.Clear();
        if (!show) return;

        DimensionsPanel.Children.Add(new TextBlock { Text = $"Cotas ({doc.Dimensions.Count})", Style = (Style)FindResource("CardTitle") });
        DimensionsPanel.Children.Add(new TextBlock
        {
            Text = "Haz clic en una para elegirla y pulsa Supr, o usa «Borrar».",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)FindResource("MutedTextBrush"),
            Margin = new Thickness(0, 0, 0, 6),
        });
        for (var i = 0; i < doc.Dimensions.Count; i++)
        {
            var index = i;
            var selected = editor.SelectedDimensions.Contains(i);
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Tag = "cota" };
            var delete = new Button { Content = "Borrar", Padding = new Thickness(8, 2, 8, 2), ToolTip = "Quitar esta cota (Ctrl+Z la recupera)" };
            delete.Click += (_, _) => RemoveDimensionAt(index);
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            var label = new TextBlock
            {
                Text = DimensionLabel(index),
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Cursor = Cursors.Hand,
                ToolTip = "Elegir esta cota (Supr la borra)",
            };
            label.MouseLeftButtonUp += (_, _) =>
            {
                editor.SelectDimensions([index], add: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                Surface.Focus();
            };
            row.Children.Add(label);
            DimensionsPanel.Children.Add(row);
        }
    }

    private string DimensionLabel(int index)
    {
        var doc = editor.Document;
        var d = doc.Dimensions[index];
        string End(GebeCAD.Core.Model.DimensionEnd e) => e.PointId is int id && doc.FindPoint(id) is { } p ? p.Name : "·";
        var ends = d.Start.PointId is null && d.End.PointId is null ? $"Cota {index + 1}" : $"{End(d.Start)} → {End(d.End)}";
        return $"{(editor.SelectedDimensions.Contains(index) ? "● " : "")}{ends} · {Units.Format(doc.DimensionLength(d))} {Units.Symbol}";
    }

    /// <summary>Quita una cota por su posición en la lista (botón «Borrar» de la lista).</summary>
    internal void RemoveDimensionAt(int index)
    {
        if (index < 0 || index >= editor.Document.Dimensions.Count) return;
        tools[currentTool].Cancel();
        editor.ClearSelection();
        Run(new RemoveDimensionCommand(index));
    }
}
