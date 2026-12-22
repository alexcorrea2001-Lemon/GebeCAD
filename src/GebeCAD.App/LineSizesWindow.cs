using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Construction;

namespace GebeCAD.App;

/// <summary>Largo de unas líneas en todas las tallas (0.36), con la diferencia si se comparan con otras.</summary>
internal sealed class LineSizesWindow : Window
{
    public LineSizesWindow(IReadOnlyList<PieceMeasures.LineRow> rows, string baseSize)
    {
        var two = rows[0].Second.Count > 0;
        var heads = new[] { "Talla" }.Concat(Heads(rows[0].First.Count, "A")).Concat(two ? [.. Heads(rows[0].Second.Count, "B"), "Diferencia"] : []).ToArray();
        DialogParts.Setup(this, "Medir por tallas", Math.Clamp(120 + 84 * heads.Length, 380, 1000));
        ShowInTaskbar = false;
        var grid = new Grid();
        foreach (var _ in heads) grid.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 66 });
        void Row(IReadOnlyList<string> cells, bool head, bool strong)
        {
            var y = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var x = 0; x < cells.Count; x++)
            {
                var text = new TextBlock
                {
                    Text = cells[x], Margin = new Thickness(6, 4, 6, 4), FontWeight = head || strong ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = DialogParts.Res(head ? "MutedTextBrush" : "TextBrush"), HorizontalAlignment = x == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                };
                Grid.SetRow(text, y);
                Grid.SetColumn(text, x);
                grid.Children.Add(text);
            }
        }
        Row(heads, head: true, strong: false);
        foreach (var r in rows)
        {
            string[] cells = [r.Size, .. r.First.Append(r.FirstTotal).Select(Units.Format), .. two ? r.Second.Append(r.SecondTotal).Append(r.Difference).Select(Units.Format) : []];
            if (r.Size == baseSize) cells[0] += " (base)";
            Row(cells, head: false, strong: r.Size == baseSize);
        }
        var message = DialogParts.Message();
        var close = DialogParts.PrimaryBtn("Cerrar", Close);
        close.IsCancel = true;
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 16),
            Children =
            {
                DialogParts.Heading("Largo de las líneas en cada talla"),
                DialogParts.Caption($"En {Units.Symbol}. A1, A2… son las líneas en el orden en que las elegiste" + (two ? "; B1, B2…, las del segundo grupo." : ".")),
                new Border { Height = 8 },
                DialogParts.Card(new ScrollViewer { Content = grid, MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }),
                message,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { DialogParts.Btn("Guardar para Excel…", () => Save(rows, message), "Guarda la tabla en un archivo CSV"), close },
                },
            },
        };
    }

    private static IEnumerable<string> Heads(int count, string letter) => [.. Enumerable.Range(1, count).Select(i => $"{letter}{i}"), $"Total {letter}"];

    private void Save(IReadOnlyList<PieceMeasures.LineRow> rows, TextBlock message)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (punto y coma)|*.csv", FileName = "medidas por talla.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, PieceMeasures.ToCsv(rows), new UTF8Encoding(true));
            DialogParts.Note(message, $"Guardada en {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DialogParts.Note(message, "No se pudo guardar: " + e.Message, error: true);
        }
    }
}
