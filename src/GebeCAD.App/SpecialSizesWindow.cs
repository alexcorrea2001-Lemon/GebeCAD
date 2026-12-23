using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// «Largos y a medida» (0.45): los arreglos del patrón, un largo para todas las tallas de una vez, y las tallas especiales con lo que cambia cada una.
/// Al lado se ve cómo queda la talla en la que se está escribiendo.
/// </summary>
internal sealed class SpecialSizesWindow : Window
{
    /// <summary>Un arreglo como se ve en la ventana.</summary>
    internal sealed record AlterationRow(Alteration Source, TextBox Name, List<(string Size, TextBox Box)> Measures);

    /// <summary>Una talla especial como se ve en la tabla.</summary>
    internal sealed record SizeRow(SpecialSize Source, bool IsNew, TextBox Name, ComboBox Size, List<TextBox> Amounts);

    private readonly PatternDocument doc;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string?> choosePoints;
    private readonly List<AlterationRow> alterations = [];
    private readonly List<SizeRow> sizes = [];
    private readonly StackPanel alterationList = new(), sizeTable = new(), allPart = new();
    private readonly TextBox suffix = Box("L", 60);
    private readonly List<TextBox> allAmounts = [];
    private readonly TextBlock message = Message();
    private readonly SpecialPicture picture = new() { Height = 170 };
    private readonly TextBlock shown = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private SizeRow? current;
    private bool building;

    public SpecialSizesWindow(PatternDocument doc, Func<ICommand, string?> run, Action<string?> choosePoints)
    {
        (this.doc, this.run, this.choosePoints) = (doc, run, choosePoints);
        Setup(this, "Largos y tallas a medida", Math.Min(1060, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (860, 480);
        Height = Math.Min(800, SystemParameters.WorkArea.Height - 40);

        foreach (var a in doc.Alterations) alterations.Add(RowOf(a));
        foreach (var s in doc.SpecialSizes) sizes.Add(RowOf(s, isNew: false));

        var points = Btn("Elegir puntos…", () => Points(null), "Cierra esta ventana y pasa al patrón, para hacer clic en los puntos que mueve un arreglo nuevo");
        var left = new StackPanel
        {
            Children =
            {
                Card(new StackPanel { Children = { Heading("Cómo queda"), picture, shown } }),
                Card(new StackPanel
                {
                    Children =
                    {
                        Heading("Arreglos"), alterationList,
                        new Border { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Child = points },
                        Hint("Un arreglo dice qué puntos se mueven al cambiar una medida: el largo de pierna, la cintura, la manga… Se prepara una vez y sirve para todas las tallas y clientes."),
                    },
                }),
            },
        };
        var add = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        add.Children.Add(Btn("+  Un cliente", () => AddSize(custom: true), "Una talla a medida para una persona"));
        add.Children.Add(Btn("+  Otra talla", () => AddSize(custom: false), "Una talla suelta, con el nombre que quieras"));
        var right = new StackPanel
        {
            Children =
            {
                allPart,
                Card(new StackPanel
                {
                    Children =
                    {
                        Heading("Tallas especiales"), new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 300, Content = sizeTable }, add,
                        Hint("Escribe lo que cambia: 2 son dos centímetros más; -1,5, uno y medio menos. O lo que mide el cliente, con un igual delante: =76. Después salen en la orden, la marcada, el plotter y el costo como las demás."),
                    },
                }),
            },
        };
        var columns = new Grid { Margin = new Thickness(20, 16, 14, 0), ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(320) }, new ColumnDefinition { Width = new GridLength(16) }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } } };
        Grid.SetColumn(right, 2);
        columns.Children.Add(left);
        columns.Children.Add(right);

        var ok = PrimaryBtn("Guardar", () =>
        {
            if (Apply()) Close();
        });
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        var foot = new DockPanel { Margin = new Thickness(20, 10, 20, 14) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, cancel } };
        DockPanel.SetDock(buttons, Dock.Right);
        foot.Children.Add(buttons);
        (message.Margin, message.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Center);
        foot.Children.Add(message);
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel { Children = { foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = columns } } };
        Build();
    }

    internal IReadOnlyList<SizeRow> Sizes => sizes;
    internal IReadOnlyList<AlterationRow> Alterations => alterations;
    internal string Says => message.Text;

    // ---------- Arreglos ----------

    private AlterationRow RowOf(Alteration a)
    {
        var name = Box(a.Name);
        name.LostKeyboardFocus += (_, _) => Build(); // las columnas de la tabla llevan su nombre
        var measures = new List<(string, TextBox)>();
        foreach (var size in doc.Sizes.Names)
        {
            var box = Box(a.Measures.TryGetValue(size, out var mm) ? Units.Format(mm) : "", 56);
            System.Windows.Automation.AutomationProperties.SetName(box, $"{a.Name}: lo que mide la talla {size}");
            box.TextChanged += (_, _) => Refresh();
            measures.Add((size, box));
        }
        return new AlterationRow(a, name, measures);
    }

    private void Points(string? alteration)
    {
        if (!Apply()) return;
        Close();
        choosePoints(alteration);
    }

    private void RemoveAlteration(AlterationRow row)
    {
        var at = alterations.IndexOf(row);
        alterations.RemoveAt(at);
        foreach (var s in sizes) s.Amounts.RemoveAt(at);
        Build();
    }

    private UIElement AlterationPart(AlterationRow row)
    {
        var a = row.Source;
        var pieces = doc.Pieces.Count(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId)).Any(id => doc.FindLine(id)?.PointIds.Any(a.Points.ContainsKey) == true));
        var remove = Btn("✕", () => RemoveAlteration(row), "Quitar este arreglo");
        remove.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(remove, Dock.Right);
        Detach(row.Name);
        var head = new DockPanel { Children = { remove, row.Name } };
        var points = Btn("Sus puntos…", () => Points(row.Name.Text.Trim()), "Cierra esta ventana y pasa al patrón, para ver y cambiar los puntos que mueve");
        points.Padding = new Thickness(8, 3, 8, 3);
        var what = new TextBlock
        {
            Text = a.Points.Count == 0 ? "Todavía no mueve ningún punto" : $"{(a.Points.Count == 1 ? "1 punto" : $"{a.Points.Count} puntos")} en {(pieces == 1 ? "1 pieza" : $"{pieces} piezas")}",
            FontSize = 12, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        };
        var grid = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (size, box) in row.Measures)
        {
            Detach(box);
            grid.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 4, 4), Children = { new TextBlock { Text = size, FontSize = 12, Foreground = Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center }, box } });
        }
        var measures = new Expander
        {
            Header = new TextBlock { Text = "Medidas de cada talla", FontSize = 12 }, IsExpanded = a.Measures.Count > 0, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0),
            ToolTip = "Lo que mide en cada talla. Solo hace falta para escribir la medida del cliente con un igual", Content = grid,
        };
        return new Border
        {
            BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 8), Margin = new Thickness(0, 0, 0, 8),
            Child = new StackPanel { Children = { head, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { what, points } }, measures } },
        };
    }

    // ---------- Tallas ----------

    private SizeRow RowOf(SpecialSize s, bool isNew)
    {
        var name = Box(s.Name, 150);
        var size = new ComboBox { ItemsSource = doc.Sizes.Names, SelectedItem = s.Size, Width = 78 };
        var row = new SizeRow(s, isNew, name, size, [.. alterations.Select(a => AmountBox(s.Amounts.GetValueOrDefault(a.Source.Name)))]);
        name.TextChanged += (_, _) => Refresh();
        size.SelectionChanged += (_, _) => Refresh();
        foreach (var box in (Control[])[name, size, .. row.Amounts]) Watch(box, row);
        return row;
    }

    private static TextBox AmountBox(double mm) => Box(mm == 0 ? "" : Units.Format(mm), 100);

    private void Watch(Control box, SizeRow row)
    {
        box.GotKeyboardFocus += (_, _) => Refresh(row);
        if (box is TextBox text) text.TextChanged += (_, _) => Refresh(row);
    }

    internal void AddSize(bool custom)
    {
        var number = 1;
        string Free() => custom ? $"Cliente {number}" : $"{doc.Sizes.BaseName} especial{(number == 1 ? "" : $" {number}")}";
        while (sizes.Any(s => string.Equals(s.Name.Text.Trim(), Free(), StringComparison.OrdinalIgnoreCase))) number++;
        var row = RowOf(new SpecialSize(Free(), doc.Sizes.BaseName, new Dictionary<string, double>()) { Custom = custom }, isNew: true);
        sizes.Add(row);
        Build();
        Refresh(row);
        row.Name.Focus();
        row.Name.SelectAll();
    }

    /// <summary>El largo escrito arriba, en todas las tallas. Las que ya lo tenían toman lo nuevo.</summary>
    internal void AddToAll(string letter, params string[] amounts)
    {
        if (letter.Length > 0) suffix.Text = letter;
        for (var i = 0; i < Math.Min(amounts.Length, allAmounts.Count); i++) allAmounts[i].Text = amounts[i];
        try
        {
            if (suffix.Text.Trim().Length == 0) throw new ArgumentException("Escribe qué se añade al nombre de la talla, por ejemplo «L».");
            if (allAmounts.All(b => b.Text.Trim().Length == 0)) throw new ArgumentException("Escribe cuánto cambia, por ejemplo 5 o -5.");
            foreach (var size in doc.Sizes.Names)
            {
                var name = $"{size} {suffix.Text.Trim()}";
                var row = sizes.FirstOrDefault(s => string.Equals(s.Name.Text.Trim(), name, StringComparison.OrdinalIgnoreCase));
                if (row is null) sizes.Add(row = RowOf(new SpecialSize(name, size, new Dictionary<string, double>()), isNew: true));
                row.Size.SelectedItem = size;
                for (var i = 0; i < alterations.Count; i++) row.Amounts[i].Text = allAmounts[i].Text.Trim();
                current = row;
            }
            Build();
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
    }

    private void Build()
    {
        if (building) return;
        building = true;
        alterationList.Children.Clear();
        foreach (var a in alterations) alterationList.Children.Add(AlterationPart(a));

        // Un largo para todas.
        allPart.Children.Clear();
        if (alterations.Count > 0)
        {
            var typed = allAmounts.Select(b => b.Text).ToArray();
            allAmounts.Clear();
            Detach(suffix);
            var fields = new WrapPanel { Children = { Field("Se añade al nombre", suffix, 130) } };
            for (var i = 0; i < alterations.Count; i++)
            {
                var box = Box(i < typed.Length ? typed[i] : "", 78);
                allAmounts.Add(box);
                fields.Children.Add(Field($"{alterations[i].Name.Text} ({Units.Symbol})", box, 130));
            }
            var all = Btn("Añadir a todas las tallas", () => AddToAll(""), "Hace una talla con ese largo de cada talla de la tabla: 36 L, 38 L, 40 L…");
            all.HorizontalAlignment = HorizontalAlignment.Left;
            allPart.Children.Add(Card(new StackPanel { Children = { Heading("Un largo para todas las tallas"), fields, all, Hint("Por ejemplo, C con -5 para el corto y L con 5 para el largo.") } }));
        }

        // La tabla.
        sizeTable.Children.Clear();
        StackPanel Line() => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        if (sizes.Count == 0) sizeTable.Children.Add(Hint(alterations.Count == 0 ? "Prepara antes un arreglo, a la izquierda." : "Todavía no hay ninguna. Añade un largo a todas las tallas, o un cliente."));
        else
        {
            var head = Line();
            foreach (var (text, width) in new[] { ("Nombre", 154.0), ("De la talla", 82.0) }.Concat(alterations.Select(a => (a.Name.Text, 104.0))))
                head.Children.Add(new TextBlock { Text = text, ToolTip = text, Width = width, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0, 0, 6, 3), VerticalAlignment = VerticalAlignment.Bottom });
            sizeTable.Children.Add(head);
        }
        foreach (var row in sizes)
        {
            while (row.Amounts.Count < alterations.Count)
            {
                var box = AmountBox(0);
                Watch(box, row);
                row.Amounts.Add(box);
            }
            var line = Line();
            foreach (var box in (Control[])[row.Name, row.Size, .. row.Amounts])
            {
                Detach(box);
                box.Margin = new Thickness(0, 0, 4, 0);
                line.Children.Add(box);
            }
            var remove = Btn("✕", () =>
            {
                sizes.Remove(row);
                if (current == row) current = null;
                Build();
            }, "Quitar esta talla");
            line.Children.Add(remove);
            for (var i = 0; i < row.Amounts.Count; i++) System.Windows.Automation.AutomationProperties.SetName(row.Amounts[i], $"{row.Source.Name}: {alterations[i].Name.Text}");
            sizeTable.Children.Add(line);
        }
        building = false;
        Refresh();
    }

    private static void Detach(FrameworkElement e)
    {
        if (e.Parent is Panel p) p.Children.Remove(e);
    }

    // ---------- Leer, enseñar y guardar ----------

    private (IReadOnlyList<Alteration> Alterations, IReadOnlyList<SpecialSize> Sizes, Dictionary<string, string> Renamed) Read()
    {
        var all = alterations.Select(r =>
        {
            var measures = new Dictionary<string, double>();
            foreach (var (size, box) in r.Measures)
            {
                if (box.Text.Trim().Length == 0) continue;
                if (!Units.TryParse(box.Text, out var mm)) throw new ArgumentException($"{r.Name.Text}: lo que mide la talla {size} no es un número.");
                measures[size] = mm;
            }
            return r.Source with { Name = r.Name.Text.Trim(), Measures = measures };
        }).ToArray();
        if (all.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length) throw new ArgumentException("Hay dos arreglos con el mismo nombre.");
        var renamed = new Dictionary<string, string>();
        var list = sizes.Select(r =>
        {
            var size = (string)r.Size.SelectedItem;
            var amounts = new Dictionary<string, double>();
            for (var i = 0; i < all.Length; i++) amounts[all[i].Name] = SpecialSizes.ParseAmount(r.Amounts[i].Text, all[i], size);
            var name = r.Name.Text.Trim();
            if (!r.IsNew && name != r.Source.Name) renamed[r.Source.Name] = name;
            return r.Source with { Name = name, Size = size, Amounts = amounts };
        }).ToArray();
        return (all, list, renamed);
    }

    /// <summary>Enseña la talla en la que se está escribiendo, encima de la talla de la que sale.</summary>
    private void Refresh(SizeRow? row = null)
    {
        if (building) return;
        if (row is not null) current = row;
        current ??= sizes.Count > 0 ? sizes[0] : null;
        Note(message, "");
        try
        {
            var (all, list, _) = Read();
            if (SpecialSizes.Validate(doc, all, list) is { } wrong) throw new ArgumentException(wrong);
            var at = current is null ? -1 : sizes.IndexOf(current);
            if (at < 0)
            {
                picture.Show([]);
                shown.Text = "Aquí se ve la talla en la que estés escribiendo.";
                return;
            }
            var copy = doc.CloneForPreview();
            new SetSpecialSizesCommand(all, list).Do(copy);
            var (own, special) = (copy.ForSize(copy.TableSizeOf(copy.Sizes.Count + at)), copy.ForSize(copy.Sizes.Count + at));
            picture.Show([.. copy.PiecesOnTable.Select(p => (Before: own.PieceCutLine(own.FindPiece(p.Id)!), After: special.PieceCutLine(special.FindPiece(p.Id)!))).Where(p => !p.Before.SequenceEqual(p.After))]);
            shown.Text = $"{list[at].Name}: talla {list[at].Size}, {SpecialSizes.Describe(copy.SpecialSizes[at])}. La raya discontinua es la talla {list[at].Size}.";
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
    }

    internal bool Apply()
    {
        try
        {
            var (all, list, renamed) = Read();
            if (run(new SetSpecialSizesCommand(all, list, renamed)) is { } error) throw new ArgumentException(error);
            return true;
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
            return false;
        }
    }
}

/// <summary>Las piezas que cambian en una talla especial: la de siempre, discontinua, y encima la nueva.</summary>
internal sealed class SpecialPicture : FrameworkElement
{
    private (IReadOnlyList<Vec2> Before, IReadOnlyList<Vec2> After)[] pieces = [];

    public void Show((IReadOnlyList<Vec2> Before, IReadOnlyList<Vec2> After)[] now)
    {
        pieces = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 40 || ActualHeight < 40) return;
        if (pieces.Length == 0)
        {
            var text = new FormattedText("No cambia ninguna pieza", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13, Res("MutedTextBrush"), 1);
            dc.DrawText(text, new Point((ActualWidth - text.Width) / 2, (ActualHeight - text.Height) / 2));
            return;
        }
        const double air = 18;
        var boxes = pieces.Select(p => p.Before.Concat(p.After).ToArray()).Select(v => (Min: new Vec2(v.Min(x => x.X), v.Min(x => x.Y)), Max: new Vec2(v.Max(x => x.X), v.Max(x => x.Y)))).ToArray();
        var wide = boxes.Sum(b => b.Max.X - b.Min.X);
        var tall = boxes.Max(b => b.Max.Y - b.Min.Y);
        var k = Math.Min((ActualWidth - air * (pieces.Length + 1)) / Math.Max(wide, 1), (ActualHeight - 12) / Math.Max(tall, 1));
        if (k <= 0) return;
        var x = (ActualWidth - wide * k - air * (pieces.Length - 1)) / 2;
        var before = new Pen(Res("MutedTextBrush"), 1.2) { DashStyle = new DashStyle([4, 3], 0) };
        var after = new Pen(Res("AccentBrush"), 1.8);
        for (var i = 0; i < pieces.Length; i++)
        {
            var (min, max) = boxes[i];
            var (left, bottom) = (x, ActualHeight / 2 + (max.Y - min.Y) * k / 2);
            void Draw(IReadOnlyList<Vec2> shape, Pen pen, Brush? fill)
            {
                Point At(Vec2 v) => new(left + (v.X - min.X) * k, bottom - (v.Y - min.Y) * k);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(At(shape[0]), true, true);
                    ctx.PolyLineTo([.. shape.Skip(1).Select(At)], true, false);
                }
                dc.DrawGeometry(fill, pen, g);
            }
            Draw(pieces[i].After, after, Res("SegmentBackBrush"));
            Draw(pieces[i].Before, before, null);
            x += (max.X - min.X) * k + air;
        }
    }
}
