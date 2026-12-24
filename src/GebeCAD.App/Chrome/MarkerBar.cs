using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GebeCAD.Core.Ui;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App.Chrome;

/// <summary>Una marcada en las pestañas de arriba: su tejido y cómo va («1,24 m» o «sin hacer»).</summary>
internal sealed record MarkerTab(string Fabric, string State);

/// <summary>
/// Barra de la marcada (0.42). Ocupa el sitio del menú de dibujar mientras se marca: una pestaña por tejido y, debajo, solo lo que sirve para colocar
/// piezas. Las flechas de arrimar están como en el teclado numérico, que hace lo mismo.
/// </summary>
internal sealed class MarkerBar
{
    private const double RowHeight = 22;

    private readonly Func<string, bool> isChecked;
    private readonly Action<string> execute;
    private readonly Action<string> showFabric;
    private readonly List<(string Id, Button Button)> buttons = [];

    /// <summary>Los nombres que se quitan juntos cuando no caben; se quitan antes los de número más bajo.</summary>
    private readonly List<(int Keep, List<TextBlock> Labels)> names = [];
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel fabricTabs = new() { Orientation = Orientation.Horizontal };
    private readonly Grid frame = new() { ClipToBounds = true };
    private IReadOnlyList<MarkerTab> shown = [];

    public MarkerBar(Func<string, bool> isChecked, Action<string> execute, Action<UIElement> openFile, Action<string> showFabric, UIElement step, UIElement leave, UIElement tilt)
    {
        (this.isChecked, this.execute, this.showFabric) = (isChecked, execute, showFabric);
        var file = new ToggleButton { Content = "Archivo", Style = Find("RibbonFileTab"), Focusable = false };
        file.Click += (_, _) =>
        {
            file.IsChecked = false;
            openFile(file);
        };
        TabsBar = new StackPanel { Orientation = Orientation.Horizontal, Height = Ribbon.TabsHeight, VerticalAlignment = VerticalAlignment.Bottom, Children = { file, fabricTabs } };

        // Los números dicen qué nombres se quedan más tiempo al estrechar la ventana: los que peor se adivinan por el dibujo.
        Group("Colocar", Column(9, "mkAuto", "mkGarment", "mkAllDown"), Column(6, "mkCompact", "mkCopy", "mkRepeat"), Picks());
        Group("Arrimar", Pad(), Rows(Tool("mkSlideOnDrop", Names(3)), Labelled("Dejar", leave, Units.Symbol), Labelled("Flechas, de", step, Units.Symbol)), AlignPad());
        var turns = Names(2);
        Group("Girar", Column(4, "mkHalf", "mkFlip", "mkStraight"), Rows(Tool("mkLeft90", turns), Tool("mkRight90", turns),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { Tool("mkTiltLeft", null), Labelled("", tilt, "°"), Tool("mkTiltRight", null) } }));
        var pieces = Names(5);
        Group("Piezas", Column(7, "mkGroup", "mkUngroup", "mkFold"), Rows(Menu("Partir", "IconSplitPiece", "Parte una pieza en dos para aprovechar un hueco, o la vuelve a juntar", pieces, "mkSplit", "mkJoin"), Tool("mkRetouch", pieces), Tool("mkSides", pieces)));
        Group("Tela", Column(8, "mkFabric", "mkFlaw", "mkOverride"));
        var whole = Names(8);
        var look = Names(3);
        Group("Marcada", Rows(Tool("mkModels", whole), Menu("Línea de guía", "IconGuideAcross", "Pone una línea en la que paran las piezas al arrimarlas", whole, "mkGuideAcross", "mkGuideAlong", "mkGuideFree"),
                Menu("Dar la vuelta", "IconMirrorEnds", "Da la vuelta a la marcada entera", whole, "mkMirrorSides", "mkMirrorEnds", "mkMirrorBoth")),
            Rows(Tool("mkMeasure", look), Menu("Rótulos", "IconAnnotation", "Qué se lee en cada pieza en la pantalla", look, "mkLabelsBasic", "mkLabelsPaper", "mkLabelsNone")));
        Group("Sacar y costo", Column(1, "printScale", "productionOrder", "costs"));

        frame.Children.Add(strip);
        frame.SizeChanged += (_, _) => Fit();
        Body = new Border { Background = Res("ChromeBackBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 1), Child = frame };
    }

    public StackPanel TabsBar { get; }
    public Border Body { get; }

    private static Style Find(string key) => (Style)Application.Current.FindResource(key);

    // ---------- Pestañas ----------

    /// <summary>Pone una pestaña por tejido y marca la que se ve.</summary>
    public void ShowTabs(IReadOnlyList<MarkerTab> tabs, string current)
    {
        if (!tabs.SequenceEqual(shown))
        {
            shown = tabs;
            fabricTabs.Children.Clear();
            foreach (var tab in tabs)
            {
                var button = new ToggleButton
                {
                    Style = Find("RibbonTab"), Focusable = false, Tag = tab.Fabric, ToolTip = $"Marcada de {tab.Fabric}: {tab.State}",
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new TextBlock { Text = tab.Fabric, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = tab.State, FontSize = 11, FontWeight = FontWeights.Normal, Foreground = Res("MutedTextBrush"), Margin = new Thickness(7, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center },
                        },
                    },
                };
                button.Click += (_, _) => showFabric(tab.Fabric);
                fabricTabs.Children.Add(button);
            }
        }
        foreach (var button in fabricTabs.Children.OfType<ToggleButton>()) button.IsChecked = (string)button.Tag == current;
    }

    /// <summary>Tejidos con pestaña (para la prueba de humo).</summary>
    public IReadOnlyList<string> Fabrics => [.. shown.Select(t => t.Fabric)];

    public void Refresh()
    {
        foreach (var (id, button) in buttons) button.Tag = isChecked(id) ? "on" : null;
    }

    // ---------- Botones ----------

    private void Group(string name, params UIElement[] parts)
    {
        if (strip.Children.Count > 0) strip.Children.Add(new Rectangle { Width = 1, Margin = new Thickness(2, 6, 2, 6), Fill = Res("CardBorderBrush") });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = RowHeight * 3 };
        foreach (var part in parts) row.Children.Add(part);
        strip.Children.Add(new StackPanel
        {
            Margin = new Thickness(3, 3, 3, 1),
            Children = { row, new TextBlock { Text = name, FontSize = 10, Foreground = Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center } },
        });
    }

    private static StackPanel Rows(params UIElement[] items)
    {
        var column = new StackPanel();
        foreach (var i in items) column.Children.Add(i);
        return column;
    }

    private List<TextBlock> Names(int keep)
    {
        var labels = new List<TextBlock>();
        names.Add((keep, labels));
        return labels;
    }

    private StackPanel Column(int keep, params string[] ids)
    {
        var labels = Names(keep);
        return Rows([.. ids.Select(id => Tool(id, labels))]);
    }

    /// <summary>Botón con su dibujo y su nombre; sin lista de nombres, solo el dibujo.</summary>
    private Button Tool(string id, List<TextBlock>? labels)
    {
        var command = MarkerCatalog.Find(id) ?? CommandCatalog.Find(id)!;
        var icon = Ribbon.Icon(command, 15);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon } };
        if (labels is not null)
        {
            var name = new TextBlock { Text = command.Name.TrimEnd('…'), FontSize = 12, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(name);
            labels.Add(name);
        }
        var button = new Button { Style = Find("RibbonSmallButton"), Content = content, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Ribbon.CommandTip(command) };
        System.Windows.Automation.AutomationProperties.SetName(button, command.Name);
        button.Click += (_, _) => execute(id);
        buttons.Add((id, button));
        return button;
    }

    /// <summary>Quitar de la tela y elegir varias de una vez.</summary>
    private StackPanel Picks()
    {
        var labels = Names(5);
        return Rows(Tool("mkTray", labels), Tool("mkClear", labels), Menu("Elegir", "IconMarkAll", "Elige varias piezas de una vez", labels, "mkAll", "mkRightOf"));
    }

    /// <summary>Botón que abre unas cuantas órdenes parecidas.</summary>
    private Button Menu(string text, string icon, string tip, List<TextBlock> labels, params string[] ids)
    {
        var name = new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        labels.Add(name);
        var arrow = new Path { Data = Geometry.Parse("M0,0 L3.5,3.5 L7,0"), Stroke = Res("MutedTextBrush"), StrokeThickness = 1.2, Margin = new Thickness(6, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var button = new Button
        {
            Style = Find("RibbonSmallButton"), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = tip,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { PlotWindow.Glyph(icon, 15), name, arrow } },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var id in ids)
            {
                var command = MarkerCatalog.Find(id)!;
                var entry = new MenuItem { Header = command.Name, Icon = PlotWindow.Glyph(command.Icon, 16), IsChecked = isChecked(id), ToolTip = command.Description, InputGestureText = command.Key ?? "" };
                entry.Click += (_, _) => execute(id);
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        };
        return button;
    }

    /// <summary>Un texto, una casilla y su unidad, en la altura de una fila.</summary>
    private static StackPanel Labelled(string text, UIElement box, string unit)
    {
        TextBlock Small(string s, Thickness margin) => new() { Text = s, FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = margin, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = RowHeight };
        if (text.Length > 0) row.Children.Add(Small(text, new Thickness(7, 0, 5, 0)));
        row.Children.Add(box);
        row.Children.Add(Small(unit, new Thickness(3, 0, 6, 0)));
        return row;
    }

    /// <summary>Las nueve teclas de arrimar, como en el teclado numérico; la del medio centra.</summary>
    private Border Pad()
    {
        var keys = new UniformGrid { Rows = 3, Columns = 3, Width = 84 };
        foreach (var (id, _, dx, dy) in MarkerCatalog.Slides)
        {
            var command = MarkerCatalog.Find(id)!;
            var icon = Ribbon.Icon(command, dx != 0 && dy != 0 ? 11 : 13);
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            // El dibujo apunta a la izquierda; en pantalla se gira como las agujas del reloj.
            if (dx != 0 || dy != 0) icon.RenderTransform = new RotateTransform(Math.Atan2(dy, -dx) * 180 / Math.PI);
            var key = new Button { Style = Find("RibbonSmallButton"), Height = double.NaN, Content = icon, ToolTip = Ribbon.CommandTip(command), HorizontalContentAlignment = HorizontalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(key, command.Name);
            key.Click += (_, _) => execute(id);
            buttons.Add((id, key));
            keys.Children.Add(key);
        }
        return new Border { Background = Res("SegmentBackBrush"), CornerRadius = new CornerRadius(6), Margin = new Thickness(2, 0, 6, 0), Child = keys };
    }

    /// <summary>Alinear por cada lado: arriba, abajo, izquierda y derecha.</summary>
    private Border AlignPad()
    {
        var keys = new UniformGrid { Rows = 2, Columns = 2, Width = 56 };
        foreach (var (id, turn) in new[] { ("mkAlignTop", 90), ("mkAlignBottom", -90), ("mkAlignLeft", 0), ("mkAlignRight", 180) })
        {
            var command = MarkerCatalog.Find(id)!;
            var icon = Ribbon.Icon(command, 14);
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            icon.RenderTransform = new RotateTransform(turn);
            var key = new Button { Style = Find("RibbonSmallButton"), Height = double.NaN, Content = icon, ToolTip = Ribbon.CommandTip(command) };
            System.Windows.Automation.AutomationProperties.SetName(key, command.Name);
            key.Click += (_, _) => execute(id);
            buttons.Add((id, key));
            keys.Children.Add(key);
        }
        return new Border { Background = Res("SegmentBackBrush"), CornerRadius = new CornerRadius(6), Margin = new Thickness(4, 6, 2, 6), Child = keys };
    }

    /// <summary>Con la ventana estrecha, unas columnas se quedan solo con los dibujos, para que todo quepa.</summary>
    private void Fit()
    {
        if (frame.ActualWidth <= 0) return;
        double Width()
        {
            // Dentro del mismo cálculo de la ventana, ocultar un nombre no avisa a lo que lo contiene: hay que decirlo.
            foreach (var label in names.SelectMany(n => n.Labels))
                for (DependencyObject? up = label; up is not null && up != frame; up = VisualTreeHelper.GetParent(up) ?? LogicalTreeHelper.GetParent(up)) (up as UIElement)?.InvalidateMeasure();
            strip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return strip.DesiredSize.Width;
        }
        foreach (var label in names.SelectMany(n => n.Labels)) label.Visibility = Visibility.Visible;
        foreach (var (_, labels) in names.OrderBy(n => n.Keep))
        {
            if (Width() <= frame.ActualWidth) break;
            foreach (var label in labels) label.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Lo que ocupa y lo que hay (para la prueba de humo).</summary>
    public string Room => $"ocupa {strip.ActualWidth:0} de {frame.ActualWidth:0}";

    /// <summary>¿Cabe todo? (para la prueba de humo).</summary>
    public bool Fits => strip.ActualWidth <= frame.ActualWidth + 1;

    /// <summary>Columnas con sus nombres a la vista (para la prueba de humo).</summary>
    public int Named => names.Count(n => n.Labels.All(l => l.Visibility == Visibility.Visible));
}
