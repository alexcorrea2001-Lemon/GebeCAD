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
    private readonly List<(FrameworkElement Group, List<TextBlock> Labels)> groups = [];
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

        Group("Colocar", l => [Column(l, "mkGarment", "mkAllDown", "mkCopy"), Column(l, "mkTray", "mkClear", "mkRepeat"), Column(l, "mkAll", "mkRightOf")]);
        Group("Arrimar", l => [Pad(), Rows(Tool("mkSlideOnDrop", l), Labelled("Dejar", leave, Units.Symbol), Labelled("Flechas, de", step, Units.Symbol)), AlignPad()]);
        Group("Girar", l => [Column(l, "mkHalf", "mkFlip", "mkStraight"), Rows(Tool("mkLeft90", l), Tool("mkRight90", l),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { Tool("mkTiltLeft", null), Labelled("", tilt, "°"), Tool("mkTiltRight", null) } })]);
        Group("Piezas", l => [Column(l, "mkGroup", "mkUngroup", "mkFold"), Column(l, "mkSplit", "mkJoin")]);
        Group("Tela", l => [Column(l, "mkFabric", "mkFlaw", "mkOverride")]);
        Group("Sacar y costo", l => [Column(l, "printScale", "exportPlt"), Column(l, "productionOrder", "costs")]);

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

    private void Group(string name, Func<List<TextBlock>, UIElement[]> content)
    {
        if (groups.Count > 0) strip.Children.Add(new Rectangle { Width = 1, Margin = new Thickness(2, 6, 2, 6), Fill = Res("CardBorderBrush") });
        var labels = new List<TextBlock>();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = RowHeight * 3 };
        foreach (var part in content(labels)) row.Children.Add(part);
        var group = new StackPanel
        {
            Margin = new Thickness(3, 3, 3, 1),
            Children = { row, new TextBlock { Text = name, FontSize = 10, Foreground = Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center } },
        };
        strip.Children.Add(group);
        groups.Add((group, labels));
    }

    private static StackPanel Rows(params UIElement[] items)
    {
        var column = new StackPanel();
        foreach (var i in items) column.Children.Add(i);
        return column;
    }

    private StackPanel Column(List<TextBlock> labels, params string[] ids) => Rows([.. ids.Select(id => Tool(id, labels))]);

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

    /// <summary>Con la ventana estrecha, los grupos de la derecha se quedan solo con los dibujos, para que todo quepa.</summary>
    private void Fit()
    {
        if (frame.ActualWidth <= 0) return;
        double Width()
        {
            // Dentro del mismo cálculo de la ventana, ocultar un nombre no avisa a lo que lo contiene: hay que decirlo.
            foreach (var label in groups.SelectMany(g => g.Labels))
                for (DependencyObject? up = label; up is not null && up != frame; up = VisualTreeHelper.GetParent(up) ?? LogicalTreeHelper.GetParent(up)) (up as UIElement)?.InvalidateMeasure();
            strip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return strip.DesiredSize.Width;
        }
        foreach (var label in groups.SelectMany(g => g.Labels)) label.Visibility = Visibility.Visible;
        for (var i = groups.Count - 1; i >= 0 && Width() > frame.ActualWidth; i--)
            foreach (var label in groups[i].Labels) label.Visibility = Visibility.Collapsed;
    }

    /// <summary>¿Cabe todo? (para la prueba de humo).</summary>
    public bool Fits => strip.ActualWidth <= frame.ActualWidth + 1;

    /// <summary>Grupos con sus nombres a la vista (para la prueba de humo).</summary>
    public int Named => groups.Count(g => g.Labels.All(l => l.Visibility == Visibility.Visible));
}
