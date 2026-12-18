using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>
/// Ventana de atajos (rediseño 0.26): buscador arriba, una tarjeta por pestaña y otra para el ratón, y cada tecla en
/// su cajita («Ctrl» «Mayús» «S»). Se genera del catálogo de comandos.
/// </summary>
internal sealed class ShortcutsWindow : Window
{
    private readonly TextBox search = new() { Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly StackPanel list = new() { Margin = new Thickness(20, 4, 20, 12) };

    public ShortcutsWindow()
    {
        Title = "Atajos de teclado";
        Width = 640;
        Height = 700;
        MinWidth = 460;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.CanResize;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Background = DialogParts.Res("InspectorBackBrush");
        Foreground = DialogParts.Res("TextBrush");

        var top = new StackPanel { Margin = new Thickness(20, 16, 20, 8) };
        top.Children.Add(new TextBlock { Text = "Atajos de teclado", FontSize = 18, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock
        {
            Text = "Las letras solas funcionan cuando no estás escribiendo en un campo. Busca por lo que quieres hacer o por la tecla.",
            TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(0, 4, 0, 10),
        });
        var placeholder = new TextBlock
        {
            Text = "Buscar: curva, deshacer, Ctrl+Z…", IsHitTestVisible = false, Margin = new Thickness(11, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Foreground = DialogParts.Res("MutedTextBrush"),
        };
        search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        top.Children.Add(new Grid { Children = { search, placeholder } });

        var close = DialogParts.PrimaryBtn("Cerrar", Close);
        close.IsCancel = true;
        close.MinWidth = 96;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 8, 20, 16);

        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(close);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
        Fill();
        Loaded += (_, _) => search.Focus();
    }

    private void Fill()
    {
        list.Children.Clear();
        var rows = ShortcutList.Rows(search.Text);
        if (rows.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = $"No hay atajos con «{search.Text.Trim()}».", Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(0, 12, 0, 0) });
            return;
        }
        foreach (var section in rows.Select(r => r.Section).Distinct())
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var r = 0;
            foreach (var row in rows.Where(x => x.Section == section))
            {
                if (r > 0)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var line = new Border { Height = 1, Background = DialogParts.Res("CardBorderBrush"), Margin = new Thickness(0, 2, 0, 2) };
                    Grid.SetRow(line, grid.RowDefinitions.Count - 1);
                    Grid.SetColumnSpan(line, 2);
                    grid.Children.Add(line);
                }
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var at = grid.RowDefinitions.Count - 1;
                var name = new TextBlock { Text = row.Name.TrimEnd('…'), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 16, 5) };
                FrameworkElement keys = section == "Ratón" ? MouseText(row.Keys) : Keycaps(row.Keys);
                Grid.SetRow(name, at);
                Grid.SetRow(keys, at);
                Grid.SetColumn(keys, 1);
                grid.Children.Add(name);
                grid.Children.Add(keys);
                r++;
            }
            var card = new StackPanel();
            card.Children.Add(new TextBlock { Text = section, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 6) });
            card.Children.Add(grid);
            list.Children.Add(new Border
            {
                Background = DialogParts.Res("CardBrush"), BorderBrush = DialogParts.Res("CardBorderBrush"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10), Child = card,
            });
        }
    }

    /// <summary>Las teclas en cajitas; las alternativas separadas por «o».</summary>
    private static StackPanel Keycaps(string keys)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        var first = true;
        foreach (var combo in Shortcut.Keycaps(keys))
        {
            if (!first) panel.Children.Add(new TextBlock { Text = "o", Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            first = false;
            foreach (var key in combo)
                panel.Children.Add(new Border
                {
                    Background = DialogParts.Res("SegmentBackBrush"), BorderBrush = DialogParts.Res("CardBorderBrush"),
                    BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 1),
                    Margin = new Thickness(3, 0, 0, 0), MinWidth = 26,
                    Child = new TextBlock { Text = key, FontWeight = FontWeights.SemiBold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center },
                });
        }
        return panel;
    }

    private static TextBlock MouseText(string text) => new()
    {
        Text = text, Foreground = DialogParts.Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, MaxWidth = 230,
        TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
    };
}
