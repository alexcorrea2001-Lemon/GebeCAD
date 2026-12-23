using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// «Largos y a medida» (0.45). Arriba, los arreglos del patrón, cada uno con su color. A la izquierda, un cuadro de tallas por largos y las fichas de los
/// clientes. A la derecha, la prenda de la talla elegida, con lo que se mueve en cada sitio, y sus medidas para cambiarlas viéndolo.
/// </summary>
internal sealed class SpecialSizesWindow : Window
{
    /// <summary>Un arreglo, como está ahora en la ventana.</summary>
    internal sealed class Fix(Alteration source, int color)
    {
        public Alteration Source { get; } = source;
        public Color Color { get; } = Colors[color % Colors.Length];
        public string Name { get; set; } = source.Name;
        public Dictionary<string, double> Measures { get; } = new(source.Measures);
        public Alteration Made => Source with { Name = Name.Trim(), Measures = Measures };

        // Se ven igual de bien sobre blanco que sobre gris oscuro.
        private static readonly Color[] Colors = [Rgb(0xD9, 0x7B, 0x29), Rgb(0x8E, 0x62, 0xCC), Rgb(0x1F, 0x9A, 0x8F), Rgb(0xD0, 0x55, 0x86), Rgb(0x6B, 0x97, 0x35), Rgb(0xC4, 0x58, 0x48)];
        private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
    }

    /// <summary>Una talla especial, como está ahora en la ventana. Con <c>Suffix</c>, es de un largo; sin él, de un cliente.</summary>
    internal sealed class Item(SpecialSize source, bool isNew)
    {
        public SpecialSize Source { get; } = source;
        public bool IsNew { get; } = isNew;
        public string? Suffix { get; set; } = SpecialSizes.SuffixOf(source);
        public string Own { get; set; } = source.Name;
        public string Size { get; set; } = source.Size;
        public Dictionary<Fix, double> Amounts { get; } = [];
        public string Name => Suffix is { } s ? $"{Size} {s.Trim()}" : Own.Trim();
        public SpecialSize Made => Source with { Name = Name, Size = Size, Amounts = Amounts.ToDictionary(a => a.Key.Name.Trim(), a => a.Value) };
    }

    private readonly PatternDocument doc;
    private readonly Func<ICommand, string?> run;
    private readonly Action<string?> choosePoints;
    private readonly List<Fix> fixes = [];
    private readonly List<Item> items = [];

    private readonly WrapPanel fixStrip = new();
    private readonly StackPanel lengths = new(), people = new(), detail = new();
    private readonly SpecialPicture picture = new() { MinHeight = 90 };
    private readonly TextBlock title = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock subtitle = new() { FontSize = 12.5, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock message = Message();
    private readonly Dictionary<TextBox, string> wrong = [];

    /// <summary>Lo que hay que poner al día en lo que ya se ve al escribir, sin rehacerlo.</summary>
    private readonly List<Action> live = [];

    private Item? current;
    private Fix? open;
    private bool onlyThis;
    private bool filling;

    public SpecialSizesWindow(PatternDocument doc, Func<ICommand, string?> run, Action<string?> choosePoints)
    {
        (this.doc, this.run, this.choosePoints) = (doc, run, choosePoints);
        Setup(this, "Largos y tallas a medida", Math.Min(1140, SystemParameters.WorkArea.Width - 30));
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (900, 520);
        Height = Math.Min(780, SystemParameters.WorkArea.Height - 40);

        foreach (var a in doc.Alterations) fixes.Add(new Fix(a, fixes.Count));
        foreach (var s in doc.SpecialSizes)
        {
            var item = new Item(s, isNew: false);
            foreach (var f in fixes) item.Amounts[f] = s.Amounts.GetValueOrDefault(f.Source.Name);
            items.Add(item);
        }
        current = items.FirstOrDefault(i => i.Suffix is not null && i.Size == doc.Sizes.BaseName) ?? items.FirstOrDefault();

        // Arriba, los arreglos: de ellos sale todo lo demás.
        var add = Btn("+  Preparar un arreglo", () => Points(null), "Pasa al patrón para hacer clic en los puntos que se mueven al cambiar una medida");
        add.VerticalAlignment = VerticalAlignment.Top;
        var strip = new DockPanel();
        DockPanel.SetDock(add, Dock.Right);
        var name = BigTitle("Arreglos");
        (name.Margin, name.VerticalAlignment) = (new Thickness(0, 5, 18, 0), VerticalAlignment.Top);
        strip.Children.Add(add);
        strip.Children.Add(name);
        strip.Children.Add(fixStrip);
        var band = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 14, 18, 8), Child = strip };

        var left = new StackPanel { Margin = new Thickness(24, 18, 20, 12), Children = { lengths, people } };
        // A la derecha, la talla elegida: el dibujo ocupa lo que sobre.
        var head = new StackPanel { Children = { title, subtitle } };
        var sheet = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition(), new RowDefinition { Height = GridLength.Auto } } };
        var values = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 300, Content = detail };
        picture.Margin = new Thickness(0, 10, 0, 10);
        Grid.SetRow(picture, 1);
        Grid.SetRow(values, 2);
        sheet.Children.Add(head);
        sheet.Children.Add(picture);
        sheet.Children.Add(values);
        var side = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(22, 16, 22, 10), Child = sheet };
        var columns = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 440 }, new ColumnDefinition { Width = new GridLength(400) } } };
        Grid.SetColumn(side, 1);
        columns.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = left });
        columns.Children.Add(side);

        var ok = PrimaryBtn("Guardar", () =>
        {
            if (Apply()) Close();
        });
        var cancel = Btn("Cancelar", Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        var foot = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, cancel } };
        DockPanel.SetDock(buttons, Dock.Right);
        foot.Children.Add(buttons);
        (message.Margin, message.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Center);
        foot.Children.Add(message);
        var bottom = new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 22, 12), Child = foot };
        DockPanel.SetDock(band, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = fixes.Count == 0 ? Welcome() : new DockPanel { Children = { band, bottom, columns } };
        if (current is null && fixes.Count > 0) open = fixes[0];
        Build();
    }

    // ---------- Para la prueba de humo ----------

    internal IReadOnlyList<Item> Items => items;
    internal string Says => message.Text;

    /// <summary>Casillas de lo que cambia y de lo que mide, en el orden de los arreglos.</summary>
    internal List<TextBox> ChangeBoxes { get; } = [];
    internal List<TextBox> MeasureBoxes { get; } = [];
    internal TextBox? NameBox { get; private set; }

    internal void Choose(string name)
    {
        (current, open) = (items.First(i => i.Name == name), null);
        Build();
    }

    internal void OpenFix(int index, params (string Size, string Measure)[] measures)
    {
        open = fixes[index];
        foreach (var (size, text) in measures) open.Measures[size] = Units.TryParse(text, out var mm) ? mm : 0;
        Build();
    }

    // ---------- Cambiar lo que hay ----------

    /// <summary>Un largo nuevo para todas las tallas, todavía sin medidas.</summary>
    internal void AddLength(string? suffix = null)
    {
        var used = items.Select(i => i.Suffix?.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        suffix ??= new[] { "C", "L", "XL", "XC" }.Concat(Enumerable.Range(2, 50).Select(n => $"L{n}")).First(s => !used.Contains(s) && doc.Sizes.Names.All(n => !string.Equals(n, s, StringComparison.OrdinalIgnoreCase)));
        foreach (var size in doc.Sizes.Names) Add(size, suffix);
        (current, open, onlyThis) = (items.First(i => i.Suffix == suffix && i.Size == doc.Sizes.BaseName), null, false);
        Build();
        FocusFirst();
    }

    private Item Add(string size, string? suffix, string own = "", bool custom = false)
    {
        var item = new Item(new SpecialSize(suffix is null ? own : $"{size} {suffix}", size, new Dictionary<string, double>()) { Custom = custom }, isNew: true) { Suffix = suffix };
        foreach (var f in fixes) item.Amounts[f] = 0;
        items.Add(item);
        return item;
    }

    internal void AddPerson()
    {
        var number = 1;
        while (items.Any(i => string.Equals(i.Name, $"Cliente {number}", StringComparison.OrdinalIgnoreCase))) number++;
        (current, open) = (Add(doc.Sizes.BaseName, null, $"Cliente {number}", custom: true), null);
        Build();
        NameBox?.Focus();
        NameBox?.SelectAll();
    }

    private void FocusFirst()
    {
        if (ChangeBoxes.Count == 0) return;
        ChangeBoxes[0].Focus();
        ChangeBoxes[0].SelectAll();
    }

    private void Remove(params Item[] which)
    {
        foreach (var i in which) items.Remove(i);
        if (current is not null && !items.Contains(current)) current = items.FirstOrDefault(i => i.Suffix == which[0].Suffix) ?? items.FirstOrDefault();
        if (current is null) open = fixes.FirstOrDefault();
        Build();
    }

    private void Points(string? alteration)
    {
        if (!Apply()) return;
        Close();
        choosePoints(alteration);
    }

    // ---------- Dibujar la ventana ----------

    private static TextBlock Muted(string text, double size = 12) => new() { Text = text, FontSize = size, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap };

    private static Ellipse Dot(Fix f, double size = 9) => new() { Width = size, Height = size, Fill = new SolidColorBrush(f.Color), VerticalAlignment = VerticalAlignment.Center };

    private static ToggleButton Pill(ToggleButton button, object content, string? tip = null)
    {
        (button.Style, button.Content, button.ToolTip) = ((Style)Application.Current.FindResource("PlotChip"), content, tip);
        return button;
    }

    private static Button Quiet(string text, Action action, string tip)
    {
        var b = new Button { Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, Content = new TextBlock { Text = text, Foreground = Res("MutedTextBrush"), FontSize = 12.5 }, ToolTip = tip };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => action();
        return b;
    }

    private void Build()
    {
        filling = true;
        live.Clear();
        wrong.Clear();
        BuildFixes();
        BuildLengths();
        BuildPeople();
        BuildDetail();
        filling = false;
        Refresh();
    }

    private void BuildFixes()
    {
        fixStrip.Children.Clear();
        foreach (var f in fixes)
        {
            var name = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13 };
            live.Add(() => name.Text = f.Name);
            var words = new StackPanel { Orientation = Orientation.Horizontal, Children = { Dot(f, 11), new Border { Width = 8 }, name } };
            var chip = Pill(new RadioButton { GroupName = "talla", IsChecked = f == open, Padding = new Thickness(12, 7, 12, 7) }, words, "Qué puntos mueve y lo que mide en cada talla");
            chip.Click += (_, _) =>
            {
                if (f == open) return;
                open = f;
                Build();
            };
            fixStrip.Children.Add(chip);
        }
    }

    /// <summary>A la derecha, un arreglo: su nombre, lo que mide en cada talla y el paso a sus puntos.</summary>
    private void BuildFix(Fix chosen)
    {
        var name = NameBox = Box(chosen.Name, 240);
        name.TextChanged += (_, _) => Typed(name, () => chosen.Name = name.Text.Trim().Length > 0 ? name.Text : throw new ArgumentException("El arreglo necesita un nombre."));
        detail.Children.Add(Field("Nombre", name));
        var measures = new WrapPanel();
        foreach (var size in doc.Sizes.Names)
        {
            var box = Box(chosen.Measures.TryGetValue(size, out var mm) ? Trimmed(mm) : "", 60);
            box.TextAlignment = TextAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(box, $"{chosen.Name}: lo que mide la talla {size}");
            box.TextChanged += (_, _) => Typed(box, () =>
            {
                if (box.Text.Trim().Length == 0) chosen.Measures.Remove(size);
                else chosen.Measures[size] = Units.TryParse(box.Text, out var typed) && typed > 0 ? typed : throw new ArgumentException($"Lo que mide la talla {size} no es un número.");
            });
            measures.Children.Add(Field(size, box, 60));
        }
        var says = Muted($"Lo que mide en cada talla ({Units.Symbol}). Si lo pones, a un cliente podrás escribirle su medida en vez de la diferencia.");
        says.Margin = new Thickness(0, 4, 0, 6);
        detail.Children.Add(says);
        detail.Children.Add(measures);
        var points = Btn("Cambiar sus puntos…", () => Points(chosen.Name.Trim()), "Pasa al patrón, con este arreglo elegido");
        var remove = Btn("Quitar el arreglo", () =>
        {
            fixes.Remove(chosen);
            foreach (var i in items) i.Amounts.Remove(chosen);
            open = current is null ? fixes.FirstOrDefault() : null;
            Build();
        }, "Lo quita de todas las tallas y clientes");
        detail.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4), Children = { points, remove } });
    }

    /// <summary>Sin ningún arreglo todavía: qué es esto, con un ejemplo dibujado, y por dónde se empieza.</summary>
    private UIElement Welcome()
    {
        var example = new SpecialPicture { Width = 330, Height = 380 };
        Vec2[] Leg(int way, double longer) => [.. new Vec2[] { new(30, -longer), new(215, -longer), new(238, 420 - longer / 2), new(250, 1000), new(52, 1000), new(44, 880), new(0, 770), new(14, 380 - longer / 2) }.Select(v => new Vec2(way * v.X, v.Y))];
        var color = new Fix(new Alteration("", new Dictionary<int, Vec2>()), 0).Color;
        SpecialPicture.Piece Example(int way) => new(Leg(way, 0), Leg(way, 60),
        [
            .. new[] { way > 0 ? 30.0 : 215, way > 0 ? 215 : 30 }.Select((at, i) => new SpecialPicture.Mark(new Vec2(way * at, -60), new Vec2(0, -60), color, i == 0 ? "5 cm" : null)),
            .. new[] { 238.0, 14 }.Select((at, i) => new SpecialPicture.Mark(new Vec2(way * at, (at > 100 ? 420 : 380) - 30), new Vec2(0, -30), color, null)),
        ]);
        example.Show([Example(1), Example(-1)]);

        StackPanel Step(string number, string what, string more)
        {
            var words = new StackPanel { Width = 330, Children = { new TextBlock { Text = what, FontWeight = FontWeights.SemiBold, FontSize = 14 }, Muted(more, 12.5) } };
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18),
                Children = { new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Res("SegmentBackBrush"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0), Child = new TextBlock { Text = number, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }, words },
            };
        }
        var go = PrimaryBtn("Preparar el primer arreglo", () => Points(null), "Pasa al patrón para hacer clic en los puntos que se mueven");
        var cancel = Btn("Ahora no", Close);
        cancel.IsCancel = true;
        var head = new TextBlock { Text = "Un corto, un largo o la talla de un cliente", FontSize = 22, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 20) };
        var right = new StackPanel
        {
            Width = 380, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(48, 0, 0, 0),
            Children =
            {
                head,
                Step("1", "Prepara un arreglo", "Dices qué puntos se mueven al cambiar una medida: en el largo de pierna, el bajo entero y la rodilla la mitad."),
                Step("2", "Di cuánto cambia", "5 cm más para el largo de todas las tallas, o lo que necesite cada cliente."),
                Step("3", "Úsalas como cualquier talla", "Salen en la orden, la marcada, el plotter y el costo."),
                new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { go, cancel } },
            },
        };
        return new Border { Background = Res("CardBrush"), Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { example, right } } };
    }

    private static TextBlock BigTitle(string text) => new() { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold };

    /// <summary>El cuadro: cada fila, un largo; cada columna, una talla.</summary>
    private void BuildLengths()
    {
        lengths.Children.Clear();
        lengths.Children.Add(BigTitle("Largos"));
        lengths.Children.Add(Muted("Corto, largo… de cada talla. Lo que cambies vale para toda la fila."));
        var names = doc.Sizes.Names;
        var groups = items.Where(i => i.Suffix is not null).GroupBy(i => i.Suffix!, StringComparer.OrdinalIgnoreCase).ToArray();
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        foreach (var _ in names) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = names.Count > 7 ? new GridLength(70) : new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        void Put(UIElement e, int row, int column, int span = 1)
        {
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            Grid.SetColumnSpan(e, span);
            grid.Children.Add(e);
        }
        if (groups.Length > 0)
            for (var k = 0; k < names.Count; k++)
                Put(new TextBlock { Text = names[k], FontSize = 12.5, FontWeight = k == doc.Sizes.BaseIndex ? FontWeights.Bold : FontWeights.Normal, Foreground = Res(k == doc.Sizes.BaseIndex ? "TextBrush" : "MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 6, 6), ToolTip = k == doc.Sizes.BaseIndex ? "Talla base" : null }, 0, k + 1);
        for (var g = 0; g < groups.Length; g++)
        {
            Item[] mine = [.. groups[g]];
            var row = 1 + g * 2;
            var letter = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(3, 0, 3, 0) };
            live.Add(() => letter.Text = mine[0].Suffix);
            Put(new Border { Background = Res("SegmentBackBrush"), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 10, 6), MinHeight = 34, Child = letter }, row, 0);
            for (var k = 0; k < names.Count; k++)
            {
                var size = names[k];
                if (mine.FirstOrDefault(i => i.Size == size) is not { } item)
                {
                    var suffix = mine[0].Suffix;
                    var back = Quiet("+", () =>
                    {
                        var made = Add(size, suffix);
                        foreach (var (f, mm) in mine[0].Amounts) made.Amounts[f] = mm;
                        current = made;
                        Build();
                    }, $"Hacer también la {size} {suffix}");
                    (back.Margin, back.HorizontalContentAlignment) = (new Thickness(0, 0, 6, 6), HorizontalAlignment.Center);
                    Put(back, row, k + 1);
                    continue;
                }
                var text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = item == current && open is null ? FontWeights.SemiBold : FontWeights.Normal };
                live.Add(() => text.Text = item.Name);
                var pill = Pill(new RadioButton { GroupName = "talla", IsChecked = item == current && open is null, MinHeight = 34, Padding = new Thickness(4, 5, 4, 5) }, text);
                pill.Click += (_, _) => Select(item);
                Put(pill, row, k + 1);
            }
            var remove = Quiet("✕", () => Remove(mine), $"Quitar el largo {mine[0].Suffix} de todas las tallas");
            remove.Margin = new Thickness(0, 0, 0, 6);
            Put(remove, row, names.Count + 1);
            var says = Changes(mine);
            says.Margin = new Thickness(0, 0, 0, 14);
            Put(says, row + 1, 1, names.Count);
        }
        if (groups.Length > 0) lengths.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = names.Count > 7 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = grid });
        var add = Btn(groups.Length == 0 ? "+  Hacer un corto o un largo" : "+  Otro largo", () => AddLength(), "Hace una talla más con ese largo de cada talla de la tabla");
        (add.HorizontalAlignment, add.Margin, add.IsEnabled) = (HorizontalAlignment.Left, new Thickness(0, groups.Length == 0 ? 12 : 0, 0, 0), fixes.Count > 0);
        lengths.Children.Add(add);
    }

    /// <summary>Lo que cambia, con el color de cada arreglo: «● +5 cm  ● −2 cm».</summary>
    private WrapPanel Changes(IReadOnlyList<Item> which)
    {
        var panel = new WrapPanel();
        live.Add(() =>
        {
            panel.Children.Clear();
            foreach (var f in fixes)
            {
                var all = which.Select(i => i.Amounts.GetValueOrDefault(f)).Distinct().ToArray();
                if (all is [0]) continue;
                panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), Children = { Dot(f, 8), new Border { Width = 6 }, Muted(all.Length > 1 ? $"{f.Name}: según la talla" : $"{Signed(all[0])} {Units.Symbol} de {f.Name}", 12.5) } });
            }
            if (panel.Children.Count == 0) panel.Children.Add(Muted("Todavía no cambia nada", 12.5));
        });
        return panel;
    }

    private static string Signed(double mm) => (mm < 0 ? "−" : "+") + Trimmed(Math.Abs(mm));

    /// <summary>La medida sin ceros de sobra: 5, 2,5.</summary>
    private static string Trimmed(double mm)
    {
        var text = Units.Format(mm);
        return text.Contains(',') ? text.TrimEnd('0').TrimEnd(',') : text;
    }

    private void BuildPeople()
    {
        people.Children.Clear();
        var heading = BigTitle("Clientes");
        heading.Margin = new Thickness(0, 26, 0, 0);
        people.Children.Add(heading);
        people.Children.Add(Muted("Una talla para una persona, con lo que hay que cambiarle."));
        var cards = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var item in items.Where(i => i.Suffix is null))
        {
            var name = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis };
            var size = Muted("");
            var initials = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            live.Add(() =>
            {
                (name.Text, size.Text) = (item.Name, $"Talla {item.Size}");
                initials.Text = string.Concat(item.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpper(w[0], CultureInfo.CurrentCulture)));
            });
            var words = new StackPanel { Margin = new Thickness(11, 0, 0, 0), Children = { name, size } };
            var row = new DockPanel { Children = { new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = Res("SegmentBackBrush"), VerticalAlignment = VerticalAlignment.Top, Child = initials }, words } };
            var says = Changes([item]);
            says.Margin = new Thickness(0, 8, 0, 0);
            var card = Pill(new RadioButton { GroupName = "talla", IsChecked = item == current && open is null, Width = 226, Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top }, new StackPanel { Children = { row, says } });
            card.Click += (_, _) => Select(item);
            cards.Children.Add(card);
        }
        people.Children.Add(cards);
        var add = Btn("+  Un cliente", AddPerson, "Una talla a medida para una persona");
        (add.HorizontalAlignment, add.IsEnabled) = (HorizontalAlignment.Left, fixes.Count > 0);
        people.Children.Add(add);
    }

    private void Select(Item item)
    {
        if (item == current && open is null) return;
        if (current?.Suffix != item.Suffix) onlyThis = false;
        (current, open) = (item, null);
        Build();
    }

    /// <summary>A la derecha: el nombre y las medidas de la talla elegida.</summary>
    private void BuildDetail()
    {
        detail.Children.Clear();
        ChangeBoxes.Clear();
        MeasureBoxes.Clear();
        NameBox = null;
        if (open is { } fix)
        {
            BuildFix(fix);
            return;
        }
        if (current is not { } item) return;
        var group = item.Suffix is { } suffix ? items.Where(i => string.Equals(i.Suffix, suffix, StringComparison.OrdinalIgnoreCase)).ToArray() : [item];

        var top = new WrapPanel();
        if (item.Suffix is not null)
        {
            var letter = NameBox = Box(item.Suffix, 90);
            letter.TextChanged += (_, _) => Typed(letter, () =>
            {
                if (letter.Text.Trim().Length == 0) throw new ArgumentException("Escribe qué se añade al nombre de la talla, por ejemplo «L».");
                foreach (var i in group) i.Suffix = letter.Text.Trim();
            });
            top.Children.Add(Field("Se añade a la talla", letter, 126));
            var all = Pill(new RadioButton { GroupName = "alcance", IsChecked = !onlyThis }, "Toda la fila", "Lo que cambies vale para este largo en todas las tallas");
            var one = Pill(new RadioButton { GroupName = "alcance", IsChecked = onlyThis }, $"Solo la {item.Name}", "Lo que cambies vale solo para esta talla");
            live.Add(() => one.Content = $"Solo la {item.Name}");
            all.Checked += (_, _) => onlyThis = false;
            one.Checked += (_, _) => onlyThis = true;
            all.Margin = one.Margin = new Thickness(0, 0, 6, 0);
            top.Children.Add(Field("Los cambios son para", new StackPanel { Orientation = Orientation.Horizontal, Children = { all, one } }));
        }
        else
        {
            var name = NameBox = Box(item.Own, 200);
            name.TextChanged += (_, _) => Typed(name, () => item.Own = name.Text.Trim().Length > 0 ? name.Text : throw new ArgumentException("Escribe el nombre del cliente."));
            top.Children.Add(Field("Nombre", name, 210));
            var size = new ComboBox { ItemsSource = doc.Sizes.Names, SelectedItem = item.Size, Width = 90 };
            size.SelectionChanged += (_, _) =>
            {
                if (filling || size.SelectedItem is not string chosen) return;
                item.Size = chosen;
                Build();
            };
            top.Children.Add(Field("Sale de la talla", size, 110));
        }
        detail.Children.Add(top);

        foreach (var f in fixes)
        {
            var own = f.Measures.TryGetValue(item.Size, out var known) ? known : (double?)null;
            var change = Box(item.Amounts[f] == 0 ? "" : Trimmed(item.Amounts[f]), 66);
            change.TextAlignment = TextAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(change, $"{f.Name}: lo que cambia");
            var measure = own is double m ? Box(Trimmed(m + item.Amounts[f]), 66) : null;
            void Set(double mm)
            {
                foreach (var i in item.Suffix is null || onlyThis ? [item] : group) i.Amounts[f] = mm;
            }
            void Fill(TextBox box, string text)
            {
                filling = true;
                box.Text = text;
                filling = false;
                wrong.Remove(box);
            }
            change.TextChanged += (_, _) => Typed(change, () =>
            {
                Set(SpecialSizes.ParseAmount(change.Text, f.Made, item.Size));
                if (measure is not null) Fill(measure, Trimmed(own!.Value + item.Amounts[f]));
            });
            void Step(double by)
            {
                var mm = Math.Round(item.Amounts[f] + by, 6);
                Set(mm);
                Fill(change, mm == 0 ? "" : Trimmed(mm));
                if (measure is not null) Fill(measure, Trimmed(own!.Value + mm));
                Refresh();
            }
            RepeatButton Key(string text, double by)
            {
                var key = new RepeatButton { Content = text, Width = 30, Delay = 400, Interval = 90, ToolTip = $"{(by > 0 ? "Medio centímetro más" : "Medio centímetro menos")}", Focusable = false };
                System.Windows.Automation.AutomationProperties.SetName(key, $"{f.Name}: {key.ToolTip}");
                key.Click += (_, _) => Step(by);
                return key;
            }
            ChangeBoxes.Add(change);
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var e in new UIElement[] { Key("−", -5), new Border { Width = 4 }, change, new Border { Width = 4 }, Key("+", 5) }) line.Children.Add(e);
            line.Children.Add(new TextBlock { Text = Units.Symbol, Foreground = Res("MutedTextBrush"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var name = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 8, 0) };
            live.Add(() => name.Text = f.Name);
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(line, Dock.Right);
            row.Children.Add(line);
            row.Children.Add(Dot(f, 10));
            row.Children.Add(name);
            detail.Children.Add(row);
            if (measure is null) continue;
            measure.TextAlignment = TextAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(measure, $"{f.Name}: lo que mide");
            measure.TextChanged += (_, _) => Typed(measure, () =>
            {
                if (!Units.TryParse(measure.Text, out var typed) || typed <= 0) throw new ArgumentException($"{f.Name}: lo que mide no es un número.");
                Set(Math.Round(typed - own!.Value, 6));
                Fill(change, item.Amounts[f] == 0 ? "" : Trimmed(item.Amounts[f]));
            });
            MeasureBoxes.Add(measure);
            var says = Muted($"La {item.Size} mide {Trimmed(own!.Value)}. {(item.Suffix is null ? "El cliente mide" : "Esta mide")}", 12.5);
            (says.VerticalAlignment, says.Margin) = (VerticalAlignment.Center, new Thickness(0, 0, 8, 0));
            detail.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 4),
                Children = { says, measure, new Border { Width = 34 }, new TextBlock { Text = Units.Symbol, Foreground = Res("MutedTextBrush"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } },
            });
        }
        if (item.Suffix is null && fixes.Count > 0 && MeasureBoxes.Count == 0) detail.Children.Add(Hint("Para escribir lo que mide el cliente en vez de la diferencia, elige arriba el arreglo y pon lo que mide cada talla."));
        var remove = Quiet(item.Suffix is null ? "Quitar este cliente" : $"Quitar solo la {item.Name}", () => Remove(item), "Se quita también de la orden y de la marcada al guardar");
        (remove.HorizontalAlignment, remove.Margin) = (HorizontalAlignment.Left, new Thickness(-10, 8, 0, 0));
        detail.Children.Add(remove);
    }

    // ---------- Leer, enseñar y guardar ----------

    /// <summary>Algo se ha escrito: se guarda si vale y, si no, se dice por qué y no se deja guardar la ventana.</summary>
    private void Typed(TextBox box, Action read)
    {
        if (filling) return;
        try
        {
            read();
            wrong.Remove(box);
        }
        catch (ArgumentException e)
        {
            wrong[box] = e.Message;
        }
        Refresh();
    }

    private (IReadOnlyList<Alteration> Alterations, IReadOnlyList<SpecialSize> Sizes) Read()
    {
        if (wrong.Count > 0) throw new ArgumentException(wrong.Values.First());
        Alteration[] all = [.. fixes.Select(f => f.Made)];
        if (all.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length) throw new ArgumentException("Hay dos arreglos con el mismo nombre.");
        SpecialSize[] list = [.. items.Select(i => i.Made)];
        return SpecialSizes.Validate(doc, all, list) is { } error ? throw new ArgumentException(error) : (all, list);
    }

    private void Refresh()
    {
        if (filling) return;
        foreach (var update in live) update();
        Note(message, "");
        (title.Text, subtitle.Text) = open is { } f ? (f.Name, "Con 5 cm más. Cada flecha dice qué parte de ellos se mueve ese punto.")
            : current is { } c ? (c.Name, $"Sale de la talla {c.Size}, que es la raya discontinua.") : ("", "");
        try
        {
            var (all, list) = Read();
            var copy = doc.CloneForPreview();
            // Un arreglo se enseña con una talla de prueba, 5 cm más grande que la base.
            if (open is { } shown) list = [new SpecialSize("prueba", copy.Sizes.BaseName, new Dictionary<string, double> { [shown.Name.Trim()] = TryMm })];
            else if (current is null) return;
            new SetSpecialSizesCommand(all, list).Do(copy);
            var k = copy.Sizes.Count + (open is null ? items.IndexOf(current!) : 0);
            var (own, special) = (copy.ForSize(copy.TableSizeOf(k)), copy.ForSize(k));
            picture.Show([.. copy.PiecesOnTable.Select(p => Piece(p, own, special)).OfType<SpecialPicture.Piece>()]);
        }
        catch (ArgumentException e)
        {
            Note(message, e.Message, error: true);
        }
    }

    private const double TryMm = 50;

    /// <summary>La pieza, si la mueve algún arreglo: antes, después y lo que se mueve en cada sitio.</summary>
    private SpecialPicture.Piece? Piece(PieceEntity piece, PatternDocument own, PatternDocument special)
    {
        var points = piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => own.FindLine(id)?.PointIds ?? []).Distinct().ToArray();
        Fix[] seen = open is { } only ? [only] : [.. fixes];
        if (!points.Any(id => seen.Any(f => f.Source.Points.ContainsKey(id)))) return null;
        var marks = new List<SpecialPicture.Mark>();
        foreach (var f in seen)
        {
            var amount = open is null ? current!.Amounts.GetValueOrDefault(f) : TryMm;
            // En una talla, un rótulo por pieza y arreglo, en el punto que más se mueve. En un arreglo, uno por cada parte distinta.
            var said = new HashSet<string>();
            foreach (var (id, share) in points.Where(f.Source.Points.ContainsKey).Select(id => (Id: id, Share: f.Source.Points[id])).OrderByDescending(p => p.Share.Length).ThenBy(p => own.FindPoint(p.Id)!.Position.X))
            {
                var by = share * amount;
                var text = open is null ? $"{Trimmed(by.Length)} {Units.Symbol}" : $"{Math.Round(share.Length * 100, 1).ToString("0.#", CultureInfo.CurrentCulture)} %";
                marks.Add(new(special.FindPoint(id)!.Position, by, f.Color, by.Length < 0.01 || (open is null ? said.Count > 0 : said.Contains(text)) ? null : text));
                said.Add(text);
            }
        }
        return new(own.PieceCutLine(own.FindPiece(piece.Id)!), special.PieceCutLine(special.FindPiece(piece.Id)!), marks);
    }

    internal bool Apply()
    {
        try
        {
            var (all, list) = Read();
            // Sin cambios no hay nada que guardar, ni que deshacer.
            if (all.SequenceEqual(doc.Alterations) && list.Select(s => s with { Amounts = s.Amounts.Where(a => a.Value != 0).ToDictionary(a => a.Key, a => a.Value) }).SequenceEqual(doc.SpecialSizes)) return true;
            var renamed = items.Where(i => !i.IsNew && i.Name != i.Source.Name).ToDictionary(i => i.Source.Name, i => i.Name);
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

/// <summary>Las piezas que cambian: la talla de siempre, discontinua; encima, la nueva; y una flecha con su color donde se mueve cada punto.</summary>
internal sealed class SpecialPicture : FrameworkElement
{
    internal sealed record Mark(Vec2 At, Vec2 By, Color Color, string? Text);

    internal sealed record Piece(IReadOnlyList<Vec2> Before, IReadOnlyList<Vec2> After, IReadOnlyList<Mark> Marks);

    private Piece[] pieces = [];

    public void Show(Piece[] now)
    {
        pieces = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 60 || ActualHeight < 60 || pieces.Length == 0) return;
        const double air = 78, edge = 28; // sitio para las flechas y sus rótulos
        var boxes = pieces.Select(p => p.Before.Concat(p.After).ToArray()).Select(v => (Min: new Vec2(v.Min(x => x.X), v.Min(x => x.Y)), Max: new Vec2(v.Max(x => x.X), v.Max(x => x.Y)))).ToArray();
        var wide = boxes.Sum(b => b.Max.X - b.Min.X);
        var tall = boxes.Max(b => b.Max.Y - b.Min.Y);
        var k = Math.Min((ActualWidth - air * (pieces.Length - 1) - 2 * 44) / Math.Max(wide, 1), (ActualHeight - 2 * edge) / Math.Max(tall, 1));
        if (k <= 0) return;
        var x = (ActualWidth - wide * k - air * (pieces.Length - 1)) / 2;
        var before = new Pen(Res("MutedTextBrush"), 1.1) { DashStyle = new DashStyle([4, 3], 0) };
        var after = new Pen(Res("AccentBrush"), 1.8) { LineJoin = PenLineJoin.Round };
        for (var i = 0; i < pieces.Length; i++)
        {
            var (min, max) = boxes[i];
            var (left, bottom) = (x, ActualHeight / 2 + (max.Y - min.Y) * k / 2);
            Point At(Vec2 v) => new(left + (v.X - min.X) * k, bottom - (v.Y - min.Y) * k);
            void Draw(IReadOnlyList<Vec2> shape, Pen pen, Brush? fill)
            {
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
            foreach (var m in pieces[i].Marks) DrawMark(dc, At(m.At), m);
            x += (max.X - min.X) * k + air;
        }
    }

    /// <summary>Un punto y, si se mueve, una flecha hacia donde va. La flecha mide siempre lo mismo: cuánto es lo dice el rótulo.</summary>
    private static void DrawMark(DrawingContext dc, Point at, Mark m)
    {
        var brush = new SolidColorBrush(m.Color);
        dc.DrawEllipse(brush, null, at, 3.2, 3.2);
        if (m.By.Length < 0.01) return;
        var way = new Vector(m.By.X, -m.By.Y) / m.By.Length;
        var side = new Vector(-way.Y, way.X);
        var pen = new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var (from, tip) = (at + way * 5, at + way * 17);
        dc.DrawLine(pen, from, tip);
        dc.DrawLine(pen, tip, tip - way * 5 + side * 4);
        dc.DrawLine(pen, tip, tip - way * 5 - side * 4);
        if (m.Text is null) return;
        var text = new FormattedText(m.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12, Res("TextBrush"), 1);
        // A la izquierda de la flecha si va de arriba abajo, por fuera de la pieza; encima, si va de lado.
        var spot = Math.Abs(way.Y) > Math.Abs(way.X) ? new Point(tip.X - text.Width - 8, (from.Y + tip.Y - text.Height) / 2) : new Point((from.X + tip.X - text.Width) / 2, tip.Y - text.Height - 5);
        dc.DrawText(text, spot);
    }
}
