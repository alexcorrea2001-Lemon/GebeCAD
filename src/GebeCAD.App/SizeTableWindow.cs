using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Diálogo para editar las tallas del proyecto y la talla base.</summary>
internal sealed class SizeTableWindow : Window
{
    private readonly TextBox namesBox = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly ComboBox baseBox = new() { Margin = new Thickness(0, 0, 0, 8), MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock errorText = new() { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

    public SizeTableWindow(SizeTable current)
    {
        Title = "Tabla de tallas";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("UiFont");

        namesBox.Text = string.Join(", ", current.Names);
        namesBox.TextChanged += (_, _) => RefreshBase(baseBox.SelectedItem as string);
        RefreshBase(current.BaseName);

        var ok = new Button { Content = "Aceptar", IsDefault = true, Padding = new Thickness(18, 5, 18, 5), Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(18, 5, 18, 5) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Tallas, de menor a mayor, separadas por comas", Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(namesBox);
        panel.Children.Add(new TextBlock { Text = "Talla base (la que dibujas)", Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(baseBox);
        panel.Children.Add(new TextBlock
        {
            Text = "Si cambias el número de tallas, las reglas de los puntos se ajustan: se conservan los incrementos que ya había y los saltos nuevos repiten el último.",
            TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.DimGray, Margin = new Thickness(0, 4, 0, 8),
        });
        panel.Children.Add(errorText);
        panel.Children.Add(buttons);
        Content = panel;
    }

    public IReadOnlyList<string> Names { get; private set; } = [];
    public int BaseIndex { get; private set; }

    private string[] ParseNames() => namesBox.Text.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private void RefreshBase(string? keep)
    {
        var names = ParseNames();
        baseBox.ItemsSource = names;
        baseBox.SelectedItem = names.Contains(keep) ? keep : names.Length > 0 ? names[names.Length / 2] : null;
    }

    private void Accept()
    {
        var names = ParseNames();
        var index = Array.IndexOf(names, baseBox.SelectedItem as string);
        if (SizeTable.Validate(names, index) is { } error)
        {
            errorText.Text = error;
            return;
        }
        Names = names;
        BaseIndex = index;
        DialogResult = true;
    }
}
