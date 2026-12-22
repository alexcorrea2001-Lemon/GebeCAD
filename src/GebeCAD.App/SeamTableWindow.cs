using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Tabla de costuras (0.31): qué margen lleva cada línea según su nombre.</summary>
internal sealed class SeamTableWindow : Window
{
    private readonly StackPanel rows = new();
    private readonly List<(TextBox Name, TextBox Seam)> boxes = [];
    private readonly TextBlock message = DialogParts.Message();
    private readonly CheckBox apply = new() { Content = "Ponerlo ahora en todas las piezas", IsChecked = true, Margin = new Thickness(0, 0, 0, 6) };
    private readonly CheckBox forNew = new() { Content = "Usarla también en los proyectos nuevos", Margin = new Thickness(0, 0, 0, 12) };

    public SeamTableWindow(IReadOnlyList<SeamRow> current, IReadOnlyList<string> namesInUse)
    {
        DialogParts.Setup(this, "Tabla de costuras", 520);
        Foreground = DialogParts.Res("TextBrush");
        var card = new StackPanel();
        card.Children.Add(Row(DialogParts.Caption("Nombre de línea"), DialogParts.Caption($"Margen ({Units.Symbol})"), new Border()));
        card.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        card.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0),
            Children = { DialogParts.Btn("+  Añadir fila", () => AddRow("", ""), "Añade una línea más a la tabla") },
        });
        var cancel = DialogParts.Btn("Cancelar", () => DialogResult = false);
        cancel.IsCancel = true;
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 16),
            Children =
            {
                DialogParts.Heading("Tabla de costuras"),
                DialogParts.Caption("Cada línea del contorno que se llame así lleva ese margen. Los nombres se ponen con «Nombre de línea», en la pestaña Líneas."),
                new Border { Height = 8 }, DialogParts.Card(card), apply, forNew, message,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, DialogParts.PrimaryBtn("Aceptar", Accept) } },
            },
        };
        foreach (var r in current) AddRow(r.Name, Units.Format(r.SeamMm));
        // Los nombres que ya se usan y aún no están, listos para ponerles el margen.
        foreach (var name in namesInUse.Where(n => !current.Any(r => string.Equals(r.Name, n, StringComparison.CurrentCultureIgnoreCase)))) AddRow(name, "");
        if (boxes.Count == 0) AddRow("", "");
    }

    public IReadOnlyList<SeamRow> Rows { get; private set; } = [];

    public bool ApplyNow => apply.IsChecked == true;

    public bool UseForNew => forNew.IsChecked == true;

    private static Grid Row(UIElement name, UIElement seam, UIElement remove)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        double[] widths = [220, 120, 44];
        UIElement[] cells = [name, seam, remove];
        for (var i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]) });
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    internal void AddRow(string name, string seam)
    {
        var nameBox = DialogParts.Box(name);
        var seamBox = DialogParts.Box(seam);
        nameBox.MaxLength = LineEntity.MaxNameLength;
        nameBox.Margin = seamBox.Margin = new Thickness(0, 0, 8, 0);
        var pair = (nameBox, seamBox);
        Grid? row = null;
        var remove = DialogParts.Btn("✕", () =>
        {
            boxes.Remove(pair);
            rows.Children.Remove(row);
        }, "Quita esta fila");
        row = Row(nameBox, seamBox, remove);
        boxes.Add(pair);
        rows.Children.Add(row);
    }

    /// <summary>Lee la tabla. Una fila sin margen se salta; null y el aviso si algo no vale.</summary>
    internal IReadOnlyList<SeamRow>? Read()
    {
        var read = new List<SeamRow>();
        foreach (var (name, seam) in boxes)
        {
            if (string.IsNullOrWhiteSpace(seam.Text)) continue;
            if (!Units.TryParse(seam.Text, out var mm))
            {
                DialogParts.Note(message, $"El margen de «{name.Text}» no es un número.", error: true);
                return null;
            }
            read.Add(new SeamRow(name.Text.Trim(), mm));
        }
        if (SeamRow.Validate(read) is not { } error) return read;
        DialogParts.Note(message, error, error: true);
        return null;
    }

    private void Accept()
    {
        if (Read() is not { } read) return;
        Rows = read;
        DialogResult = true;
    }
}
