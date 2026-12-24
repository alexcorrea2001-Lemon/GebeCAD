using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Costo (0.40). Arriba, siempre a la vista, lo que cuesta cada prenda y de qué se compone. Debajo, cada tela con su precio y una tira que enseña cuánta
/// acaba en piezas y cuánta se tira, los otros gastos y la tela por talla. Se calcula mientras se escribe.
/// </summary>
internal sealed class CostWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string> openFile, saveCurrency;
    private readonly IReadOnlyList<Fabric> fabrics;
    private readonly IReadOnlyList<MarkerMeasure> markers;
    private readonly TextBox currency = Box("", 56);
    private readonly TextBlock message = Message();
    private readonly TextBlock perGarment = new() { FontSize = 34, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, -2, 0, 0) };
    private readonly TextBlock total = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock garmentsText = Muted("");
    private readonly PriceBar priceBar = new() { Height = 24 };
    private readonly WrapPanel legend = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock missing = new() { Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
    private readonly StackPanel expenseRows = new();
    private readonly List<(ComboBox Name, TextBox Amount)> expenses = [];
    private readonly List<TextBlock> currencyMarks = [];
    private readonly StackPanel perSize = new();
    private readonly List<Row> rows = [];

    /// <summary>Una tela: lo que se escribe y lo que sale. <c>Each</c> y <c>CostEach</c>, de una prenda; <c>Length</c> y <c>Cost</c>, de todas.</summary>
    internal sealed record Row(Fabric Fabric, TextBox Efficiency, TextBox Extra, TextBox Price, ClothStrip Strip, TextBlock Used, TextBlock Waste,
        TextBlock Each, TextBlock Length, TextBlock CostEach, TextBlock Cost, TextBlock Note);

    public CostWindow(Func<PatternDocument> document, Func<ICommand, string?> run, Action<string> openFile, string currencyNow, Action<string> saveCurrency)
    {
        (this.document, this.run, this.openFile, this.saveCurrency) = (document, run, openFile, saveCurrency);
        Setup(this, "Costo", 980);
        Foreground = Res("TextBrush");
        FontSize = 13;
        var doc = Doc;
        fabrics = Costing.FabricsOf(doc);
        markers = Costing.Measures(doc);
        currency.Text = currencyNow;
        currency.TextAlignment = TextAlignment.Center;
        currency.VerticalContentAlignment = VerticalAlignment.Center;

        var top = ResultBand();
        DockPanel.SetDock(top, Dock.Top);
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        var pair = new Grid();
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(11, GridUnitType.Star) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(13, GridUnitType.Star) });
        var sizes = Card(Column(Heading(doc.Model.Variants.Count > 1 ? "Cada variante y cada talla" : "Tela de una prenda en cada talla"), perSize));
        Grid.SetColumn(sizes, 2);
        pair.Children.Add(Card(ExpensesPart()));
        pair.Children.Add(sizes);
        // El resultado y los botones, siempre a la vista; lo de en medio se desplaza si no cabe.
        Content = new DockPanel
        {
            MaxHeight = SystemParameters.WorkArea.Height - 80,
            Children =
            {
                top,
                foot,
                new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18, 14, 18, 0), Child = Column(Card(FabricsPart()), pair) } },
            },
        };
        currency.TextChanged += (_, _) => Refresh();
        Refresh();
    }

    private PatternDocument Doc => document();

    internal IReadOnlyList<Row> Rows => rows;
    internal string TotalText => total.Text;
    internal string Says => message.Text;

    // ---------- Piezas de la ventana ----------

    private static StackPanel Column(params UIElement[] items)
    {
        var p = new StackPanel();
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private static TextBlock Muted(string text, TextAlignment align = TextAlignment.Left) =>
        new() { Text = text, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, TextAlignment = align };

    /// <summary>Lo que cuesta cada prenda, en grande, y la barra de qué se compone.</summary>
    private Border ResultBand()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var all = new WrapPanel { Children = { garmentsText, total } };
        var price = Column(Muted("Cada prenda cuesta"), perGarment, all);
        var bar = Column(priceBar, legend, missing);
        bar.Margin = new Thickness(0, 6, 28, 0);
        Grid.SetColumn(bar, 1);
        var money = Column(Muted("Moneda"), currency);
        currency.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetColumn(money, 2);
        grid.Children.Add(price);
        grid.Children.Add(bar);
        grid.Children.Add(money);
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(32, 16, 32, 16), Child = grid };
    }

    private Border Foot()
    {
        var bar = new DockPanel { LastChildFill = false };
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
        var save = PrimaryBtn("Guardar", () => Apply(), "Guarda los precios y lo demás en el proyecto (Ctrl+Z lo deshace)");
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(save);
        bar.Children.Add(Btn("Hoja de costo…", SavePage, "Guarda la hoja para imprimir (se abre en el navegador; desde ahí, Imprimir o Guardar como PDF)"));
        return new Border { Padding = new Thickness(18, 10, 18, 14), Child = Column(message, bar) };
    }

    // ---------- Telas ----------

    private static Grid TableRow(params FrameworkElement[] cells)
    {
        var grid = new Grid();
        double[] widths = [0, 118, 112, 100, 128, 136];
        for (var i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(widths[i]) });
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    private StackPanel FabricsPart()
    {
        const string used = "Qué parte de la tela acaba en piezas. Si lo dejas vacío, se cuenta el 80 %.";
        const string more = "Tela que se pierde en puntas, taras o pruebas.";
        TextBlock Head(string text, string? tip = null)
        {
            var head = Muted(text, TextAlignment.Right);
            head.ToolTip = tip;
            head.VerticalAlignment = VerticalAlignment.Bottom;
            return head;
        }
        var part = Column(TableRow(Heading("Telas"), Head("Precio por metro"), Head("Aprovechamiento", used), Head("Tela de más", more), Head("Se gasta"), Head("Cuesta")));
        ((FrameworkElement)part.Children[0]).Margin = new Thickness(0, 0, 0, 6);
        foreach (var f in fabrics) part.Children.Add(FabricRow(f));
        var hint = Hint($"Aprovechamiento: {char.ToLower(used[0], Es)}{used[1..]} Tela de más: {char.ToLower(more[0], Es)}{more[1..]}");
        hint.Margin = new Thickness(0, 10, 0, 0);
        part.Children.Add(hint);
        return part;
    }

    /// <summary>Casilla con su unidad al lado y, si está vacía, el valor que se usa.</summary>
    private static StackPanel Input(TextBox box, TextBlock unit, string ghost = "")
    {
        box.Width = 72;
        box.TextAlignment = TextAlignment.Right;
        box.VerticalContentAlignment = VerticalAlignment.Center;
        var hint = new TextBlock { Text = ghost, Foreground = Res("MutedTextBrush"), Opacity = 0.65, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        void Show() => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => Show();
        Show();
        unit.Width = 18;
        unit.Margin = new Thickness(6, 0, 0, 0);
        unit.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Children = { new Grid { Children = { box, hint } }, unit } };
    }

    /// <summary>Marca de la moneda junto a una casilla: cambia cuando se cambia la moneda.</summary>
    private TextBlock CurrencyMark()
    {
        var mark = Muted(currency.Text.Trim());
        mark.TextWrapping = TextWrapping.NoWrap;
        currencyMarks.Add(mark);
        return mark;
    }

    private Border FabricRow(Fabric f)
    {
        TextBox Typed(double? value, string format)
        {
            var box = Box(value?.ToString(format, Es) ?? "");
            box.TextChanged += (_, _) => Refresh();
            return box;
        }
        static TextBlock Strong() => new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right };
        var row = new Row(f, Typed(f.EfficiencyPct, "0.##"), Typed(f.ExtraPct, "0.##"), Typed(f.PricePerMetre, "0.00##"), new ClothStrip { Height = 14 }, Muted(""), Muted("", TextAlignment.Right),
            Strong(), Muted("", TextAlignment.Right), Strong(), Muted("", TextAlignment.Right), Muted(""));

        FrameworkElement efficiency = Input(row.Efficiency, Muted("%"), Costing.AssumedEfficiencyPct.ToString("0", Es));
        // El de la marcada no se escribe: es el que sale de verdad.
        if (markers.FirstOrDefault(m => m.Fabric == f.Name) is { Problem: null } marker)
        {
            row.Efficiency.Text = marker.EfficiencyPct.ToString("0.#", Es);
            row.Efficiency.IsReadOnly = true;
            var real = Strong();
            real.Text = marker.EfficiencyPct.ToString("0.#", Es) + " %";
            var both = Column(real, Muted("de la marcada", TextAlignment.Right));
            both.Margin = new Thickness(0, 0, 24, 0);
            efficiency = both;
        }
        var name = new DockPanel();
        var width = Muted($"{(Costing.Of(Doc, fabrics, markers).Fabrics[rows.Count].WidthMm / Units.Current.MmPerUnit).ToString("0.##", Es)} {Units.Symbol} de ancho", TextAlignment.Right);
        width.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(width, Dock.Right);
        name.Children.Add(width);
        name.Children.Add(new TextBlock { Text = f.Name, ToolTip = f.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        row.Strip.Margin = new Thickness(0, 6, 0, 4);
        DockPanel.SetDock(row.Waste, Dock.Right);
        var cloth = Column(name, row.Strip, new DockPanel { Children = { row.Waste, row.Used } });
        row.Note.Margin = new Thickness(0, 6, 0, 0);
        rows.Add(row);
        return new Border
        {
            BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 12),
            Child = Column(TableRow(cloth, Input(row.Price, CurrencyMark()), efficiency, Input(row.Extra, Muted("%"), "0"), Column(row.Each, row.Length), Column(row.CostEach, row.Cost)), row.Note),
        };
    }

    // ---------- Otros gastos ----------

    private StackPanel ExpensesPart()
    {
        // Los guardados o, la primera vez, los de siempre sin importe (los vacíos no cuentan).
        foreach (var e in Doc.Model.Expenses) AddExpense(e.Name, e.Amount);
        if (expenses.Count == 0) foreach (var name in Expense.CommonNames) AddExpense(name, null);
        var add = Btn("Añadir gasto", () => AddExpense("", null), "Otro gasto de cada prenda");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 4, 0, 0);
        return Column(Heading("Otros gastos de cada prenda"), expenseRows, add);
    }

    internal void AddExpense(string name, double? amount)
    {
        var nameBox = new ComboBox { IsEditable = true, Margin = new Thickness(0, 0, 8, 0) };
        foreach (var n in Expense.CommonNames) nameBox.Items.Add(n);
        nameBox.Text = name;
        nameBox.LostKeyboardFocus += (_, _) => Refresh();
        var amountBox = Box(amount?.ToString("0.00##", Es) ?? "");
        amountBox.TextChanged += (_, _) => Refresh();
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var entry = (nameBox, amountBox);
        var remove = Btn("✕", () =>
        {
            expenses.Remove(entry);
            expenseRows.Children.Remove(row);
            Refresh();
        }, "Quita este gasto");
        (remove.Background, remove.BorderThickness, remove.Foreground, remove.Padding, remove.Margin) = (Brushes.Transparent, new Thickness(0), Res("MutedTextBrush"), new Thickness(8, 5, 8, 5), new Thickness(2, 0, 0, 0));
        var input = Input(amountBox, CurrencyMark(), "0");
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(input, Dock.Right);
        row.Children.Add(remove);
        row.Children.Add(input);
        row.Children.Add(nameBox);
        expenses.Add(entry);
        expenseRows.Children.Add(row);
    }

    internal IReadOnlyList<(ComboBox Name, TextBox Amount)> ExpenseRows => expenses;

    private static bool TryNumber(string text, out double value) =>
        // Se admite el punto como coma: 12.5 es doce y medio.
        double.TryParse(text.Contains(',') ? text.Replace(".", "") : text.Replace('.', ','), NumberStyles.Float, Es, out value) && double.IsFinite(value);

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
            var efficiency = r.Efficiency.IsReadOnly ? Math.Round(markers.First(m => m.Fabric == r.Fabric.Name).EfficiencyPct, 1) : Number(r.Efficiency, "el aprovechamiento", 100, true, ref error);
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
        var mark = currency.Text.Trim();
        foreach (var c in currencyMarks) c.Text = mark;
        var (read, others, error) = Read();
        Note(message, error ?? "", error: true);
        if (read is null) return;
        var sheet = Costing.Of(Doc, read, markers, others);
        string Money(double? v) => v is double amount ? Costing.Money(amount, mark) : "—";
        for (var i = 0; i < rows.Count; i++)
        {
            var (r, f) = (rows[i], sheet.Fabrics[i]);
            var used = f.Pieces > 0;
            r.Strip.Show(used ? 100 - f.WastePct : null, Tone("AccentBrush", i));
            r.Used.Text = used ? (100 - f.WastePct).ToString("0", Es) + " % acaba en piezas" : "";
            r.Waste.Text = used ? f.WastePct.ToString("0", Es) + " % se tira" : "";
            r.Each.Text = used ? Costing.Metres(f.PerGarmentMm) : "—";
            r.Length.Text = used ? $"{Costing.Metres(f.LengthMm)} en total" : "";
            r.CostEach.Text = Money(f.CostPerGarment);
            r.Cost.Text = f.Cost is null ? used ? "falta el precio" : "" : $"{Money(f.Cost)} en total";
            r.Note.Text = f.Note;
        }
        perGarment.Text = Money(sheet.AllPerGarment);
        garmentsText.Text = (sheet.Garments == 1 ? "1 prenda" : $"{sheet.Garments.ToString("#,0", Es)} prendas") + (sheet.FromOrder ? " de la orden: " : ": ");
        garmentsText.ToolTip = sheet.FromOrder ? null : "Sin orden de producción se cuentan las prendas de la marcada.";
        total.Text = Money(sheet.AllTotal);
        missing.Text = sheet.WithoutPrice.Count == 0 ? "" : $"Falta el precio por metro de {string.Join(" y de ", sheet.WithoutPrice)}. Mientras, no cuenta.";
        missing.Visibility = missing.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowParts(sheet, Money);
        ShowSizes(sheet, Money);
    }

    /// <summary>De qué se compone el precio: las telas en el color de acento y los otros gastos en verde azulado, cada uno con su tono.</summary>
    private void ShowParts(CostSheet sheet, Func<double?, string> money)
    {
        var parts = new List<(string Name, double Amount, Brush Brush)>();
        void Add(IEnumerable<(string Name, double Amount)> items, string color)
        {
            // El tono va con el puesto en la lista: así cada tela lleva el mismo en su tira.
            foreach (var (item, k) in items.Select((x, k) => (x, k)).Where(x => x.x.Amount > 0)) parts.Add((item.Name, item.Amount, Tone(color, k)));
        }
        Add(sheet.Fabrics.Select(f => (f.Fabric, f.CostPerGarment ?? 0)), "AccentBrush");
        Add(sheet.Expenses.Select(e => (e.Name, e.Amount)), "TealBrush");
        priceBar.Show([.. parts.Select(p => (p.Amount, p.Brush))]);
        legend.Children.Clear();
        if (parts.Count == 0) legend.Children.Add(Muted("Escribe el precio por metro de cada tela y aquí verás de qué se compone el costo."));
        foreach (var (name, amount, brush) in parts)
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 4),
                Children =
                {
                    new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = brush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0) },
                    Muted(name + "  "),
                    new TextBlock { Text = money(amount), FontSize = 12, FontWeight = FontWeights.SemiBold },
                },
            });
    }

    private static Brush Tone(string color, int place)
    {
        double[] tones = [1, 0.66, 0.42, 0.26];
        var brush = Res(color).CloneCurrentValue();
        brush.Opacity = tones[place % tones.Length];
        brush.Freeze();
        return brush;
    }

    private void ShowSizes(CostSheet sheet, Func<double?, string> money)
    {
        perSize.Children.Clear();
        // Una columna por talla; con muchas, la tabla se desplaza. Las tallas que no se piden, en gris.
        StackPanel Line(string first, IReadOnlyList<string> cells, bool head = false)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var name = head ? Muted(first) : new TextBlock { Text = first };
            (name.Width, name.TextTrimming, name.TextWrapping, name.ToolTip) = (104, TextTrimming.CharacterEllipsis, TextWrapping.NoWrap, first);
            line.Children.Add(name);
            for (var k = 0; k < cells.Count; k++)
            {
                var asked = sheet.Quantities[k] > 0;
                line.Children.Add(new TextBlock { Text = cells[k], Width = 66, TextAlignment = TextAlignment.Right, FontWeight = head && asked ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Res(asked ? "TextBrush" : "MutedTextBrush") });
            }
            return line;
        }
        var grid = new StackPanel();
        void Add(StackPanel line) => grid.Children.Add(new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, grid.Children.Count == 0 ? 0 : 1, 0, 0), Padding = new Thickness(0, 6, 0, 6), Child = line });
        Add(Line("Talla", Doc.CutSizes.Names, head: true));
        foreach (var f in sheet.Fabrics.Where(f => f.Pieces > 0)) Add(Line(f.Fabric, [.. f.PerSizeMm.Select(Costing.Metres)]));
        Add(Line("Prendas", [.. sheet.Quantities.Select(q => q == 0 ? "—" : q.ToString("#,0", Es))]));
        if (sheet.Variants.Count > 1)
        {
            // Lo que cuesta cada variante (0.52): la tela suya y los otros gastos, que son los mismos.
            var each = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var v in sheet.Variants)
            {
                var cost = new TextBlock { Text = money(v.PerGarment is null && sheet.Expenses.Count == 0 ? null : (v.PerGarment ?? 0) + sheet.ExpensesPerGarment), FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(cost, Dock.Right);
                each.Children.Add(new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, each.Children.Count == 0 ? 0 : 1, 0, 0), Padding = new Thickness(0, 6, 0, 6), Child = new DockPanel { Children = { cost, new TextBlock { Text = v.Name + (v.Garments > 0 ? $", {v.Garments.ToString("#,0", Es)} {(v.Garments == 1 ? "prenda" : "prendas")}" : ""), TextTrimming = TextTrimming.CharacterEllipsis } } } });
            }
            perSize.Children.Add(Muted("Lo que cuesta cada variante"));
            perSize.Children.Add(each);
            perSize.Children.Add(Muted($"Tela de cada talla de {sheet.SizesOf}"));
        }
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
            File.WriteAllText(dialog.FileName, CostPage.Html(Doc, Costing.Of(Doc, Doc.Model.Fabrics, markers), currency.Text.Trim(), DateTime.Now), new UTF8Encoding(true));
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

/// <summary>Una tira de tela: la parte que acaba en piezas, llena; la que se tira, rayada.</summary>
internal sealed class ClothStrip : FrameworkElement
{
    private double? used;
    private Brush color = Brushes.Transparent;

    public void Show(double? usedPct, Brush brush)
    {
        (used, color) = (usedPct, brush);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (w, h) = (ActualWidth, ActualHeight);
        if (w < 4 || h < 4) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 3, 3));
        dc.DrawRectangle(Res("SegmentBackBrush"), null, new Rect(0, 0, w, h));
        if (used is double pct)
        {
            var split = w * Math.Clamp(pct, 0, 100) / 100;
            var scrap = new Pen(Res("RailSectionBrush"), 1);
            dc.PushClip(new RectangleGeometry(new Rect(split, 0, w - split, h)));
            for (var x = split - h; x < w; x += 6) dc.DrawLine(scrap, new Point(x, h), new Point(x + h, 0));
            dc.Pop();
            // Sobre el color de la ficha, para que el tono sea el mismo que en la barra de arriba.
            dc.DrawRectangle(Res("CardBrush"), null, new Rect(0, 0, split, h));
            dc.DrawRectangle(color, null, new Rect(0, 0, split, h));
        }
        dc.Pop();
    }
}

/// <summary>Barra partida en trozos, cada uno tan ancho como lo que cuesta.</summary>
internal sealed class PriceBar : FrameworkElement
{
    private IReadOnlyList<(double Amount, Brush Brush)> parts = [];

    public void Show(IReadOnlyList<(double Amount, Brush Brush)> show)
    {
        parts = show;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double gap = 2;
        var (w, h) = (ActualWidth, ActualHeight);
        if (w < 4) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 4, 4));
        var sum = parts.Sum(p => p.Amount);
        if (sum <= 0) dc.DrawRectangle(Res("SegmentBackBrush"), null, new Rect(0, 0, w, h));
        else
        {
            // Lo que cuesta muy poco también se ve: 3 px como poco.
            var free = w - gap * (parts.Count - 1);
            var widths = parts.Select(p => Math.Max(3, free * p.Amount / sum)).ToArray();
            var scale = free / widths.Sum();
            var x = 0.0;
            for (var i = 0; i < parts.Count; i++)
            {
                dc.DrawRectangle(parts[i].Brush, null, new Rect(x, 0, widths[i] * scale, h));
                x += widths[i] * scale + gap;
            }
        }
        dc.Pop();
    }
}
