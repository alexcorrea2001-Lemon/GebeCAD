using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>
/// Tallas del proyecto y talla base (rediseño 0.26): una fila por talla con su botón de base, flechas para ordenar y ✕
/// para quitar; «Añadir talla» propone la siguiente (42 después de 40, XL después de L) y hay tablas para empezar.
/// </summary>
internal sealed class SizeTableWindow : Window
{
    private readonly List<string> names;
    private int baseIndex;
    private readonly StackPanel rowsPanel = new();
    private readonly List<TextBox> boxes = [];
    private readonly TextBlock summary = new() { Foreground = DialogParts.Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock errorText = new() { Foreground = DialogParts.Res("ErrorBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    private readonly SizeTable original;
    private readonly CheckBox keepShapes = new()
    {
        Content = new TextBlock { Text = "Al cambiar de base, dibujar la talla nueva con la forma que tiene ahora (las demás no cambian)", TextWrapping = TextWrapping.Wrap },
        IsChecked = true, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed,
    };
    private readonly ComboBox presets = new() { MinWidth = 220, HorizontalAlignment = HorizontalAlignment.Left };

    public SizeTableWindow(SizeTable current)
    {
        original = current;
        names = [.. current.Names];
        baseIndex = current.BaseIndex;
        Title = "Tabla de tallas";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Background = DialogParts.Res("InspectorBackBrush");
        Foreground = DialogParts.Res("TextBrush");

        var panel = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        panel.Children.Add(new TextBlock { Text = "Tabla de tallas", FontSize = 18, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Las tallas van de menor a mayor. La talla base es la que dibujas; las demás salen del escalado.",
            TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(0, 4, 0, 12),
        });

        // Tablas para empezar.
        presets.Items.Add(new ComboBoxItem { Content = "Elige una tabla habitual…", IsEnabled = false });
        foreach (var p in SizeTable.Presets) presets.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Table });
        presets.SelectedIndex = 0;
        presets.SelectionChanged += (_, _) =>
        {
            if ((presets.SelectedItem as ComboBoxItem)?.Tag is not SizeTable t) return;
            names.Clear();
            names.AddRange(t.Names);
            baseIndex = t.BaseIndex;
            Rebuild();
        };
        panel.Children.Add(DialogParts.Card(new StackPanel { Children = { DialogParts.Caption("Empezar con"), presets } }));

        // Las tallas.
        var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var baseHead = DialogParts.Caption("Base");
        var nameHead = DialogParts.Caption("Talla");
        Grid.SetColumn(nameHead, 1);
        head.Children.Add(baseHead);
        head.Children.Add(nameHead);
        var add = DialogParts.Btn("+  Añadir talla", AddSize, "Añade al final la talla que sigue (puedes cambiarle el nombre)");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Margin = new Thickness(0, 8, 0, 0);
        var sizesCard = new StackPanel();
        sizesCard.Children.Add(head);
        sizesCard.Children.Add(new ScrollViewer { Content = rowsPanel, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        sizesCard.Children.Add(add);
        sizesCard.Children.Add(summary);
        panel.Children.Add(DialogParts.Card(sizesCard));

        panel.Children.Add(new TextBlock
        {
            Text = "Si añades o quitas tallas, las que siguen no cambian de forma: una intermedia parte el salto y una nueva en los extremos repite el de al lado.",
            TextWrapping = TextWrapping.Wrap, Foreground = DialogParts.Res("MutedTextBrush"), FontSize = 12, Margin = new Thickness(0, 0, 0, 10),
        });
        panel.Children.Add(keepShapes);
        panel.Children.Add(errorText);

        var ok = DialogParts.PrimaryBtn("Aceptar", Accept);
        ok.MinWidth = 96;
        var cancel = DialogParts.Btn("Cancelar", () => DialogResult = false);
        cancel.MinWidth = 96;
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(8, 0, 0, 0);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } });
        Content = panel;
        Rebuild();
    }

    public IReadOnlyList<string> Names { get; private set; } = [];
    public int BaseIndex { get; private set; }

    /// <summary>La base nueva se dibuja con la forma que ya tenía esa talla (0.36, «Make Base Size»); si no, el dibujo de ahora pasa a ser esa talla.</summary>
    public bool KeepShapes { get; private set; }

    /// <summary>Tallas tal como están escritas ahora (para la prueba de humo).</summary>
    internal IReadOnlyList<string> CurrentNames => names;

    /// <summary>Añade la talla que sigue («Añadir talla»).</summary>
    internal void AddSize()
    {
        ReadBoxes();
        if (names.Count >= SizeTable.MaxSizes)
        {
            ShowError($"Como máximo {SizeTable.MaxSizes} tallas.");
            return;
        }
        names.Add(SizeTable.SuggestNext(names));
        Rebuild();
        boxes[^1].Focus();
        boxes[^1].SelectAll();
    }

    private void ReadBoxes()
    {
        for (var i = 0; i < boxes.Count && i < names.Count; i++) names[i] = boxes[i].Text;
    }

    private void Rebuild()
    {
        rowsPanel.Children.Clear();
        boxes.Clear();
        baseIndex = Math.Clamp(baseIndex, 0, Math.Max(0, names.Count - 1));
        for (var i = 0; i < names.Count; i++)
        {
            var index = i;
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var isBase = new RadioButton { GroupName = "talla-base", IsChecked = i == baseIndex, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Talla base (la que dibujas)" };
            isBase.Checked += (_, _) =>
            {
                baseIndex = index;
                RefreshSummary();
            };
            var box = new TextBox { Text = names[i], Padding = new Thickness(6, 3, 6, 3), VerticalContentAlignment = VerticalAlignment.Center };
            box.TextChanged += (_, _) =>
            {
                names[index] = box.Text;
                RefreshSummary();
            };
            boxes.Add(box);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
            var up = Glyph("\uE70E", "Subir (talla más pequeña)", () => Swap(index, index - 1));
            var down = Glyph("\uE70D", "Bajar (talla más grande)", () => Swap(index, index + 1));
            var remove = Glyph("\uE711", "Quitar esta talla", () => RemoveAt(index));
            up.IsEnabled = i > 0;
            down.IsEnabled = i < names.Count - 1;
            remove.IsEnabled = names.Count > 1;
            buttons.Children.Add(up);
            buttons.Children.Add(down);
            buttons.Children.Add(remove);
            Grid.SetColumn(box, 1);
            Grid.SetColumn(buttons, 2);
            row.Children.Add(isBase);
            row.Children.Add(box);
            row.Children.Add(buttons);
            rowsPanel.Children.Add(row);
        }
        RefreshSummary();
    }

    private void Swap(int i, int j)
    {
        ReadBoxes();
        if (i < 0 || j < 0 || i >= names.Count || j >= names.Count) return;
        (names[i], names[j]) = (names[j], names[i]);
        if (baseIndex == i) baseIndex = j;
        else if (baseIndex == j) baseIndex = i;
        Rebuild();
    }

    private void RemoveAt(int i)
    {
        ReadBoxes();
        if (names.Count <= 1) return;
        names.RemoveAt(i);
        if (baseIndex > i || baseIndex == names.Count) baseIndex--;
        Rebuild();
    }

    private void RefreshSummary()
    {
        var clean = names.Select(n => n.Trim()).ToArray();
        // Solo si la base pasa a ser otra talla de las que ya había.
        var now = baseIndex < clean.Length ? clean[baseIndex] : "";
        keepShapes.Visibility = now != original.BaseName && original.Names.Contains(now) ? Visibility.Visible : Visibility.Collapsed;
        if (SizeTable.Validate(clean, baseIndex) is { } problem)
        {
            summary.Text = problem;
            summary.Foreground = DialogParts.Res("ErrorBrush");
            return;
        }
        summary.Foreground = DialogParts.Res("MutedTextBrush");
        var steps = clean.Length - 1;
        summary.Text = $"{clean.Length} {(clean.Length == 1 ? "talla" : "tallas")} · base {clean[baseIndex]} · {steps} {(steps == 1 ? "salto" : "saltos")}"
            + (steps > 0 ? $" ({clean[0]} → {clean[1]}{(steps > 1 ? "…" : "")})" : "");
        errorText.Visibility = Visibility.Collapsed;
    }

    private void ShowError(string text)
    {
        errorText.Text = text;
        errorText.Visibility = Visibility.Visible;
    }

    private void Accept()
    {
        ReadBoxes();
        var clean = names.Select(n => n.Trim()).ToArray();
        if (SizeTable.Validate(clean, baseIndex) is { } error)
        {
            ShowError(error);
            return;
        }
        Names = clean;
        BaseIndex = baseIndex;
        KeepShapes = keepShapes.IsChecked == true;
        DialogResult = true;
    }

    private static Button Glyph(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("IconCommand"),
            Content = new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("GlyphFont"), FontSize = 12 },
            ToolTip = tip, Width = 30, Height = 28, Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.Click += (_, _) => click();
        return b;
    }
}
