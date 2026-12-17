using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Cinta por tareas, generada del catálogo: una fila de pestañas (<see cref="TabsBar"/>) y una franja
/// con los grupos de la pestaña elegida (<see cref="Body"/>). Archivo abre su propio panel.
/// </summary>
internal sealed class Ribbon
{
    public const double TabsHeight = 28;
    public const double BodyHeight = 60;

    private readonly Func<string, bool> isChecked;
    private readonly Action<string> execute;
    private readonly Action<string> addToQuickBar;
    private readonly Action<UIElement> openFilePanel;
    private readonly Dictionary<string, ToggleButton> tabButtons = [];
    private readonly Dictionary<string, StackPanel> bodies = [];
    private readonly List<(string Id, Button Button)> buttons = [];
    private readonly ScrollViewer scroller;
    private string selectedTab = "Crear";

    public Ribbon(Func<string, bool> isChecked, Action<string> execute, Action<string> addToQuickBar, Action<UIElement> openFilePanel)
    {
        this.isChecked = isChecked;
        this.execute = execute;
        this.addToQuickBar = addToQuickBar;
        this.openFilePanel = openFilePanel;

        TabsBar = new StackPanel { Orientation = Orientation.Horizontal, Height = TabsHeight, VerticalAlignment = VerticalAlignment.Bottom };
        foreach (var tab in CommandCatalog.Tabs)
        {
            var button = new ToggleButton
            {
                Content = tab,
                Style = (Style)Application.Current.FindResource(tab == "Archivo" ? "RibbonFileTab" : "RibbonTab"),
                Focusable = false,
            };
            var name = tab;
            button.Click += (_, _) =>
            {
                if (name == "Archivo")
                {
                    button.IsChecked = false;
                    openFilePanel(button);
                }
                else SelectedTab = name;
            };
            tabButtons[tab] = button;
            TabsBar.Children.Add(button);
            if (tab != "Archivo") bodies[tab] = BuildBody(tab);
        }

        scroller = new ScrollViewer
        {
            Height = BodyHeight,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        // La rueda desplaza la franja en horizontal cuando no cabe (ventanas estrechas).
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if (scroller.ScrollableWidth <= 0) return;
            scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - e.Delta / 3.0);
            e.Handled = true;
        };
        // Con la ventana estrecha no caben todas las herramientas: flechas a los lados para llegar a las ocultas.
        var left = ScrollArrow("‹", "Ver las herramientas de la izquierda", -1);
        var right = ScrollArrow("›", "Ver más herramientas a la derecha", 1);
        scroller.ScrollChanged += (_, _) =>
        {
            left.Visibility = scroller.HorizontalOffset > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            right.Visibility = scroller.HorizontalOffset < scroller.ScrollableWidth - 0.5 ? Visibility.Visible : Visibility.Collapsed;
        };
        var strip = new Grid();
        strip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        strip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(left, 0);
        Grid.SetColumn(scroller, 1);
        Grid.SetColumn(right, 2);
        strip.Children.Add(left);
        strip.Children.Add(scroller);
        strip.Children.Add(right);
        Body = new Border
        {
            Background = DialogParts.Res("PopupBackBrush"),
            BorderBrush = (Brush)Application.Current.FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Child = strip,
        };
        SelectedTab = selectedTab;
    }

    private RepeatButton ScrollArrow(string glyph, string tip, int direction)
    {
        var button = new RepeatButton
        {
            Content = glyph, ToolTip = tip, Width = 20, FontSize = 16, Padding = new Thickness(0), Focusable = false,
            Visibility = Visibility.Collapsed, Background = DialogParts.Res("PopupBackBrush"), BorderThickness = new Thickness(0),
            Delay = 300, Interval = 60,
        };
        button.Click += (_, _) => scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset + direction * 80);
        return button;
    }

    public StackPanel TabsBar { get; }
    public Border Body { get; }

    /// <summary>Se lanza al cambiar de pestaña (para recordarla).</summary>
    public event Action<string>? TabChanged;

    public string SelectedTab
    {
        get => selectedTab;
        set
        {
            if (!bodies.ContainsKey(value)) return;
            var changed = value != selectedTab;
            selectedTab = value;
            foreach (var (tab, button) in tabButtons) button.IsChecked = tab == value;
            scroller.Content = bodies[value];
            scroller.ScrollToHorizontalOffset(0);
            if (changed) TabChanged?.Invoke(value);
        }
    }

    /// <summary>¿Se puede usar el comando ahora? (Deshacer sin nada que deshacer, en gris).</summary>
    public Func<string, bool> IsEnabled { get; set; } = _ => true;

    /// <summary>Marca la herramienta activa y los interruptores, y pone en gris lo que no se puede usar. No reconstruye nada.</summary>
    public void Refresh()
    {
        foreach (var (id, button) in buttons)
        {
            button.Tag = isChecked(id) ? "on" : null;
            button.IsEnabled = IsEnabled(id);
        }
    }

    /// <summary>¿El botón del comando está activo? (para la prueba de humo).</summary>
    public bool IsButtonEnabled(string id) => buttons.Any(b => b.Id == id && b.Button.IsEnabled);

    /// <summary>¿El botón del comando está marcado? (para la prueba de humo).</summary>
    public bool IsMarked(string id) => buttons.Any(b => b.Id == id && (string?)b.Button.Tag == "on");

    private StackPanel BuildBody(string tab)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 6, 0) };
        var groups = CommandCatalog.GroupsOf(tab);
        for (var g = 0; g < groups.Count; g++)
        {
            var group = new Grid { Margin = new Thickness(4, 3, 4, 2) };
            group.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            group.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var items = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var command in CommandCatalog.All.Where(c => c.Tab == tab && c.Group == groups[g]))
                items.Children.Add(BuildButton(command));
            var label = new TextBlock
            {
                Text = groups[g],
                FontSize = 10,
                Foreground = (Brush)Application.Current.FindResource("MutedTextBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetRow(label, 1);
            group.Children.Add(items);
            group.Children.Add(label);
            row.Children.Add(group);
            if (g < groups.Count - 1)
                row.Children.Add(new Rectangle { Width = 1, Margin = new Thickness(2, 8, 2, 8), Fill = (Brush)Application.Current.FindResource("CardBorderBrush") });
        }
        return row;
    }

    private Button BuildButton(UiCommand command)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("RibbonButton"),
            Content = new StackPanel { Children = { Icon(command, 18), new TextBlock { Text = command.Name.TrimEnd('…'), Style = (Style)Application.Current.FindResource("RibbonLabel") } } },
            ToolTip = CommandTip(command),
        };
        button.Click += (_, _) => execute(command.Id);
        var menu = new ContextMenu();
        var add = new MenuItem { Header = "Añadir a la barra rápida" };
        add.Click += (_, _) => addToQuickBar(command.Id);
        menu.Items.Add(add);
        button.ContextMenu = menu;
        buttons.Add((command.Id, button));
        return button;
    }

    /// <summary>Icono de trazo del tema («IconLine») o símbolo de la fuente de iconos.</summary>
    public static FrameworkElement Icon(UiCommand command, double size = 20)
    {
        if (command.Icon.StartsWith("Icon", StringComparison.Ordinal))
        {
            var path = new Path
            {
                Data = (Geometry)Application.Current.FindResource(command.Icon),
                Width = size, Height = size, Stretch = Stretch.Uniform,
                StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Control), 1),
            });
            return path;
        }
        return new TextBlock
        {
            Text = command.Icon,
            FontFamily = (FontFamily)Application.Current.FindResource("GlyphFont"),
            FontSize = size - 3,
            Width = size, Height = size,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
    }

    /// <summary>Ayuda emergente: «Nombre (Tecla)» y la descripción.</summary>
    public static object CommandTip(UiCommand command) => new StackPanel
    {
        MaxWidth = 280,
        Children =
        {
            new TextBlock { Text = Keys(command) is { } keys ? $"{command.Name}  ({keys})" : command.Name, FontWeight = FontWeights.SemiBold },
            new TextBlock { Text = command.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) },
        },
    };

    /// <summary>Teclas del comando para mostrar («U · Ctrl+F9»), o null.</summary>
    public static string? Keys(UiCommand command) =>
        (command.Key, command.AltKey) switch
        {
            (null, null) => null,
            ({ } k, null) => k,
            (null, { } a) => a,
            ({ } k, { } a) => $"{k} · {a}",
        };

    /// <summary>Altura total de la cinta (pestañas + franja).</summary>
    public double TotalHeight => TabsBar.ActualHeight + Body.ActualHeight;
}
