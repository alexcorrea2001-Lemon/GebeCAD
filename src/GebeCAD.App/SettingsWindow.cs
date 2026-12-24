using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Ventana de Ajustes: medidas, dibujo, proyectos nuevos, seguridad del trabajo, actualizaciones e interfaz.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly UiSettings working;
    private readonly ComboBox unitBox = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox themeBox = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox menuBox = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox accentBox = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CheckBox gridBox = Check("Mostrar la rejilla");
    private readonly TextBox gridStepBox = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock gridStepLabel = Label("");
    private readonly CheckBox snapGridBox = Check("Pegar a la rejilla (los puntos nuevos y los que arrastres caen en sus cruces)");
    private readonly CheckBox rulersBox = Check("Regla en los bordes del dibujo");
    private readonly CheckBox namesBox = Check("Mostrar los nombres de los puntos");
    private readonly CheckBox snapBox = Check("Imán a los puntos (al hacer clic cerca de un punto, se usa ese punto)");
    private readonly ComboBox snapPxBox = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox seamBox = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock seamLabel = Label("");
    private readonly TextBox sizesBox = new();
    private readonly ComboBox baseBox = new() { MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox autosaveBox = new() { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CheckBox updatesBox = Check("Buscar actualizaciones al abrir GEBECAD (se conecta a GitHub solo para eso)");
    private readonly CheckBox railBox = Check("Barra rápida compacta (solo iconos)");
    private readonly Button resetQuickBar = new() { Content = "Restablecer barra rápida", Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock errorText = new() { Foreground = DialogParts.Res("ErrorBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 8) };
    private LengthUnit seamUnit;

    /// <summary>A qué distancia atrae el imán (0.54), en píxeles: no depende de lo cerca que se vea el patrón.</summary>
    private static readonly (string Text, int Px)[] SnapChoices = [("Muy cerca (5 píxeles)", 5), ("Normal (8 píxeles)", 8), ("Lejos (14 píxeles)", 14), ("Muy lejos (22 píxeles)", 22)];

    private static readonly int[] AutosaveChoices = [0, 1, 2, 5, 10, 15, 30];

    public SettingsWindow(UiSettings current)
    {
        working = current.Clone();
        seamUnit = LengthUnit.FromCode(working.Unit);
        Title = "Ajustes de GEBECAD";
        Width = 540;
        Height = 680;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Background = DialogParts.Res("InspectorBackBrush");

        foreach (var (text, px) in SnapChoices) snapPxBox.Items.Add(new ComboBoxItem { Content = text, Tag = px });
        snapPxBox.SelectedIndex = Array.IndexOf(SnapChoices, SnapChoices.MinBy(c => Math.Abs(c.Px - working.SnapPx)));
        unitBox.Items.Add(new ComboBoxItem { Content = "Centímetros (cm)", Tag = "cm" });
        unitBox.Items.Add(new ComboBoxItem { Content = "Milímetros (mm)", Tag = "mm" });
        unitBox.SelectedIndex = working.Unit == "mm" ? 1 : 0;
        // Apariencia (0.25): como Windows, clara u oscura. Se ve al momento; «Cancelar» la deja como estaba.
        themeBox.Items.Add(new ComboBoxItem { Content = "Como Windows", Tag = GebeCAD.Core.Ui.AppTheme.System });
        themeBox.Items.Add(new ComboBoxItem { Content = "Claro", Tag = GebeCAD.Core.Ui.AppTheme.Light });
        themeBox.Items.Add(new ComboBoxItem { Content = "Oscuro", Tag = GebeCAD.Core.Ui.AppTheme.Dark });
        themeBox.SelectedIndex = (int)working.Theme;
        // Color de acento (0.26): una muestra de cada color; «Como Windows» toma el de Windows.
        foreach (var name in GebeCAD.Core.Ui.ThemePalette.AccentNames)
        {
            var sample = GebeCAD.Core.Ui.ThemePalette.Ui(false, name, Chrome.ThemeManager.SystemAccentColor())["AccentBrush"];
            accentBox.Items.Add(new ComboBoxItem
            {
                Tag = name,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Chrome.ThemeManager.Brush(sample), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            });
        }
        accentBox.SelectedIndex = Math.Max(0, GebeCAD.Core.Ui.ThemePalette.AccentNames.ToList().IndexOf(working.Accent));
        var (themeAtStart, accentAtStart) = (working.Theme, working.Accent);
        themeBox.SelectionChanged += (_, _) => Chrome.ThemeManager.Apply(SelectedTheme, SelectedAccent);
        accentBox.SelectionChanged += (_, _) => Chrome.ThemeManager.Apply(SelectedTheme, SelectedAccent);
        Closed += (_, _) =>
        {
            if (DialogResult != true && (Chrome.ThemeManager.Choice != themeAtStart || Chrome.ThemeManager.Accent != accentAtStart))
                Chrome.ThemeManager.Apply(themeAtStart, accentAtStart);
        };
        unitBox.SelectionChanged += (_, _) => ConvertSeamToSelectedUnit();

        gridBox.IsChecked = working.ShowGrid;
        gridStepBox.Text = seamUnit.Format(working.GridStepMm);
        gridStepLabel.Text = $"Cada cuánto va la rejilla ({seamUnit.Symbol})";
        snapGridBox.IsChecked = working.SnapToGrid;
        rulersBox.IsChecked = working.ShowRulers;
        namesBox.IsChecked = working.ShowPointNames;
        snapBox.IsChecked = working.SnapToPoints;
        seamBox.Text = seamUnit.Format(working.DefaultSeamMm);
        seamLabel.Text = $"Margen de costura de las piezas nuevas ({seamUnit.Symbol})";
        sizesBox.Text = string.Join(", ", working.DefaultSizes);
        sizesBox.TextChanged += (_, _) => RefreshBase(baseBox.SelectedItem as string);
        RefreshBase(working.DefaultSizes[working.DefaultBaseIndex]);
        foreach (var m in AutosaveChoices)
            autosaveBox.Items.Add(new ComboBoxItem { Content = m == 0 ? "Desactivado" : $"Cada {m} minuto{(m == 1 ? "" : "s")}", Tag = m });
        autosaveBox.SelectedIndex = Math.Max(0, Array.IndexOf(AutosaveChoices, working.AutosaveMinutes));
        updatesBox.IsChecked = working.CheckUpdatesOnStart;
        railBox.IsChecked = working.RailCollapsed;

        var panel = new StackPanel { Margin = new Thickness(16, 16, 16, 8) };
        panel.Children.Add(Card("Apariencia", Label("Modo de color"), themeBox, Spacer(), Label("Color de acento (herramienta elegida, botones principales)"), accentBox,
            Hint("«Como Windows» sigue el modo claro u oscuro y el color de acento que tengas en Windows. Se ve al momento; «Cancelar» lo deja como estaba.")));
        panel.Children.Add(Card("Medidas", Label("Unidad para escribir y ver las medidas"), unitBox));
        panel.Children.Add(Card("Dibujo", gridBox, gridStepLabel, gridStepBox, Spacer(), snapGridBox, rulersBox, namesBox, snapBox, Label("A qué distancia atrae el imán"), snapPxBox));
        panel.Children.Add(Card("Proyectos nuevos", seamLabel, seamBox, Spacer(),
            Label("Tallas, de menor a mayor, separadas por comas"), sizesBox, Spacer(), Label("Talla base"), baseBox));
        panel.Children.Add(Card("Seguridad del trabajo", Label("Copia de recuperación automática"), autosaveBox,
            Hint("Si GEBECAD se cierra de forma inesperada, al volver a abrirlo te ofrecerá recuperar el trabajo. La copia no sustituye a tu archivo: guarda con Ctrl+S.")));
        panel.Children.Add(Card("Actualizaciones", updatesBox, Hint("Si está desactivado, GEBECAD nunca se conecta a Internet salvo que pulses Ayuda → Buscar actualizaciones.")));
        menuBox.Items.Add(new ComboBoxItem { Content = "Pestañas con los botones a la vista", Tag = GebeCAD.Core.Ui.MenuStyle.Tabs });
        menuBox.Items.Add(new ComboBoxItem { Content = "Menús que se despliegan y últimas herramientas", Tag = GebeCAD.Core.Ui.MenuStyle.Menus });
        menuBox.SelectedIndex = (int)working.MenuStyle;
        resetQuickBar.Click += (_, _) =>
        {
            working.QuickBar = null;
            resetQuickBar.Content = "Se restablecerá al guardar";
            resetQuickBar.IsEnabled = false;
        };
        panel.Children.Add(Card("Interfaz", Label("Menú de arriba"), menuBox, Spacer(), railBox, resetQuickBar,
            Hint("Vuelve a poner en la barra rápida las herramientas de serie. Para añadir o quitar una, usa el clic derecho en la cinta o en la barra.")));
        panel.Children.Add(errorText);

        var reset = new Button { Content = "Restablecer", Padding = new Thickness(14, 5, 14, 5) };
        reset.Click += (_, _) => ResetToDefaults();
        var ok = new Button { Content = "Guardar", IsDefault = true, Padding = new Thickness(18, 5, 18, 5), Margin = new Thickness(0, 0, 8, 0) };
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accent) ok.Style = accent;
        ok.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(18, 5, 18, 5) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(ok);
        right.Children.Add(cancel);
        var buttons = new DockPanel { Margin = new Thickness(16, 8, 16, 16), LastChildFill = false };
        DockPanel.SetDock(right, Dock.Right);
        buttons.Children.Add(right);
        buttons.Children.Add(reset);

        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    /// <summary>Ajustes aceptados (solo válido si DialogResult es true).</summary>
    public UiSettings Result => working;

    private static CheckBox Check(string text) =>
        new() { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 2, 0, 8) };

    private static TextBlock Label(string text) =>
        new() { Text = text, Foreground = DialogParts.Res("MutedTextBrush"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };

    private static TextBlock Hint(string text) =>
        new() { Text = text, Foreground = DialogParts.Res("MutedTextBrush"), FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };

    private static FrameworkElement Spacer() => new Border { Height = 10 };

    private static Border Card(string title, params UIElement[] children)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("CardTitle") });
        foreach (var c in children) stack.Children.Add(c);
        return new Border { Style = (Style)Application.Current.FindResource("Card"), Child = stack };
    }

    private GebeCAD.Core.Ui.AppTheme SelectedTheme => (themeBox.SelectedItem as ComboBoxItem)?.Tag is GebeCAD.Core.Ui.AppTheme t ? t : GebeCAD.Core.Ui.AppTheme.System;

    private string SelectedAccent => (accentBox.SelectedItem as ComboBoxItem)?.Tag as string ?? GebeCAD.Core.Ui.ThemePalette.DefaultAccent;

    private string SelectedUnitCode => (unitBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "cm";

    private void ConvertSeamToSelectedUnit()
    {
        var newUnit = LengthUnit.FromCode(SelectedUnitCode);
        if (seamUnit.TryParse(seamBox.Text, out var mm)) seamBox.Text = newUnit.Format(mm);
        if (seamUnit.TryParse(gridStepBox.Text, out var step)) gridStepBox.Text = newUnit.Format(step);
        gridStepLabel.Text = $"Cada cuánto va la rejilla ({newUnit.Symbol})";
        seamUnit = newUnit;
        seamLabel.Text = $"Margen de costura de las piezas nuevas ({seamUnit.Symbol})";
    }

    private string[] ParseSizes() => sizesBox.Text.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private void RefreshBase(string? keep)
    {
        var names = ParseSizes();
        baseBox.ItemsSource = names;
        baseBox.SelectedItem = names.Contains(keep) ? keep : names.Length > 0 ? names[names.Length / 2] : null;
    }

    private void ResetToDefaults()
    {
        var d = new UiSettings();
        unitBox.SelectedIndex = 0;
        themeBox.SelectedIndex = (int)d.Theme;
        accentBox.SelectedIndex = GebeCAD.Core.Ui.ThemePalette.AccentNames.ToList().IndexOf(d.Accent);
        gridBox.IsChecked = d.ShowGrid;
        gridStepBox.Text = seamUnit.Format(d.GridStepMm);
        snapGridBox.IsChecked = d.SnapToGrid;
        rulersBox.IsChecked = d.ShowRulers;
        namesBox.IsChecked = d.ShowPointNames;
        snapBox.IsChecked = d.SnapToPoints;
        snapPxBox.SelectedIndex = Array.FindIndex(SnapChoices, c => c.Px == d.SnapPx);
        seamBox.Text = seamUnit.Format(d.DefaultSeamMm);
        sizesBox.Text = string.Join(", ", d.DefaultSizes);
        RefreshBase(d.DefaultSizes[d.DefaultBaseIndex]);
        autosaveBox.SelectedIndex = Array.IndexOf(AutosaveChoices, d.AutosaveMinutes);
        updatesBox.IsChecked = d.CheckUpdatesOnStart;
        railBox.IsChecked = d.RailCollapsed;
        menuBox.SelectedIndex = (int)d.MenuStyle;
        errorText.Text = "";
    }

    private void Accept()
    {
        if (!seamUnit.TryParse(seamBox.Text, out var seamMm) || PieceEntity.ValidateSeam(seamMm) is not null)
        {
            errorText.Text = $"El margen de costura no es válido (entre 0 y 100 cm).";
            seamBox.Focus();
            return;
        }
        if (!seamUnit.TryParse(gridStepBox.Text, out var gridMm) || gridMm is not (>= 1 and <= 1000))
        {
            errorText.Text = "La rejilla tiene que ir cada 0,1 cm como poco y cada 100 cm como mucho.";
            gridStepBox.Focus();
            return;
        }
        var sizes = ParseSizes();
        var baseIndex = Array.IndexOf(sizes, baseBox.SelectedItem as string);
        if (SizeTable.Validate(sizes, baseIndex) is { } sizeError)
        {
            errorText.Text = sizeError;
            sizesBox.Focus();
            return;
        }
        working.Unit = SelectedUnitCode;
        working.Theme = SelectedTheme;
        working.Accent = SelectedAccent;
        working.ShowGrid = gridBox.IsChecked == true;
        working.GridStepMm = gridMm;
        working.SnapToGrid = snapGridBox.IsChecked == true;
        working.ShowRulers = rulersBox.IsChecked == true;
        working.ShowPointNames = namesBox.IsChecked == true;
        working.SnapToPoints = snapBox.IsChecked == true;
        working.SnapPx = SnapChoices[Math.Max(0, snapPxBox.SelectedIndex)].Px;
        working.DefaultSeamMm = seamMm;
        working.DefaultSizes = sizes;
        working.DefaultBaseIndex = baseIndex;
        working.AutosaveMinutes = (int)((autosaveBox.SelectedItem as ComboBoxItem)?.Tag ?? 5);
        working.CheckUpdatesOnStart = updatesBox.IsChecked == true;
        working.RailCollapsed = railBox.IsChecked == true;
        working.MenuStyle = (GebeCAD.Core.Ui.MenuStyle)Math.Max(0, menuBox.SelectedIndex);
        DialogResult = true;
    }
}
