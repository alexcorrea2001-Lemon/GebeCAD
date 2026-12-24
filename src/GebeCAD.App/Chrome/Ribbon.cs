using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// Menú de arriba (0.33), en una de sus dos formas (<see cref="MenuStyle"/>): pestañas con tres filas de botones, o menús que se
/// despliegan con las últimas herramientas usadas debajo. Una fila de nombres (<see cref="TabsBar"/>) y una franja
/// (<see cref="Body"/>). Archivo abre su propio panel.
/// </summary>
internal sealed class Ribbon
{
    public const double TabsHeight = 28;
    private const double RowHeight = 22;
    private const int Rows = 3;

    /// <summary>Herramientas por columna en un panel desplegado.</summary>
    private const int PanelRows = 8;

    private readonly Func<string, bool> isChecked;
    private readonly Action<string> execute;
    private readonly Action<string> addToQuickBar;
    private readonly Dictionary<string, ToggleButton> tabButtons = [];
    private readonly Dictionary<string, Popup> menus = [];
    private readonly Dictionary<string, (StackPanel Row, List<GroupView> Groups)> bodies = [];
    private readonly List<(string Id, Button Button)> buttons = [];
    private readonly List<(string Id, Button Button)> recentButtons = [];
    private readonly Grid strip = new() { ClipToBounds = true };
    /// <summary>De una sola fila: las que no caben pasan a la segunda, que no se ve (así ninguna sale cortada).</summary>
    private readonly WrapPanel recentRow = new() { Height = RowHeight, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private string selectedTab = "";
    private string? openMenu;
    private DateTime openedAt, outsideSince = DateTime.MaxValue;
    private (string Name, DateTime Since)? hovered;

    /// <summary>Un grupo de la franja: entero, o plegado en un botón cuando la ventana es estrecha.</summary>
    private sealed record GroupView(FrameworkElement Full, Button Folded, FrameworkElement? Separator);

    public Ribbon(MenuStyle style, Func<string, bool> isChecked, Action<string> execute, Action<string> addToQuickBar, Action<UIElement> openFilePanel, IReadOnlyList<string> recent)
    {
        Style = style;
        this.isChecked = isChecked;
        this.execute = execute;
        this.addToQuickBar = addToQuickBar;
        Recent = recent;

        TabsBar = new StackPanel { Orientation = Orientation.Horizontal, Height = TabsHeight, VerticalAlignment = VerticalAlignment.Bottom };
        var file = new ToggleButton { Content = "Archivo", Style = Find("RibbonFileTab"), Focusable = false };
        file.Click += (_, _) =>
        {
            file.IsChecked = false;
            CloseMenu();
            openFilePanel(file);
        };
        TabsBar.Children.Add(file);
        foreach (var tab in MenuLayout.Of(style))
        {
            var button = new ToggleButton { Content = tab.Name, Style = Find(style == MenuStyle.Tabs ? "RibbonTab" : "RibbonMenu"), Focusable = false };
            tabButtons[tab.Name] = button;
            TabsBar.Children.Add(button);
            if (style == MenuStyle.Tabs)
            {
                button.Click += (_, _) => SelectedTab = tab.Name;
                bodies[tab.Name] = BuildBody(tab);
            }
            else BuildMenu(tab, button);
        }

        if (style == MenuStyle.Menus) BuildRecentRow();
        else strip.SizeChanged += (_, _) => Fit();
        Body = new Border
        {
            Background = DialogParts.Res("ChromeBackBrush"),
            BorderBrush = DialogParts.Res("CardBorderBrush"),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Child = strip,
        };
        SelectedTab = MenuLayout.Of(style)[0].Name;
    }

    private static Style Find(string key) => (Style)Application.Current.FindResource(key);

    public MenuStyle Style { get; }
    public StackPanel TabsBar { get; }
    public Border Body { get; }

    /// <summary>Se lanza al cambiar de pestaña (para recordarla).</summary>
    public event Action<string>? TabChanged;

    public string SelectedTab
    {
        get => selectedTab;
        set
        {
            if (!bodies.TryGetValue(value, out var body)) return;
            var changed = value != selectedTab;
            selectedTab = value;
            foreach (var (tab, button) in tabButtons) button.IsChecked = tab == value;
            strip.Children.Clear();
            strip.Children.Add(body.Row);
            Fit();
            if (changed) TabChanged?.Invoke(value);
        }
    }

    // ── Estado de los botones ───────────────────────────────────────────

    /// <summary>¿Se puede usar el comando ahora? (Deshacer sin nada que deshacer, en gris).</summary>
    public Func<string, bool> IsEnabled { get; set; } = _ => true;

    /// <summary>Marca la herramienta activa y los interruptores, y pone en gris lo que no se puede usar. No reconstruye nada.</summary>
    public void Refresh()
    {
        foreach (var (id, button) in buttons.Concat(recentButtons))
        {
            button.Tag = isChecked(id) ? "on" : null;
            button.IsEnabled = IsEnabled(id);
        }
    }

    /// <summary>¿El botón del comando está activo? (para la prueba de humo).</summary>
    public bool IsButtonEnabled(string id) => buttons.Any(b => b.Id == id && b.Button.IsEnabled);

    /// <summary>Pulsa el botón del comando, esté en la pestaña que esté (para la prueba de humo).</summary>
    internal void Click(string id) => buttons.First(b => b.Id == id).Button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>¿El botón del comando está marcado? (para la prueba de humo).</summary>
    public bool IsMarked(string id) => buttons.Any(b => b.Id == id && (string?)b.Button.Tag == "on");

    // ── Pestañas con tres filas ─────────────────────────────────────────

    private (StackPanel, List<GroupView>) BuildBody(MenuTab tab)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var views = new List<GroupView>();
        for (var g = 0; g < tab.Groups.Count; g++)
        {
            var group = tab.Groups[g];
            Rectangle? line = null;
            if (g > 0)
            {
                line = new Rectangle { Width = 1, Margin = new Thickness(2, 6, 2, 6), Fill = DialogParts.Res("CardBorderBrush") };
                row.Children.Add(line);
            }
            var items = new WrapPanel { Orientation = Orientation.Vertical, Height = RowHeight * Rows };
            foreach (var id in group.Ids) items.Children.Add(ToolButton(id, 15, 12, "RibbonSmallButton", null));
            var full = new StackPanel { Margin = new Thickness(3, 3, 3, 1), Children = { items, GroupLabel(group.Name) } };
            var folded = FoldedGroup(group);
            row.Children.Add(full);
            row.Children.Add(folded);
            views.Add(new GroupView(full, folded, line));
        }
        return (row, views);
    }

    private static TextBlock GroupLabel(string text) => new()
    {
        Text = text, FontSize = 10, Foreground = DialogParts.Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// <summary>Botón que sustituye a un grupo que no cabe: lo abre debajo.</summary>
    private Button FoldedGroup(MenuGroup group)
    {
        var icon = Icon(CommandCatalog.Find(group.Ids[0])!, 20);
        var folded = new Button
        {
            Style = Find("RibbonButton"), Height = RowHeight * Rows + 12, Margin = new Thickness(3, 3, 3, 1), Visibility = Visibility.Collapsed,
            Content = new StackPanel
            {
                Children =
                {
                    icon,
                    new TextBlock { Text = group.Name, Style = Find("RibbonLabel"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 76 },
                    new TextBlock { Text = "\uE70D", FontFamily = (FontFamily)Application.Current.FindResource("GlyphFont"), FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) },
                },
            },
            ToolTip = $"{group.Name}: ver sus herramientas",
        };
        var popup = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom, PlacementTarget = folded };
        popup.Child = Panel([group], () => popup.IsOpen = false);
        folded.Click += (_, _) => popup.IsOpen = true;
        return folded;
    }

    /// <summary>Pliega los grupos de la derecha que no caben, para que nunca haya que desplazar la franja.</summary>
    private void Fit()
    {
        if (!bodies.TryGetValue(selectedTab, out var body) || strip.ActualWidth <= 0) return;
        static double Width(FrameworkElement e)
        {
            e.Visibility = Visibility.Visible;
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return e.DesiredSize.Width;
        }
        var widths = body.Groups.Select(g => (Full: Width(g.Full), Folded: Width(g.Folded))).ToArray();
        var total = widths.Sum(w => w.Full) + 5 * (widths.Length - 1) + 8;
        var fold = widths.Length;
        while (fold > 0 && total > strip.ActualWidth)
        {
            fold--;
            total += widths[fold].Folded - widths[fold].Full;
        }
        for (var i = 0; i < body.Groups.Count; i++)
        {
            body.Groups[i].Full.Visibility = i < fold ? Visibility.Visible : Visibility.Collapsed;
            body.Groups[i].Folded.Visibility = i < fold ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Grupos plegados en la pestaña que se ve (para la prueba de humo).</summary>
    public int FoldedCount => bodies.TryGetValue(selectedTab, out var b) ? b.Groups.Count(g => g.Folded.Visibility == Visibility.Visible) : 0;

    /// <summary>Lo que ocupa la franja de la pestaña que se ve (para la prueba de humo).</summary>
    public double ContentWidth => bodies.TryGetValue(selectedTab, out var b) ? b.Row.ActualWidth : recentRow.ActualWidth;

    // ── Menús que se despliegan ─────────────────────────────────────────

    private void BuildMenu(MenuTab tab, ToggleButton button)
    {
        var popup = new Popup { StaysOpen = true, AllowsTransparency = true, Placement = PlacementMode.Bottom, PlacementTarget = button };
        popup.Child = Panel(tab.Groups, CloseMenu);
        menus[tab.Name] = popup;
        button.Click += (_, _) =>
        {
            // Si acaba de abrirse solo por pasar el ratón, el clic no lo cierra.
            if (openMenu == tab.Name && (DateTime.UtcNow - openedAt).TotalMilliseconds > 500) CloseMenu();
            else OpenMenu(tab.Name);
        };
        button.MouseEnter += (_, _) =>
        {
            if (openMenu is not null) OpenMenu(tab.Name);
            else
            {
                hovered = (tab.Name, DateTime.UtcNow);
                watch.Start();
            }
        };
        button.MouseLeave += (_, _) => hovered = null;
        watch.Tick -= Watch;
        watch.Tick += Watch;
    }

    /// <summary>Abre un menú (y cierra el que hubiera).</summary>
    public void OpenMenu(string name)
    {
        if (!menus.TryGetValue(name, out var popup)) return;
        if (openMenu != name)
        {
            foreach (var other in menus.Values) other.IsOpen = false;
            openMenu = name;
            openedAt = DateTime.UtcNow;
            popup.IsOpen = true;
        }
        outsideSince = DateTime.MaxValue;
        hovered = null;
        foreach (var (tab, button) in tabButtons) button.IsChecked = tab == name;
        watch.Start();
    }

    public void CloseMenu()
    {
        foreach (var popup in menus.Values) popup.IsOpen = false;
        openMenu = null;
        hovered = null;
        if (Style == MenuStyle.Menus)
            foreach (var button in tabButtons.Values) button.IsChecked = false;
        watch.Stop();
    }

    /// <summary>El menú que está abierto, o null.</summary>
    public string? OpenMenuName => openMenu;

    /// <summary>Contenido de un menú (para la captura de la prueba de humo).</summary>
    public FrameworkElement? MenuContent(string name) => menus.TryGetValue(name, out var popup) ? popup.Child as FrameworkElement : null;

    /// <summary>Abre el menú donde se para el ratón y cierra el abierto cuando el ratón se va, se pulsa fuera o se cambia de ventana.</summary>
    private void Watch(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        if (openMenu is null)
        {
            if (hovered is not { } h) watch.Stop();
            else if ((now - h.Since).TotalMilliseconds >= 150) OpenMenu(h.Name);
            return;
        }
        var inside = TabsBar.IsMouseOver || menus[openMenu].Child.IsMouseOver;
        var pressed = Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed;
        if (Window.GetWindow(TabsBar) is { IsActive: false } || Keyboard.IsKeyDown(Key.Escape) || (!inside && pressed))
        {
            CloseMenu();
            return;
        }
        if (inside) outsideSince = DateTime.MaxValue;
        else if (outsideSince == DateTime.MaxValue) outsideSince = now;
        else if ((now - outsideSince).TotalMilliseconds > 600) CloseMenu();
    }

    /// <summary>Fila de debajo de los menús: las últimas herramientas usadas y el buscador.</summary>
    private void BuildRecentRow()
    {
        var search = ToolButton("search", 15, 12, "RibbonSmallButton", null);
        search.Margin = new Thickness(8, 0, 8, 0);
        DockPanel.SetDock(search, Dock.Right);
        var label = new TextBlock { Text = "ÚLTIMAS", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = DialogParts.Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        DockPanel.SetDock(label, Dock.Left);
        strip.Children.Add(new DockPanel { Height = 30, Children = { search, label, recentRow } });
        ShowRecent();
    }

    /// <summary>Últimas herramientas usadas.</summary>
    public IReadOnlyList<string> Recent { get; private set; }

    /// <summary>Apunta que se ha usado una herramienta.</summary>
    public void Use(string id)
    {
        var updated = RecentTools.Use(Recent, id);
        if (updated.SequenceEqual(Recent)) return;
        Recent = updated;
        if (Style == MenuStyle.Menus) ShowRecent();
    }

    private void ShowRecent()
    {
        recentRow.Children.Clear();
        recentButtons.Clear();
        foreach (var id in Recent)
        {
            var button = ToolButton(id, 15, 12, "RibbonSmallButton", null, recentButtons);
            button.Margin = new Thickness(0, 0, 4, 0);
            button.VerticalAlignment = VerticalAlignment.Center;
            recentRow.Children.Add(button);
        }
        Refresh();
    }

    // ── Piezas comunes ──────────────────────────────────────────────────

    /// <summary>Panel desplegado: cada grupo con su título y sus herramientas en columnas.</summary>
    private Border Panel(IReadOnlyList<MenuGroup> groups, Action close)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 10, 6, 8) };
        foreach (var group in groups)
        {
            var columns = new WrapPanel { Orientation = Orientation.Vertical, MaxHeight = PanelRows * 28 };
            foreach (var id in group.Ids) columns.Children.Add(ToolButton(id, 17, 12.5, "RibbonPanelButton", close));
            row.Children.Add(new StackPanel
            {
                Margin = new Thickness(4, 0, 8, 0),
                Children =
                {
                    new TextBlock { Text = group.Name.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(9, 0, 0, 4) },
                    columns,
                },
            });
        }
        return new Border
        {
            Background = DialogParts.Res("PopupBackBrush"),
            BorderBrush = DialogParts.Res("PopupBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 2, 12, 12),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.16 },
            Child = row,
        };
    }

    private Button ToolButton(string id, double iconSize, double fontSize, string style, Action? before, List<(string, Button)>? list = null)
    {
        var command = CommandCatalog.Find(id)!;
        var icon = Icon(command, iconSize);
        icon.Margin = new Thickness(0, 0, 7, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button
        {
            Style = Find(style),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { icon, new TextBlock { Text = command.Name.TrimEnd('…'), FontSize = fontSize, VerticalAlignment = VerticalAlignment.Center } },
            },
            ToolTip = CommandTip(command),
        };
        button.Click += (_, _) =>
        {
            before?.Invoke();
            execute(id);
        };
        var menu = new ContextMenu();
        var add = new MenuItem { Header = "Añadir a la barra rápida" };
        add.Click += (_, _) => addToQuickBar(id);
        menu.Items.Add(add);
        button.ContextMenu = menu;
        (list ?? buttons).Add((id, button));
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
}
