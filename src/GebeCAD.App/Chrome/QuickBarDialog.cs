using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Ui;

namespace GebeCAD.App.Chrome;

/// <summary>
/// «Personalizar barra rápida»: a la izquierda todos los comandos por pestaña (marcar = está en la barra),
/// a la derecha la barra tal como queda, con Subir/Bajar/Quitar. Aceptar devuelve la lista nueva.
/// </summary>
internal sealed class QuickBarDialog : Window
{
    private readonly List<string> bar;
    private readonly Dictionary<string, CheckBox> checks = [];
    private readonly ListBox barList = new() { BorderThickness = new Thickness(1), MinHeight = 300 };
    private readonly TextBox filter = new() { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel catalog = new();
    private bool syncing;

    public string[]? Result { get; private set; }

    public QuickBarDialog(Window? owner, IReadOnlyList<string> current)
    {
        bar = [.. current];
        Owner = owner;
        Title = "Personalizar barra rápida";
        Width = 760;
        Height = 600;
        MinWidth = 600;
        MinHeight = 420;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brushes.White;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });

        var intro = new TextBlock
        {
            Text = "Marca las herramientas que quieres tener a mano en la barra de la izquierda. Ordénalas a la derecha.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), Foreground = new SolidColorBrush(Color.FromRgb(0x17, 0x2C, 0x45)),
        };
        Grid.SetColumnSpan(intro, 3);
        root.Children.Add(intro);

        var left = new DockPanel();
        filter.ToolTip = "Buscar una herramienta";
        filter.TextChanged += (_, _) => ApplyFilter();
        DockPanel.SetDock(filter, Dock.Top);
        left.Children.Add(filter);
        left.Children.Add(new ScrollViewer { Content = catalog, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetRow(left, 1);
        root.Children.Add(left);

        foreach (var tab in CommandCatalog.Tabs)
        {
            var commands = CommandCatalog.All.Where(c => c.Tab == tab).ToList();
            if (commands.Count == 0) continue;
            catalog.Children.Add(new TextBlock { Text = tab, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4), Tag = tab });
            foreach (var c in commands)
            {
                var check = new CheckBox
                {
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Ribbon.Icon(c, 18), new TextBlock { Text = $"  {c.Name}", VerticalAlignment = VerticalAlignment.Center } } },
                    Margin = new Thickness(8, 2, 0, 2), Tag = c, VerticalContentAlignment = VerticalAlignment.Center,
                    IsChecked = bar.Contains(c.Id), ToolTip = c.Description,
                };
                check.Checked += (_, _) => { if (!syncing) { bar.Add(c.Id); RefreshBar(c.Id); } };
                check.Unchecked += (_, _) => { if (!syncing) { bar.Remove(c.Id); RefreshBar(null); } };
                checks[c.Id] = check;
                catalog.Children.Add(check);
            }
        }

        var right = new DockPanel();
        var header = new TextBlock { Text = "Tu barra", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(header, Dock.Top);
        right.Children.Add(header);
        var moves = new UniformGrid3(
            Small("Subir", () => Move(-1)), Small("Bajar", () => Move(1)), Small("Quitar", Remove));
        DockPanel.SetDock(moves, Dock.Bottom);
        right.Children.Add(moves);
        right.Children.Add(barList);
        Grid.SetRow(right, 1);
        Grid.SetColumn(right, 2);
        root.Children.Add(right);

        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        var reset = Small("Restaurar la de serie", () => { bar.Clear(); bar.AddRange(CommandCatalog.DefaultQuickBar); SyncChecks(); RefreshBar(null); });
        DockPanel.SetDock(reset, Dock.Left);
        buttons.Children.Add(reset);
        var ok = Big("Aceptar", primary: true);
        ok.IsDefault = true;
        ok.Click += (_, _) => { Result = [.. bar]; DialogResult = true; };
        var cancel = Big("Cancelar", primary: false);
        cancel.IsCancel = true;
        DockPanel.SetDock(ok, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 2);
        Grid.SetColumnSpan(buttons, 3);
        root.Children.Add(buttons);

        Content = root;
        RefreshBar(null);
    }

    /// <summary>Ids de la lista de la derecha, en orden (para la prueba de humo).</summary>
    internal IReadOnlyList<string> Bar => bar;

    /// <summary>Marca o desmarca un comando como si el usuario pulsara su casilla.</summary>
    internal void Toggle(string id) { if (checks.TryGetValue(id, out var c)) c.IsChecked = c.IsChecked != true; }

    internal void Select(string id) => barList.SelectedIndex = bar.IndexOf(id);

    internal void Move(int delta)
    {
        if (barList.SelectedIndex < 0) return;
        var id = bar[barList.SelectedIndex];
        var next = QuickBar.Move([.. bar], id, delta);
        bar.Clear();
        bar.AddRange(next);
        RefreshBar(id);
    }

    private void Remove()
    {
        if (barList.SelectedIndex < 0) return;
        var index = barList.SelectedIndex;
        bar.RemoveAt(index);
        SyncChecks();
        RefreshBar(index < bar.Count ? bar[index] : bar.LastOrDefault());
    }

    private void SyncChecks()
    {
        syncing = true;
        foreach (var (id, check) in checks) check.IsChecked = bar.Contains(id);
        syncing = false;
    }

    private void RefreshBar(string? select)
    {
        barList.Items.Clear();
        foreach (var id in bar)
        {
            var c = CommandCatalog.Find(id)!;
            barList.Items.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(2),
                Children = { Ribbon.Icon(c, 18), new TextBlock { Text = $"  {c.Name}", VerticalAlignment = VerticalAlignment.Center } },
            });
        }
        if (select is not null) barList.SelectedIndex = bar.IndexOf(select);
    }

    private void ApplyFilter()
    {
        var text = filter.Text.Trim();
        foreach (var (_, check) in checks)
        {
            var c = (UiCommand)check.Tag;
            var match = text.Length == 0
                || c.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || c.Keywords.Contains(text, StringComparison.CurrentCultureIgnoreCase);
            check.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var header in catalog.Children.OfType<TextBlock>())
        {
            var tab = (string)header.Tag;
            header.Visibility = checks.Values.Any(c => ((UiCommand)c.Tag).Tab == tab && c.Visibility == Visibility.Visible)
                ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private static Button Small(string text, Action click)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 6, 6, 0), Cursor = System.Windows.Input.Cursors.Hand };
        b.Click += (_, _) => click();
        return b;
    }

    private static Button Big(string text, bool primary) => new()
    {
        Content = text, MinWidth = 96, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0),
        Background = primary ? new SolidColorBrush(Color.FromRgb(0x1F, 0xA3, 0x9A)) : Brushes.White,
        Foreground = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x17, 0x2C, 0x45)),
        BorderBrush = new SolidColorBrush(primary ? Color.FromRgb(0x1F, 0xA3, 0x9A) : Color.FromRgb(0xE3, 0xE7, 0xEB)),
        Cursor = System.Windows.Input.Cursors.Hand,
    };

    /// <summary>Tres botones en fila.</summary>
    private sealed class UniformGrid3 : System.Windows.Controls.Primitives.UniformGrid
    {
        public UniformGrid3(params UIElement[] children)
        {
            Columns = children.Length;
            foreach (var c in children) Children.Add(c);
        }
    }
}
