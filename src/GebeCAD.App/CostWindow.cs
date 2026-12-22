using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Costo (0.40): por cada tejido del modelo, la tela que gasta y lo que cuesta. Se calcula mientras se escribe el precio, el aprovechamiento o la tela de
/// más. El tejido de la marcada usa su dato de verdad.
/// </summary>
internal sealed class CostWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static readonly double[] Widths = [130, 78, 92, 88, 104, 92, 92, 120, 110];

    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string> openFile, saveCurrency;
    private readonly IReadOnlyList<Fabric> fabrics;
    private readonly MarkerMeasure? marker;
    private readonly TextBox currency = Box("", 70);
    private readonly TextBlock message = Message();
    private readonly TextBlock clothEach = Amount(), clothAll = Amount(), othersEach = Amount(), othersAll = Amount(), perGarment = Amount(true), total = Amount(true);
    private readonly StackPanel expenseRows = new();
    private readonly List<(ComboBox Name, TextBox Amount)> expenses = [];
    private readonly TextBlock missing = Hint("");
    private readonly StackPanel perSize = new();
    private readonly List<Row> rows = [];

    /// <summary>Un tejido: lo que se escribe y lo que sale.</summary>
    internal sealed record Row(Fabric Fabric, TextBox Efficiency, TextBox Extra, TextBox Price, TextBlock Waste, TextBlock Length, TextBlock Each, TextBlock Cost, TextBlock Note);

    public CostWindow(Func<PatternDocument> document, Func<ICommand, string?> run, Action<string> openFile, string currencyNow, Action<string> saveCurrency)
    {
        (this.document, this.run, this.openFile, this.saveCurrency) = (document, run, openFile, saveCurrency);
        Setup(this, "Costo", 980);
        Foreground = Res("TextBrush");
        var doc = Doc;
        fabrics = Costing.FabricsOf(doc);
        marker = Costing.Measure(doc);
        currency.Text = currencyNow;

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Cuánta tela gasta el modelo y cuánto cuesta. El tejido que está en la marcada usa lo que mide de verdad; los demás se estiman. Lo que escribas se calcula al momento.",
            TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 12),
        });

        var table = new StackPanel();
        table.Children.Add(Cells(["Tejido", $"Ancho ({Units.Symbol})", "Aprovech. (%)", "Tela de más (%)", "Precio por metro", "Desperdicio", "Tela total", "Por prenda", "Costo"], Head));
        foreach (var f in fabrics) AddRow(table, f);
        panel.Children.Add(Card(Column(Heading("Por tejido"), table,
            Hint("Aprovechamiento: parte de la tela que acaba en piezas. Vacío = 80 %. Tela de más: la que se pierde en puntas, taras o pruebas. Los tejidos y su ancho se cambian en «Modelo»."))));

        // Otros gastos: los guardados o, la primera vez, los de siempre sin importe (los vacíos no cuentan).
        foreach (var e in doc.Model.Expenses) AddExpense(e.Name, e.Amount);
        if (expenses.Count == 0) foreach (var name in Expense.CommonNames) AddExpense(name, null);
        var add = Btn("+  Añadir gasto", () => AddExpense("", null), "Otro gasto de cada prenda");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        var others = Column(Heading("Otros gastos de cada prenda"), expenseRows, add, Hint("Lo que cuesta en una prenda. Los que dejes sin importe no cuentan."));

        var totals = new Grid();
        double[] columns = [120, 130, 130];
        foreach (var w in columns) totals.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
        FrameworkElement[] cells = [new Border(), Right(Caption("Cada prenda")), Right(Caption("Todas")), Label("Tela"), clothEach, clothAll, Label("Otros gastos"), othersEach, othersAll, Label("Total", true), perGarment, total];
        for (var i = 0; i < cells.Length; i++)
        {
            if (i % 3 == 0) totals.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(cells[i], i / 3);
            Grid.SetColumn(cells[i], i % 3);
            totals.Children.Add(cells[i]);
        }
        currency.HorizontalAlignment = HorizontalAlignment.Left;
        var money = Field("Moneda", currency);
        money.Margin = new Thickness(0, 12, 0, 0);
        var pair = new Grid();
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        var (leftCard, rightCard) = (Card(others), Card(Column(Heading("Lo que cuesta"), totals, missing, money)));
        Grid.SetColumn(rightCard, 2);
        pair.Children.Add(leftCard);
        pair.Children.Add(rightCard);
        panel.Children.Add(pair);
        panel.Children.Add(Card(Column(Heading("Tela de una prenda, por talla"), perSize)));

        var bar = new DockPanel { LastChildFill = false };
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
        var save = PrimaryBtn("Guardar", () => Apply(), "Guarda los precios y lo demás en el proyecto (Ctrl+Z lo deshace)");
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(save);
        bar.Children.Add(Btn("Hoja de costo…", SavePage, "Guarda la hoja para imprimir (se abre en el navegador; desde ahí, Imprimir o Guardar como PDF)"));
        // Los botones y los avisos, siempre a la vista; con pantalla baja se desplaza lo de arriba.
        var foot = new Border { Padding = new Thickness(18, 10, 18, 14), Child = Column(message, bar) };
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel
        {
            MaxHeight = SystemParameters.WorkArea.Height - 80,
            Children =
            {
                foot,
                new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18, 18, 18, 0), Child = panel } },
            },
        };
        currency.TextChanged += (_, _) => Refresh();
        Refresh();
    }

    private PatternDocument Doc => document();

    internal IReadOnlyList<Row> Rows => rows;
    internal string TotalText => total.Text;
    internal string Says => message.Text;

    private static StackPanel Column(params UIElement[] items)
    {
        var p = new StackPanel();
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private static TextBlock Amount(bool strong = false) =>
        new() { TextAlignment = TextAlignment.Right, FontSize = strong ? 18 : 13, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 3, 0, 3), VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Label(string text, bool strong = false) => new() { Text = text, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Right(TextBlock text)
    {
        text.TextAlignment = TextAlignment.Right;
        return text;
    }

    internal void AddExpense(string name, double? amount)
    {
        var nameBox = new ComboBox { IsEditable = true, Width = 230, Margin = new Thickness(0, 0, 8, 4) };
        foreach (var n in Expense.CommonNames) nameBox.Items.Add(n);
        nameBox.Text = name;
        var amountBox = Box(amount?.ToString("0.####", Es) ?? "", 90);
        amountBox.TextAlignment = TextAlignment.Right;
        amountBox.Margin = new Thickness(0, 0, 8, 4);
        amountBox.TextChanged += (_, _) => Refresh();
        nameBox.LostKeyboardFocus += (_, _) => Refresh();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var entry = (nameBox, amountBox);
        var remove = Btn("✕", () =>
        {
            expenses.Remove(entry);
            expenseRows.Children.Remove(row);
            Refresh();
        }, "Quita este gasto");
        remove.Margin = new Thickness(0, 0, 0, 4);
        row.Children.Add(nameBox);
        row.Children.Add(amountBox);
        row.Children.Add(remove);
        expenses.Add(entry);
        expenseRows.Children.Add(row);
    }

    internal IReadOnlyList<(ComboBox Name, TextBox Amount)> ExpenseRows => expenses;

    private static bool TryNumber(string text, out double value) =>
        // Se admite el punto como coma: 12.5 es doce y medio.
        double.TryParse(text.Contains(',') ? text.Replace(".", "") : text.Replace('.', ','), NumberStyles.Float, Es, out value) && double.IsFinite(value);

    private static TextBlock Head(string text) =>
        new() { Text = text, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom };

    private static StackPanel Cells(string[] texts, Func<string, FrameworkElement> make) => Cells([.. texts.Select(make)]);

    private static StackPanel Cells(FrameworkElement[] cells)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i].Width = Widths[i] - 8;
            cells[i].Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(cells[i]);
        }
        return row;
    }

    private void AddRow(StackPanel table, Fabric f)
    {
        TextBox Input(double? value, string format)
        {
            var box = Box(value?.ToString(format, Es) ?? "");
            box.TextAlignment = TextAlignment.Right;
            box.TextChanged += (_, _) => Refresh();
            return box;
        }
        TextBlock Value(FontWeight? weight = null) => new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        var row = new Row(f, Input(f.EfficiencyPct, "0.##"), Input(f.ExtraPct, "0.##"), Input(f.PricePerMetre, "0.####"), Value(), Value(), Value(), Value(FontWeights.SemiBold), Hint(""));
        // El de la marcada no se escribe: es el que sale de verdad.
        if (marker is { Problem: null } && marker.Fabric == f.Name)
        {
            row.Efficiency.Text = marker.EfficiencyPct.ToString("0.#", Es);
            row.Efficiency.IsReadOnly = true;
            row.Efficiency.Focusable = false;
            row.Efficiency.Opacity = 0.7;
            row.Efficiency.ToolTip = "El de la marcada";
        }
        var name = Value(FontWeights.SemiBold);
        name.Text = f.Name;
        name.ToolTip = f.Name;
        var width = Value();
        width.Text = Units.Format(Costing.Of(Doc, fabrics, marker).Fabrics[rows.Count].WidthMm);
        table.Children.Add(Cells([name, width, row.Efficiency, row.Extra, row.Price, row.Waste, row.Length, row.Each, row.Cost]));
        row.Note.Margin = new Thickness(0, 0, 0, 8);
        table.Children.Add(row.Note);
        rows.Add(row);
    }

    /// <summary>Lee los tejidos como están escritos. Null, y por qué, si algo no vale.</summary>
    private (IReadOnlyList<Fabric>? Fabrics, IReadOnlyList<Expense> Expenses, string? Error) Read()
    {
        var read = new List<Fabric>();
        foreach (var r in rows)
        {
            double? Number(TextBox box, string what, double max, bool above, ref string? wrong)
            {
                var text = box.Text.Trim().TrimEnd('%').Trim();
                if (text.Length == 0) return null;
                if (!TryNumber(text, out var v)) wrong ??= $"{r.Fabric.Name}: {what} no es un número.";
                else if (v < 0 || (above && v == 0) || v > max) wrong ??= max > 100 ? $"{r.Fabric.Name}: {what} no es válido." : $"{r.Fabric.Name}: {what} debe estar entre {(above ? 1 : 0)} y 100 %.";
                return v;
            }
            string? error = null;
            var efficiency = r.Efficiency.IsReadOnly ? Math.Round(marker!.EfficiencyPct, 1) : Number(r.Efficiency, "el aprovechamiento", 100, true, ref error);
            var extra = Number(r.Extra, "la tela de más", 100, false, ref error);
            var price = Number(r.Price, "el precio por metro", Fabric.MaxPrice, false, ref error);
            if (error is not null) return (null, [], error);
            read.Add(r.Fabric with { EfficiencyPct = efficiency, ExtraPct = extra, PricePerMetre = price });
        }
        var others = new List<Expense>();
        foreach (var (nameBox, amountBox) in expenses)
        {
            var (name, text) = (nameBox.Text.Trim(), amountBox.Text.Trim());
            if (text.Length == 0) continue;
            if (name.Length == 0) return (null, [], "Escribe de qué es cada gasto.");
            if (!TryNumber(text, out var amount) || amount < 0 || amount > Fabric.MaxPrice) return (null, [], $"{name}: el importe no es un número.");
            others.Add(new Expense(name, amount));
        }
        return (read, others, null);
    }

    private void Refresh()
    {
        if (rows.Count < fabrics.Count) return;
        var (read, others, error) = Read();
        Note(message, error ?? "", error: true);
        if (read is null) return;
        var sheet = Costing.Of(Doc, read, marker, others);
        string Money(double? v) => v is double amount ? Costing.Money(amount, currency.Text.Trim()) : "—";
        for (var i = 0; i < rows.Count; i++)
        {
            var (r, f) = (rows[i], sheet.Fabrics[i]);
            var used = f.Pieces > 0;
            r.Waste.Text = used ? f.WastePct.ToString("0.#", Es) + " %" : "—";
            r.Length.Text = used ? Costing.Metres(f.LengthMm) : "—";
            r.Each.Text = used ? Costing.Metres(f.PerGarmentMm) + (f.CostPerGarment is not null ? $" · {Money(f.CostPerGarment)}" : "") : "—";
            r.Each.ToolTip = r.Each.Text;
            r.Cost.Text = Money(f.Cost);
            r.Note.Text = f.Note;
        }
        (clothEach.Text, clothAll.Text) = (Money(sheet.PerGarment), Money(sheet.Total));
        var some = sheet.Expenses.Count > 0;
        (othersEach.Text, othersAll.Text) = (Money(some ? sheet.ExpensesPerGarment : null), Money(some ? sheet.ExpensesPerGarment * sheet.Garments : null));
        (perGarment.Text, total.Text) = (Money(sheet.AllPerGarment), Money(sheet.AllTotal));
        var garments = sheet.Garments == 1 ? "1 prenda" : $"{sheet.Garments.ToString("#,0", Es)} prendas";
        missing.Text = (sheet.FromOrder ? $"Para las {garments} de la orden." : $"Para {garments} (sin orden de producción se cuentan las de la marcada).")
            + (sheet.WithoutPrice.Count > 0 ? $" Falta el precio de: {string.Join(", ", sheet.WithoutPrice)}." : "");
        ShowSizes(sheet);
    }

    private void ShowSizes(CostSheet sheet)
    {
        perSize.Children.Clear();
        var names = Doc.Sizes.Names;
        // Una columna por talla; con muchas, la tabla se desplaza.
        StackPanel Line(string first, IEnumerable<string> cells, bool strong)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            line.Children.Add(new TextBlock { Text = first, Width = 130, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal });
            foreach (var c in cells) line.Children.Add(new TextBlock { Text = c, Width = 78, TextAlignment = TextAlignment.Right, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal });
            return line;
        }
        var grid = Column(Line("Talla", names, true), Line("Prendas", sheet.Quantities.Select(q => q == 0 ? "—" : q.ToString("#,0", Es)), false));
        foreach (var f in sheet.Fabrics.Where(f => f.Pieces > 0)) grid.Children.Add(Line(f.Fabric, f.PerSizeMm.Select(Costing.Metres), false));
        perSize.Children.Add(new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
    }

    /// <summary>Guarda en el modelo los precios y lo demás. Devuelve false (y lo explica) si algo no vale.</summary>
    internal bool Apply()
    {
        var (read, others, error) = Read();
        if (read is not null)
        {
            saveCurrency(currency.Text.Trim());
            var model = Doc.Model with { Fabrics = read, Expenses = others };
            if (model == Doc.Model || (error = run(new SetModelCommand(model))) is null)
            {
                Note(message, "Costo guardado.");
                return true;
            }
        }
        Note(message, error!, error: true);
        return false;
    }

    private void SavePage()
    {
        if (!Apply()) return;
        var reference = Doc.Model.Reference;
        var name = string.Concat($"Costo {reference}".Trim().Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' ? c : '_'));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Página para imprimir|*.html", FileName = name + ".html" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, CostPage.Html(Doc, Costing.Of(Doc, Doc.Model.Fabrics, marker), currency.Text.Trim(), DateTime.Now), new UTF8Encoding(true));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note(message, $"No se ha podido guardar la hoja: {e.Message}", error: true);
            return;
        }
        Note(message, $"Hoja guardada en {Path.GetFileName(dialog.FileName)}. Se abre en el navegador: desde ahí, Imprimir (o Guardar como PDF).");
        openFile(dialog.FileName);
    }
}
