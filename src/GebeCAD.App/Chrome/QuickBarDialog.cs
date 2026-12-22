using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// «Personalizar barra rápida» (rediseño 0.26). A la izquierda, las herramientas que aún no están en la barra, por
/// pestaña y con buscador; «+» (o doble clic) las añade. A la derecha, la barra tal como se verá, por secciones (BÁSICO,
/// GEOMETRÍA, PATRONAJE), con flechas para ordenar y ✕ para quitar en cada fila. Aceptar devuelve la lista nueva.
/// </summary>
internal sealed class QuickBarDialog : Window
{
    private readonly List<string> bar;
    private readonly TextBox filter = new() { Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock placeholder = new()
    {
        Text = "Buscar: línea, pinza, costura…", IsHitTestVisible = false, Margin = new Thickness(11, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center, Foreground = DialogParts.Res("MutedTextBrush"),
    };
    private readonly StackPanel catalog = new();
    private readonly StackPanel barPanel = new();
    private readonly TextBlock barTitle = new() { FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) };
    private string? selected;

    public string[]? Result { get; private set; }

    public QuickBarDialog(Window? owner, IReadOnlyList<string> current)
    {
        bar = [.. current];
        Owner = owner;
        Title = "Personalizar barra rápida";
        Width = 820;
        Height = 640;
        MinWidth = 640;
        MinHeight = 440;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = DialogParts.Res("InspectorBackBrush");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        FontSize = 13;
        Foreground = DialogParts.Res("TextBrush");

        var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        header.Children.Add(new TextBlock { Text = "Personalizar barra rápida", FontSize = 18, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock
        {
            Text = "Pulsa «+» (o haz doble clic) para poner una herramienta en la barra de la izquierda. En «Tu barra», las flechas la cambian de sitio y ✕ la quita.",
            TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(0, 4, 0, 0),
        });
        Grid.SetColumnSpan(header, 3);
        root.Children.Add(header);

        // Izquierda: herramientas que se pueden añadir.
        var left = new DockPanel();
        var search = new Grid { Margin = new Thickness(0, 0, 0, 10), Children = { filter, placeholder } };
        filter.TextChanged += (_, _) =>
        {
            placeholder.Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshCatalog();
        };
        DockPanel.SetDock(search, Dock.Top);
        left.Children.Add(search);
        var leftTitle = new TextBlock { Text = "Herramientas", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(leftTitle, Dock.Top);
        left.Children.Insert(0, leftTitle);
        left.Children.Add(new ScrollViewer { Content = catalog, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) });
        var leftCard = Card(left);
        Grid.SetRow(leftCard, 1);
        root.Children.Add(leftCard);

        // Derecha: la barra tal como queda.
        var right = new DockPanel();
        DockPanel.SetDock(barTitle, Dock.Top);
        right.Children.Add(barTitle);
        right.Children.Add(new ScrollViewer { Content = barPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) });
        var rightCard = Card(right);
        Grid.SetRow(rightCard, 1);
        Grid.SetColumn(rightCard, 2);
        root.Children.Add(rightCard);

        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        var reset = DialogParts.Btn("Restaurar la de serie", () =>
        {
            bar.Clear();
            bar.AddRange(CommandCatalog.DefaultQuickBar);
            Refresh();
        }, "Vuelve a la barra con la que viene GEBECAD");
        DockPanel.SetDock(reset, Dock.Left);
        buttons.Children.Add(reset);
        var ok = DialogParts.PrimaryBtn("Aceptar", () =>
        {
            Result = [.. bar];
            DialogResult = true;
        });
        ok.MinWidth = 96;
        ok.Margin = new Thickness(8, 0, 0, 0);
        var cancel = DialogParts.Btn("Cancelar", () => DialogResult = false);
        cancel.MinWidth = 96;
        cancel.IsCancel = true;
        DockPanel.SetDock(ok, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 2);
        Grid.SetColumnSpan(buttons, 3);
        root.Children.Add(buttons);

        Content = root;
        Refresh();
        Loaded += (_, _) => filter.Focus();
    }

    /// <summary>Ids de la barra, en orden (para la prueba de humo).</summary>
    internal IReadOnlyList<string> Bar => bar;

    /// <summary>Pone o quita un comando, como «+» o ✕ (prueba de humo).</summary>
    internal void Toggle(string id)
    {
        if (bar.Contains(id)) Remove(id);
        else Add(id);
    }

    internal void Select(string id)
    {
        selected = id;
        RefreshBar();
    }

    /// <summary>Sube (−1) o baja (+1) la herramienta elegida dentro de su sección (que es como se ve en la barra).</summary>
    internal void Move(int delta)
    {
        if (selected is null) return;
        Move(selected, delta);
    }

    private void Move(string id, int delta)
    {
        var i = bar.IndexOf(id);
        if (i < 0) return;
        var section = QuickBar.SectionOf(id);
        for (var j = i + delta; j >= 0 && j < bar.Count; j += delta)
        {
            if (QuickBar.SectionOf(bar[j]) != section) continue;
            (bar[i], bar[j]) = (bar[j], bar[i]);
            break;
        }
        selected = id;
        RefreshBar();
    }

    private void Add(string id)
    {
        if (bar.Contains(id) || CommandCatalog.Find(id) is null) return;
        bar.Add(id);
        selected = id;
        Refresh();
    }

    private void Remove(string id)
    {
        bar.Remove(id);
        if (selected == id) selected = null;
        Refresh();
    }

    private void Refresh()
    {
        RefreshCatalog();
        RefreshBar();
    }

    private void RefreshCatalog()
    {
        catalog.Children.Clear();
        var available = QuickBar.Available(bar, filter.Text);
        if (available.Count == 0)
        {
            catalog.Children.Add(new TextBlock
            {
                Text = filter.Text.Trim().Length == 0 ? "Ya están todas en tu barra." : $"No hay ninguna herramienta con «{filter.Text.Trim()}» que no esté ya en tu barra.",
                TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(4, 8, 4, 0),
            });
            return;
        }
        foreach (var tab in MenuLayout.Names)
        {
            var commands = available.Where(c => MenuLayout.TabOf(c.Id) == tab).ToList();
            if (commands.Count == 0) continue;
            catalog.Children.Add(SectionHeader(tab));
            foreach (var c in commands)
            {
                var add = SmallGlyph("\uE710", $"Poner «{c.Name}» en la barra", () => Add(c.Id));
                var row = Row(c, false, add);
                row.MouseLeftButtonDown += (_, e) =>
                {
                    if (e.ClickCount == 2) Add(c.Id);
                };
                catalog.Children.Add(row);
            }
        }
    }

    private void RefreshBar()
    {
        barPanel.Children.Clear();
        barTitle.Text = bar.Count == 1 ? "Tu barra (1 herramienta)" : $"Tu barra ({bar.Count} herramientas)";
        if (bar.Count == 0)
        {
            barPanel.Children.Add(new TextBlock
            {
                Text = "La barra está vacía. Pulsa «+» en las herramientas de la izquierda.",
                TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(4, 8, 4, 0),
            });
            return;
        }
        foreach (var (section, ids) in QuickBar.Grouped(bar))
        {
            barPanel.Children.Add(SectionHeader(section.ToUpperInvariant()));
            for (var k = 0; k < ids.Count; k++)
            {
                var id = ids[k];
                var c = CommandCatalog.Find(id)!;
                var up = SmallGlyph("\uE70E", "Subir", () => Move(id, -1));
                var down = SmallGlyph("\uE70D", "Bajar", () => Move(id, 1));
                var remove = SmallGlyph("\uE711", $"Quitar «{c.Name}» de la barra", () => Remove(id));
                up.IsEnabled = k > 0;
                down.IsEnabled = k < ids.Count - 1;
                var row = Row(c, id == selected, remove, down, up);
                row.MouseLeftButtonDown += (_, _) => Select(id);
                barPanel.Children.Add(row);
            }
        }
    }

    private static TextBlock SectionHeader(string text) => new()
    {
        Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = DialogParts.Res("RailSectionBrush"),
        Margin = new Thickness(4, 12, 0, 4),
    };

    /// <summary>Fila con el icono, el nombre (y la descripción en gris) y los botones de la derecha.</summary>
    private static Border Row(UiCommand c, bool selected, params Button[] actions)
    {
        var dock = new DockPanel { LastChildFill = true };
        foreach (var a in actions)
        {
            DockPanel.SetDock(a, Dock.Right);
            dock.Children.Add(a);
        }
        var icon = new ContentControl { Content = Ribbon.Icon(c, 18), Width = 22, Margin = new Thickness(0, 0, 10, 0), Foreground = DialogParts.Res("IconBrush"), VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        DockPanel.SetDock(icon, Dock.Left);
        dock.Children.Add(icon);
        dock.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = c.Name.TrimEnd('…'), TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = c.Description, FontSize = 11.5, Foreground = DialogParts.Res("MutedTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        });
        var normal = selected ? DialogParts.Res("AccentSoftBrush") : Brushes.Transparent;
        var border = new Border { Child = dock, Padding = new Thickness(6, 4, 4, 4), CornerRadius = new CornerRadius(6), Background = normal, ToolTip = c.Description, Cursor = Cursors.Hand };
        border.MouseEnter += (_, _) => border.Background = DialogParts.Res("HoverBrush");
        border.MouseLeave += (_, _) => border.Background = normal;
        return border;
    }

    private static Button SmallGlyph(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("IconCommand"),
            Content = new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("GlyphFont"), FontSize = 12 },
            ToolTip = tip, Width = 30, Height = 28, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand,
        };
        b.Click += (_, _) => click();
        return b;
    }

    private static Border Card(UIElement child) => new()
    {
        Background = DialogParts.Res("CardBrush"),
        BorderBrush = DialogParts.Res("CardBorderBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(12),
        Child = child,
    };
}
