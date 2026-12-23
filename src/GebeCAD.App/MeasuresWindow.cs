using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// «Medidas de la prenda» (0.47: «Measure Chart»). Se queda abierta mientras se trabaja: cambia con el patrón, enseña en el dibujo la medida que se señala y
/// la compara con lo que pide el cliente.
/// </summary>
internal sealed class MeasuresWindow : Window
{
    private readonly Editor editor;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string, GarmentMeasure?> take;
    private readonly Action<(IReadOnlyList<IReadOnlyList<Vec2>>, string)?> show;
    private readonly Action<string> open;

    private readonly Grid table = new();
    private readonly ScrollViewer scroll;
    private readonly StackPanel welcome;
    private readonly TextBlock message = Message();
    private readonly ToggleButton compare;
    private readonly Popup names = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };

    /// <summary>Lo que hay que poner al día cuando cambia el patrón, sin rehacer la tabla (se puede estar escribiendo en ella).</summary>
    private readonly List<Action<IReadOnlyList<MeasureRow>>> live = [];
    private string built = "";
    private (PatternDocument Doc, int Version)? seen;
    private string? pointed;

    public MeasuresWindow(Editor editor, Func<ICommand, string?> run, Action<string, GarmentMeasure?> take, Action<(IReadOnlyList<IReadOnlyList<Vec2>>, string)?> show, Action<string> open)
    {
        (this.editor, this.run, this.take, this.show, this.open) = (editor, run, take, show, open);
        Setup(this, "Medidas de la prenda", 860);
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Height, MinWidth, MinHeight) = (380, 520, 240);

        var add = PrimaryBtn("+  Tomar una medida", () => { }, "Elige su nombre y pasa al dibujo para tomarla");
        add.IsDefault = false;
        add.Click += (_, _) => ChooseName(add);
        compare = new ToggleButton { Style = (Style)Application.Current.FindResource("PlotChip"), Content = "Comparar con lo que pide el cliente", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 0, 0), IsChecked = editor.Document.Measures.Any(m => m.Wanted.Count > 0) };
        compare.Click += (_, _) => Refresh(force: true);
        var print = Btn("Imprimir…", Print, "Abre la tabla en el navegador para imprimirla");
        var save = Btn("Guardar para Excel…", Save, "Guarda la tabla en un archivo CSV");
        save.Margin = new Thickness(0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { print, save } };
        var bar = new DockPanel();
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        bar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { add, compare } });
        var top = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 12, 18, 12), Child = bar };

        scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18, 10, 18, 14), Child = table } };
        welcome = Welcome();
        (message.Margin, message.FontSize) = (new Thickness(18, 0, 18, 10), 12.5);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(message, Dock.Bottom);
        Content = new DockPanel { Children = { top, message, new Grid { Children = { scroll, welcome } } } };
        editor.Changed += OnChanged;
        Closed += (_, _) =>
        {
            editor.Changed -= OnChanged;
            show(null);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && e.OriginalSource is not TextBox) Close();
        };
        Refresh(force: true);
    }

    private void OnChanged() => Refresh(force: false);

    private StackPanel Welcome()
    {
        var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 560, Margin = new Thickness(0, 16, 0, 0) };
        foreach (var n in new[] { "Pecho", "Cintura", "Cadera", "Largo delantero", "Sisa", "Largo de manga" }) chips.Children.Add(NameChip(n));
        return new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 10, 24, 20),
            Children =
            {
                new TextBlock { Text = "Lo que mide la prenda, siempre al día", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Res("TextBrush"), HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock
                {
                    Text = "Toma cada medida una vez: el pecho, el largo de manga… Sale en todas las tallas y cambia sola cuando tocas el patrón. También puedes escribir lo que pide el cliente y ver si te pasas.",
                    FontSize = 13, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 520, Margin = new Thickness(0, 8, 0, 0),
                },
                chips,
            },
        };
    }

    private Button NameChip(string name)
    {
        var b = new Button { Content = name, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6) };
        b.Click += (_, _) =>
        {
            names.IsOpen = false;
            take(name, null);
        };
        return b;
    }

    /// <summary>Nombres habituales que aún no están, o uno propio.</summary>
    private void ChooseName(UIElement at)
    {
        var chips = new WrapPanel { Width = 400 };
        foreach (var n in GarmentMeasure.CommonNames.Where(n => editor.Document.Measures.All(m => !string.Equals(m.Name, n, StringComparison.CurrentCultureIgnoreCase)))) chips.Children.Add(NameChip(n));
        var own = Box("", 250);
        var go = Btn("Tomarla", () =>
        {
            names.IsOpen = false;
            take(own.Text.Trim(), null);
        });
        own.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) go.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        };
        own.Margin = new Thickness(0, 0, 8, 0);
        names.Child = new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 12, 8, 12),
            Child = new StackPanel { Children = { Caption("Qué medida es"), chips, Caption("O escribe otro nombre"), new StackPanel { Orientation = Orientation.Horizontal, Children = { own, go } } } },
        };
        names.PlacementTarget = at;
        names.IsOpen = true;
        own.Focus();
    }

    // ---------- Para la prueba de humo ----------

    internal Dictionary<(int Row, string Size), TextBox> WantedBoxes { get; } = [];
    internal List<TextBox> NameBoxes { get; } = [];
    internal string CellText(int row, int size) => cells[(row, size)].Text;
    private readonly Dictionary<(int, int), TextBlock> cells = [];

    internal bool Comparing
    {
        get => compare.IsChecked == true;
        set
        {
            compare.IsChecked = value;
            Refresh(force: true);
        }
    }

    internal void Point(int row) => PointAt(editor.Document.Measures[row].Name);

    // ---------- La tabla ----------

    internal void Refresh(bool force)
    {
        var doc = editor.Document;
        if (!force && seen is { } s && ReferenceEquals(s.Doc, doc) && s.Version == doc.Version) return;
        seen = (doc, doc.Version);
        // Se rehace solo si cambia lo que se escribe en ella; con el patrón solo cambian los números.
        var now = string.Join("|", doc.CutSizes.Names) + "§" + string.Join("|", doc.Measures.Select(m => $"{m.Name}/{m.ToleranceMm}/{string.Join(",", m.Wanted.OrderBy(w => w.Key, StringComparer.Ordinal))}"));
        if (force || now != built)
        {
            built = now;
            Build(doc);
        }
        var rows = MeasureTable.Rows(doc);
        foreach (var update in live) update(rows);
        PointAt(pointed);
    }

    private void Build(PatternDocument doc)
    {
        live.Clear();
        cells.Clear();
        WantedBoxes.Clear();
        NameBoxes.Clear();
        table.Children.Clear();
        table.RowDefinitions.Clear();
        table.ColumnDefinitions.Clear();
        var sizes = doc.CutSizes.Names;
        (welcome.Visibility, scroll.Visibility) = doc.Measures.Count == 0 ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        if (doc.Measures.Count == 0) return;
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(178) });
        foreach (var _ in sizes) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        if (Comparing) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        void Put(UIElement e, int row, int column, int span = 1)
        {
            while (table.RowDefinitions.Count <= row) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            Grid.SetColumnSpan(e, span);
            table.Children.Add(e);
        }
        TextBlock Head(string text, bool strong = false) => new() { Text = text, FontSize = 12.5, FontWeight = strong ? FontWeights.Bold : FontWeights.Normal, Foreground = Res(strong ? "TextBrush" : "MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        for (var k = 0; k < sizes.Count; k++) Put(Head(sizes[k], k == doc.Sizes.BaseIndex), 0, k + 1);
        if (Comparing)
        {
            var may = Head("Tolerancia ±");
            may.ToolTip = $"Cuánto puede separarse de lo pedido, a un lado o al otro ({Units.Symbol})";
            Put(may, 0, sizes.Count + 1);
        }
        for (var i = 0; i < doc.Measures.Count; i++)
        {
            var (row, m) = (i, doc.Measures[i]);
            var line = 1 + i;
            // Fondo de la fila: al señalarla se ve en el dibujo.
            var back = new Border { Background = System.Windows.Media.Brushes.Transparent, BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0) };
            Put(back, line, 0, table.ColumnDefinitions.Count);
            live.Add(rows => back.Background = rows.Count > row && rows[row].Measure.Name == pointed ? Res("AccentSoftBrush") : System.Windows.Media.Brushes.Transparent);
            void Watch(UIElement e) => e.MouseEnter += (_, _) => PointAt(NameNow(row));
            Watch(back);

            var name = Box(m.Name);
            (name.Margin, name.FontWeight, name.VerticalAlignment, name.BorderThickness, name.Background) = (new Thickness(0, 5, 10, 5), FontWeights.SemiBold, VerticalAlignment.Top, new Thickness(0), System.Windows.Media.Brushes.Transparent);
            System.Windows.Automation.AutomationProperties.SetName(name, "Nombre de la medida");
            Commit(name, () => Change(row, x => x with { Name = name.Text }));
            Watch(name);
            NameBoxes.Add(name);
            Put(name, line, 0);

            for (var k = 0; k < sizes.Count; k++)
            {
                var size = k;
                var value = new TextBlock { FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Res("TextBrush"), FontWeight = k == doc.Sizes.BaseIndex ? FontWeights.SemiBold : FontWeights.Normal };
                cells[(row, k)] = value;
                var cell = new StackPanel { Margin = new Thickness(2, 9, 2, 6), Children = { value } };
                var note = new TextBlock { FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) };
                if (Comparing)
                {
                    var wanted = Box(m.Wanted.TryGetValue(sizes[k], out var mm) ? Units.Format(mm) : "", 62);
                    (wanted.TextAlignment, wanted.HorizontalAlignment, wanted.FontSize, wanted.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, 12, new Thickness(0, 4, 0, 0));
                    System.Windows.Automation.AutomationProperties.SetName(wanted, $"{m.Name}: lo que se pide en la talla {sizes[k]}");
                    wanted.ToolTip = "Lo que pide el cliente en esta talla";
                    Commit(wanted, () => Change(row, x =>
                    {
                        var all = new Dictionary<string, double>(x.Wanted);
                        if (wanted.Text.Trim().Length == 0) all.Remove(sizes[size]);
                        else all[sizes[size]] = Units.TryParse(wanted.Text, out var typed) && typed >= 0 ? typed : throw new ArgumentException($"«{wanted.Text.Trim()}» no es una medida.");
                        return x with { Wanted = all };
                    }));
                    WantedBoxes[(row, sizes[k])] = wanted;
                    cell.Children.Add(wanted);
                    cell.Children.Add(note);
                }
                Watch(cell);
                Put(cell, line, k + 1);
                live.Add(rows =>
                {
                    if (rows.Count <= row) return;
                    value.Text = rows[row].Values[size] is double v ? Units.Format(v) : "–";
                    var state = rows[row].StateOf(size);
                    value.Foreground = Res(Comparing && state == MeasureState.Off ? "WarnBrush" : "TextBrush");
                    note.Text = rows[row].Difference(size) is not double d ? "" : state == MeasureState.Good ? "✓" : $"{(d > 0 ? "+" : "−")}{Units.Format(Math.Abs(d))}";
                    note.Foreground = Res(state == MeasureState.Good ? "TealBrush" : "WarnBrush");
                });
            }
            if (Comparing)
            {
                var may = Box(Units.Format(m.ToleranceMm), 52);
                (may.TextAlignment, may.HorizontalAlignment, may.VerticalAlignment, may.FontSize, may.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, VerticalAlignment.Top, 12, new Thickness(0, 31, 0, 0));
                System.Windows.Automation.AutomationProperties.SetName(may, $"{m.Name}: cuánto puede irse");
                Commit(may, () => Change(row, x => x with { ToleranceMm = Units.TryParse(may.Text, out var typed) ? typed : throw new ArgumentException($"«{may.Text.Trim()}» no es una medida.") }));
                Put(may, line, sizes.Count + 1);
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6, 5, 0, 0) };
            Button Small(string text, string tip, Action what)
            {
                var b = new Button { Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, ToolTip = tip, Content = new TextBlock { Text = text, FontSize = 12.5, Foreground = Res("MutedTextBrush") } };
                System.Windows.Automation.AutomationProperties.SetName(b, tip);
                b.Click += (_, _) => what();
                return b;
            }
            actions.Children.Add(Small("Volver a tomar", "Pasa al dibujo para tomarla otra vez", () => take(NameNow(row), editor.Document.Measures[row])));
            actions.Children.Add(Small("✕", "Quitar esta medida", () => Do([.. editor.Document.Measures.Where((_, x) => x != row)])));
            Watch(actions);
            Put(actions, line, table.ColumnDefinitions.Count - 1);
        }
    }

    private string NameNow(int row) => row < editor.Document.Measures.Count ? editor.Document.Measures[row].Name : "";

    /// <summary>Lo escrito vale al salir de la casilla o con Intro.</summary>
    private static void Commit(TextBox box, Action done)
    {
        var before = box.Text;
        void Try()
        {
            if (box.Text == before) return;
            before = box.Text;
            done();
        }
        box.LostKeyboardFocus += (_, _) => Try();
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Try();
            e.Handled = true;
        };
    }

    internal void Change(int row, Func<GarmentMeasure, GarmentMeasure> how)
    {
        try
        {
            Do([.. editor.Document.Measures.Select((m, i) => i == row ? how(m) : m)]);
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
    }

    private void Do(IReadOnlyList<GarmentMeasure> all) => Note(message, run(new SetMeasuresCommand(all)) ?? "", error: true);

    /// <summary>Señala esa medida en el dibujo, con lo que mide en la talla base.</summary>
    private void PointAt(string? name)
    {
        pointed = name;
        var doc = editor.Document;
        var rows = MeasureTable.Rows(doc);
        var row = rows.FirstOrDefault(r => r.Measure.Name == name);
        foreach (var update in live) update(rows);
        Note(message, row?.Problem is { } problem ? $"{row.Measure.Name}: {problem}" : "", error: true);
        show(row is null || row.Problem is not null ? null : (MeasureTable.Shapes(doc, row.Measure), $"{row.Measure.Name}: {Units.Format(row.Values[doc.Sizes.BaseIndex]!.Value)} {Units.Symbol}" + (row.Measure.Times == 1 ? "" : $" (×{row.Measure.Times:0.##})")));
    }

    private void Print()
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), $"gebecad-medidas-{DateTime.Now:yyyyMMdd-HHmmss}.html");
            File.WriteAllText(path, MeasureTable.Html(editor.Document, DateTime.Now), new UTF8Encoding(true));
            open(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note(message, "No se pudo preparar la hoja: " + e.Message, error: true);
        }
    }

    private void Save()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV (punto y coma)|*.csv", FileName = "medidas de la prenda.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, MeasureTable.ToCsv(editor.Document), new UTF8Encoding(true));
            Note(message, $"Guardada en {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note(message, "No se pudo guardar: " + e.Message, error: true);
        }
    }
}
