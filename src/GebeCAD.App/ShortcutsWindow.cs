using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Ui;

namespace GebeCAD.App;

/// <summary>Ventana de atajos, generada del catálogo de comandos y agrupada por pestaña.</summary>
internal sealed class ShortcutsWindow : Window
{
    private static readonly (string Key, string What)[] Mouse =
    [
        ("Clic izquierdo", "elegir / marcar"),
        ("Clic derecho, Intro o doble clic", "terminar lo que estás dibujando"),
        ("Izquierdo + derecho a la vez, o Tab", "escribir valores exactos junto al cursor"),
        ("Esc", "cancelar"),
        ("F2", "saltar del dibujo a los valores de la herramienta, y volver"),
        ("F10 (o Ctrl+1 / Ctrl+2)", "cambiar entre Patrón y Marcada"),
        ("Rueda", "zoom"),
        ("Botón central o Espacio + arrastrar", "mover la vista"),
        ("Mayús al dibujar o arrastrar", "ángulos de 45° / solo horizontal o vertical"),
    ];

    public ShortcutsWindow()
    {
        Title = "Atajos de teclado";
        Width = 560;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.CanResize;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");

        var stack = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        foreach (var tab in CommandCatalog.Tabs)
        {
            var commands = CommandCatalog.All.Where(c => c.Tab == tab && Chrome.Ribbon.Keys(c) is not null).ToList();
            if (commands.Count == 0) continue;
            AddSection(stack, tab, commands.Select(c => (Chrome.Ribbon.Keys(c)!, c.Name)));
        }
        AddSection(stack, "Ratón", Mouse);

        var close = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, Padding = new Thickness(18, 4, 18, 4), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        close.Click += (_, _) => Close();
        stack.Children.Add(close);
        Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static void AddSection(StackPanel stack, string title, IEnumerable<(string Key, string What)> rows)
    {
        stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 10, 0, 4) });
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var row = 0;
        foreach (var (key, what) in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = what, Margin = new Thickness(0, 2, 12, 2), TextWrapping = TextWrapping.Wrap };
            var keyText = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF4)), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 28, Child = new TextBlock { Text = key, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
            };
            Grid.SetRow(name, row);
            Grid.SetRow(keyText, row);
            Grid.SetColumn(keyText, 1);
            grid.Children.Add(name);
            grid.Children.Add(keyText);
            row++;
        }
        stack.Children.Add(grid);
    }
}
