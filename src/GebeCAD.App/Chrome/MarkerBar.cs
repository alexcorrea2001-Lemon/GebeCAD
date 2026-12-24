using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Ui;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App.Chrome;

/// <summary>Una marcada, para elegirla en la barra: cómo se llama («Principal», o «Principal 2» si hay varias) y cómo va («1,24 m» o «sin hacer»).</summary>
internal sealed record FabricTab(MarkerKey Key, string Name, string State);

/// <summary>
/// Barra de la marcada (0.42). Ocupa el sitio del menú de dibujar mientras se marca. Desde la 0.51 va en pestañas, como el de dibujar: a la izquierda, las
/// telas del modelo, siempre a la vista; al lado, las herramientas de la pestaña, con las que más se usan en grande. Las flechas de arrimar están como en
/// el teclado numérico, que hace lo mismo. Con la ventana estrecha se encoge por partes y lo último que pierde son los nombres.
/// </summary>
internal sealed class MarkerBar
{
    private const double RowHeight = 24;
    private const int RowCount = 3;

    /// <summary>Aire a cada lado de la raya que separa dos grupos: lo normal, con la ventana estrecha y cuando sobra sitio.</summary>
    private const double Gap = 6, TightGap = 3, WideGap = 15;

    /// <summary>Con más telas que filas, una lista que se abre.</summary>
    private const int MostFabrics = RowCount;

    private readonly Func<string, bool> isChecked;
    private readonly Action<string> execute;
    private readonly Action<MarkerKey> showFabric;
    private readonly UIElement step, leave, tilt;
    private readonly List<(string Id, Button Button)> buttons = [];
    private readonly Dictionary<string, ToggleButton> tabButtons = [];
    private readonly Dictionary<string, TabView> tabs = [];
    private readonly StackPanel fabrics = new() { Orientation = Orientation.Horizontal };
    private readonly List<TextBlock> fabricStates = [];
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid frame = new() { ClipToBounds = true };
    private IReadOnlyList<FabricTab> shown = [];
    private MarkerKey current;
    private string selected = "";

    /// <summary>Un grupo en sus dos formas: con botones grandes y, si la tiene, en filas. Y sus nombres, por columnas.</summary>
    private sealed record GroupView(FrameworkElement Full, FrameworkElement? Rows, List<List<TextBlock>> Names);

    private sealed record TabView(StackPanel Row, List<GroupView> Groups);

    public MarkerBar(Func<string, bool> isChecked, Action<string> execute, Action<UIElement> openFile, Action<MarkerKey> showFabric, UIElement step, UIElement leave, UIElement tilt)
    {
        (this.isChecked, this.execute, this.showFabric, this.step, this.leave, this.tilt) = (isChecked, execute, showFabric, step, leave, tilt);
        var file = new ToggleButton { Content = "Archivo", Style = Find("RibbonFileTab"), Focusable = false };
        file.Click += (_, _) =>
        {
            file.IsChecked = false;
            openFile(file);
        };
        TabsBar = new StackPanel { Orientation = Orientation.Horizontal, Height = Ribbon.TabsHeight, VerticalAlignment = VerticalAlignment.Bottom, Children = { file } };
        foreach (var tab in MarkerLayout.Tabs)
        {
            var button = new ToggleButton { Content = tab.Name, Style = Find("RibbonTab"), Focusable = false };
            button.Click += (_, _) => SelectedTab = tab.Name;
            tabButtons[tab.Name] = button;
            TabsBar.Children.Add(button);
            tabs[tab.Name] = Build(tab);
        }
        frame.Children.Add(strip);
        frame.SizeChanged += (_, _) => Fit();
        Body = new Border { Background = Res("ChromeBackBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 1), Child = frame };
        SelectedTab = MarkerLayout.Tabs[0].Name;
    }

    public StackPanel TabsBar { get; }
    public Border Body { get; }

    private static Style Find(string key) => (Style)Application.Current.FindResource(key);

    // ---------- Pestañas ----------

    public string SelectedTab
    {
        get => selected;
        set
        {
            if (!tabs.TryGetValue(value, out var tab)) return;
            selected = value;
            foreach (var (name, button) in tabButtons) button.IsChecked = name == value;
            strip.Children.Clear();
            strip.Children.Add(fabrics);
            strip.Children.Add(tab.Row);
            Fit();
        }
    }

    /// <summary>Pone las telas del modelo, cada una con cómo va su marcada, y señala la que se ve.</summary>
    public void ShowTabs(IReadOnlyList<FabricTab> now, MarkerKey fabric)
    {
        if (now.SequenceEqual(shown) && fabric == current) return;
        (shown, current) = (now, fabric);
        fabrics.Children.Clear();
        fabricStates.Clear();
        // Con una sola tela no hay nada que elegir: su nombre está en el panel.
        if (shown.Count > 1) fabrics.Children.Add(Framed(shown.Count <= MostFabrics ? FabricRows() : FabricList(), shown.Any(t => t.Key.Number > 1) ? "Marcadas" : "Telas"));
        if (shown.Count > 1) fabrics.Children.Add(Divider());
        Fit();
    }

    private StackPanel FabricRows()
    {
        // Los nombres y las medidas, en dos columnas.
        var rows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetIsSharedSizeScope(rows, true);
        foreach (var tab in shown)
        {
            var on = tab.Key == current;
            var state = new TextBlock { Text = tab.State, FontSize = 11, FontWeight = FontWeights.Normal, Opacity = 0.75, Margin = new Thickness(12, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            fabricStates.Add(state);
            Grid.SetColumn(state, 1);
            var button = new Button
            {
                Style = Find("RibbonSmallButton"), Height = RowHeight, Tag = on ? "on" : null, ToolTip = $"Marcada de {tab.Name}: {tab.State}",
                Content = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "tela" }, new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "estado" } },
                    Children =
                    {
                        new TextBlock { Text = tab.Name, FontSize = 12.5, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, MaxWidth = 120, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
                        state,
                    },
                },
            };
            System.Windows.Automation.AutomationProperties.SetName(button, $"Marcada de {tab.Name}");
            button.Click += (_, _) => showFabric(tab.Key);
            rows.Children.Add(button);
        }
        return rows;
    }

    /// <summary>Con muchas telas: la que se ve, y las demás al abrirla.</summary>
    private Button FabricList()
    {
        var now = shown.FirstOrDefault(t => t.Key == current) ?? shown[0];
        var state = new TextBlock { Text = now.State, FontSize = 11.5, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 1, 0, 3) };
        var button = new Button
        {
            Style = Find("RibbonSmallButton"), Height = RowHeight * RowCount, ToolTip = "Pasar a otra marcada",
            Content = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = now.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, MaxWidth = 130, TextTrimming = TextTrimming.CharacterEllipsis },
                    state,
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = $"{shown.Count} marcadas", FontSize = 11.5 }, Arrow() } },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Marcadas");
        button.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var tab in shown)
            {
                var entry = new MenuItem { Header = tab.Name, InputGestureText = tab.State, IsChecked = tab.Key == current };
                entry.Click += (_, _) => showFabric(tab.Key);
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        };
        return button;
    }

    /// <summary>Telas que se pueden elegir (para la prueba de humo).</summary>
    public IReadOnlyList<string> Fabrics => [.. shown.Select(t => t.Name)];

    public void Refresh()
    {
        foreach (var (id, button) in buttons) button.Tag = isChecked(id) ? "on" : null;
    }

    // ---------- Grupos ----------

    private TabView Build(MarkerTab tab)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var views = new List<GroupView>();
        foreach (var group in tab.Groups)
        {
            if (views.Count > 0) row.Children.Add(Divider());
            var names = new List<List<TextBlock>>();
            var full = Framed(Items(group, big: true, names), group.Name);
            row.Children.Add(full);
            FrameworkElement? rows = null;
            // Un solo botón grande ocupa lo mismo en una fila: no merece la pena cambiarlo.
            if (group.Items.Count(i => i.Kind == MarkerItemKind.Big) > 1)
            {
                rows = Framed(Items(group, big: false, names), group.Name);
                rows.Visibility = Visibility.Collapsed;
                row.Children.Add(rows);
            }
            views.Add(new GroupView(full, rows, names));
        }
        return new TabView(row, views);
    }

    private static Rectangle Divider() => new() { Width = 1, Margin = new Thickness(Gap, 8, Gap, 8), Fill = Res("CardBorderBrush") };

    private static StackPanel Framed(UIElement content, string name) => new()
    {
        Margin = new Thickness(0, 5, 0, 3),
        Children =
        {
            new Grid { Height = RowHeight * RowCount, Children = { content } },
            new TextBlock { Text = name, FontSize = 11, Foreground = Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) },
        },
    };

    /// <summary>Lo de un grupo, de izquierda a derecha: los botones grandes, uno al lado de otro, y lo demás en columnas.</summary>
    private StackPanel Items(MarkerGroup group, bool big, List<List<TextBlock>> names)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var pending = new List<MarkerItem>();
        void Flush()
        {
            // Cuatro, de dos en dos; si no, de tres en tres.
            var most = pending.Count == 4 ? 2 : RowCount;
            for (var i = 0; i < pending.Count; i += most)
            {
                var labels = new List<TextBlock>();
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var item in pending.Skip(i).Take(most))
                {
                    var element = Row(item, labels);
                    if (most == 2 || pending.Count == 2) element.Margin = new Thickness(0, 3, 0, 3);
                    column.Children.Add(element);
                }
                line.Children.Add(column);
                names.Add(labels);
            }
            pending.Clear();
        }
        foreach (var item in group.Items)
        {
            if (item.Kind == MarkerItemKind.Slides || (big && item.Kind == MarkerItemKind.Big))
            {
                Flush();
                line.Children.Add(item.Kind == MarkerItemKind.Slides ? Pad() : BigTool(item.Ids[0]));
            }
            else pending.Add(item);
        }
        Flush();
        return line;
    }

    private FrameworkElement Row(MarkerItem item, List<TextBlock> labels) => item.Kind switch
    {
        MarkerItemKind.Menu => Menu(item, labels),
        MarkerItemKind.Leave => Boxed("Dejar hueco", leave, Units.Symbol, labels),
        MarkerItemKind.Step => Boxed("Cada flecha", step, Units.Symbol, labels),
        MarkerItemKind.Tilt => Tilting(item, labels),
        _ => Tool(item.Ids[0], labels),
    };

    // ---------- Botones ----------

    private static UiCommand Command(string id) => MarkerCatalog.Find(id) ?? CommandCatalog.Find(id)!;

    private Button Ready(Button button, string id)
    {
        System.Windows.Automation.AutomationProperties.SetName(button, Command(id).Name);
        button.ToolTip = Ribbon.CommandTip(Command(id));
        button.Click += (_, _) => execute(id);
        buttons.Add((id, button));
        return button;
    }

    /// <summary>El dibujo arriba y el nombre debajo, en dos líneas si hace falta.</summary>
    private Button BigTool(string id)
    {
        var command = Command(id);
        var icon = Ribbon.Icon(command, 24);
        icon.Margin = new Thickness(0, 3, 0, 0);
        return Ready(new Button
        {
            Style = Find("RibbonButton"), Height = RowHeight * RowCount, MinWidth = 68, Margin = new Thickness(1, 0, 1, 0),
            Content = new StackPanel
            {
                // Con el nombre en una línea o en dos, los dibujos quedan a la misma altura.
                Height = 62,
                Children =
                {
                    icon,
                    new TextBlock { Text = command.Name.TrimEnd('…'), FontSize = 12, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 74, LineHeight = 14.5, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                },
            },
        }, id);
    }

    private static TextBlock Label(string text, List<TextBlock> labels)
    {
        var name = new TextBlock { Text = text, FontSize = 12.5, Margin = new Thickness(7, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
        labels.Add(name);
        return name;
    }

    /// <summary>Botón de una fila; sin lista de nombres, solo el dibujo.</summary>
    private Button Tool(string id, List<TextBlock>? labels)
    {
        var command = Command(id);
        var icon = Ribbon.Icon(command, 16);
        icon.VerticalAlignment = VerticalAlignment.Center;
        if (Turn(id) is not 0 and var turn)
        {
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            icon.RenderTransform = new RotateTransform(turn);
        }
        var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon } };
        // Alinear ya lo dice el título del grupo: en el botón basta con hacia dónde.
        if (labels is not null) content.Children.Add(Label(ShortName(command), labels));
        return Ready(new Button { Style = Find("RibbonSmallButton"), Height = RowHeight, Content = content, HorizontalAlignment = HorizontalAlignment.Left }, id);
    }

    private static string ShortName(UiCommand command) => command.Id switch
    {
        "mkAlignTop" => "Por arriba",
        "mkAlignBottom" => "Por abajo",
        "mkAlignLeft" => "Por la izquierda",
        "mkAlignRight" => "Por la derecha",
        _ => command.Name.TrimEnd('…'),
    };

    /// <summary>Lo que hay que girar el dibujo de alinear, que está hecho para la izquierda.</summary>
    private static double Turn(string id) => id switch { "mkAlignTop" => 90, "mkAlignBottom" => -90, "mkAlignRight" => 180, _ => 0 };

    private static Path Arrow() =>
        new() { Data = Geometry.Parse("M0,0 L3.5,3.5 L7,0"), Stroke = Res("MutedTextBrush"), StrokeThickness = 1.3, Margin = new Thickness(5, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Botón que abre unas cuantas órdenes parecidas.</summary>
    private Button Menu(MarkerItem item, List<TextBlock> labels)
    {
        var button = new Button
        {
            Style = Find("RibbonSmallButton"), Height = RowHeight, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = item.Tip,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { PlotWindow.Glyph(item.Icon, 16), Label(item.Name, labels), Arrow() } },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, item.Name);
        button.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var id in item.Ids)
            {
                var command = Command(id);
                var entry = new MenuItem { Header = command.Name, Icon = PlotWindow.Glyph(command.Icon, 16), IsChecked = isChecked(id), ToolTip = command.Description, InputGestureText = command.Key ?? "" };
                entry.Click += (_, _) => execute(id);
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        };
        return button;
    }

    private static TextBlock Muted(string text, Thickness margin) => new() { Text = text, FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = margin, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Un texto, una casilla y su unidad, en la altura de una fila.</summary>
    private static DockPanel Boxed(string text, UIElement box, string unit, List<TextBlock> labels)
    {
        // Las casillas de una columna quedan una debajo de otra.
        var side = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, Muted(unit, new Thickness(4, 0, 6, 0)) } };
        DockPanel.SetDock(side, Dock.Right);
        var name = Label(text, labels);
        name.Margin = new Thickness(7, 0, 8, 0);
        return new DockPanel { Height = RowHeight, LastChildFill = true, Children = { side, name } };
    }

    /// <summary>Inclinar a un lado y a otro, con los grados en medio.</summary>
    private StackPanel Tilting(MarkerItem item, List<TextBlock> labels) => new()
    {
        Orientation = Orientation.Horizontal, Height = RowHeight,
        Children = { Tool(item.Ids[0], null), tilt, Muted("°", new Thickness(2, 0, 2, 0)), Tool(item.Ids[1], null) },
    };

    /// <summary>Las nueve teclas de arrimar, como en el teclado numérico; la del medio centra.</summary>
    private Border Pad()
    {
        var keys = new UniformGrid { Rows = 3, Columns = 3, Width = 96 };
        foreach (var (id, _, dx, dy) in MarkerCatalog.Slides)
        {
            var icon = Ribbon.Icon(Command(id), dx != 0 && dy != 0 ? 12 : 14);
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            // El dibujo apunta a la izquierda; en pantalla se gira como las agujas del reloj.
            if (dx != 0 || dy != 0) icon.RenderTransform = new RotateTransform(Math.Atan2(dy, -dx) * 180 / Math.PI);
            // Sin el margen de los lados, el dibujo queda en el centro de su tecla.
            keys.Children.Add(Ready(new Button { Style = Find("RibbonSmallButton"), Height = double.NaN, Padding = new Thickness(0), Content = new Border { Width = 18, Child = icon } }, id));
        }
        return new Border { Background = Res("SegmentBackBrush"), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 8, 0), Child = keys };
    }

    // ---------- Que quepa ----------

    private static void Again(UIElement? from, UIElement until)
    {
        // Dentro del mismo cálculo de la ventana, ocultar algo no avisa a lo que lo contiene: hay que decirlo.
        for (DependencyObject? up = from; up is not null && up != until; up = VisualTreeHelper.GetParent(up) ?? LogicalTreeHelper.GetParent(up)) (up as UIElement)?.InvalidateMeasure();
    }

    /// <summary>
    /// Si no cabe, se va encogiendo por la derecha: primero los botones grandes pasan a filas, luego se quita lo que mide la marcada de cada tela, después se
    /// juntan los grupos y, si aún falta sitio, los nombres de una columna. Si sobra, los grupos se separan.
    /// </summary>
    private void Fit()
    {
        if (frame.ActualWidth <= 0 || !tabs.TryGetValue(selected, out var tab)) return;
        FitTo(frame.ActualWidth, tab);
    }

    private void FitTo(double room, TabView tab)
    {
        double Width()
        {
            strip.InvalidateMeasure();
            strip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return strip.DesiredSize.Width;
        }
        void Show(UIElement e, bool on)
        {
            e.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Again(e, frame);
        }
        foreach (var group in tab.Groups)
        {
            Show(group.Full, true);
            if (group.Rows is { } rows) Show(rows, false);
            foreach (var label in group.Names.SelectMany(n => n)) Show(label, true);
        }
        foreach (var state in fabricStates) Show(state, true);
        Rectangle[] dividers = [.. tab.Row.Children.OfType<Rectangle>(), .. fabrics.Children.OfType<Rectangle>()];
        void Space(double gap)
        {
            foreach (var d in dividers)
            {
                d.Margin = new Thickness(gap, 8, gap, 8);
                Again(d, frame);
            }
        }
        Space(Gap);

        var steps = new List<Action>();
        foreach (var group in Enumerable.Reverse(tab.Groups).Where(g => g.Rows is not null))
            steps.Add(() =>
            {
                Show(group.Full, false);
                Show(group.Rows!, true);
            });
        steps.Add(() => fabricStates.ForEach(s => Show(s, false)));
        steps.Add(() => Space(TightGap));
        foreach (var column in Enumerable.Reverse(tab.Groups).SelectMany(g => Enumerable.Reverse(g.Names)))
            steps.Add(() => column.ForEach(l => Show(l, false)));
        foreach (var next in steps)
        {
            if (Width() is var width && width <= room)
            {
                if (dividers.Length > 0 && dividers[0].Margin.Left == Gap) Space(Math.Min(WideGap, Gap + Math.Floor((room - width) / (2 * dividers.Length))));
                return;
            }
            next();
        }
    }

    /// <summary>Lo que ocupa y lo que hay (para la prueba de humo).</summary>
    public string Room => $"«{selected}» ocupa {strip.ActualWidth:0} de {frame.ActualWidth:0}";

    /// <summary>¿Cabe todo? (para la prueba de humo).</summary>
    public bool Fits => strip.ActualWidth <= frame.ActualWidth + 1;

    /// <summary>¿Se leen todos los nombres de la pestaña? (para la prueba de humo).</summary>
    public bool AllNamed => tabs[selected].Groups.SelectMany(g => g.Names).SelectMany(n => n).All(l => l.Visibility == Visibility.Visible);

    /// <summary>¿Están los botones grandes en grande? (para la prueba de humo).</summary>
    public bool Roomy => tabs[selected].Groups.All(g => g.Full.Visibility == Visibility.Visible);
}
