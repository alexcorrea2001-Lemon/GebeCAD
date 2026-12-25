using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.Ui;
using GebeCAD.Core.Update;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>Los apartados de Ajustes, en su orden.</summary>
internal enum SettingsPage
{
    Look,
    Drawing,
    NewProjects,
    Copies,
    Menus,
    Updates,
    About,
}

/// <summary>
/// Ventana de Ajustes (1.1.0): los apartados a la izquierda y, a la derecha, el elegido con un ajuste por fila. «Actualizaciones» y «Acerca de» también
/// están aquí.
/// </summary>
internal sealed class SettingsWindow : Window
{
    private static readonly (SettingsPage Page, string Icon, string Name)[] Pages =
    [
        (SettingsPage.Look, "\uE790", "Aspecto"), (SettingsPage.Drawing, "\uE70F", "Dibujo"), (SettingsPage.NewProjects, "\uE8A5", "Proyectos nuevos"), (SettingsPage.Copies, "\uE74E", "Copias"),
        (SettingsPage.Menus, "\uE8A9", "Menús y barra"), (SettingsPage.Updates, "\uE895", "Actualizaciones"), (SettingsPage.About, "\uE946", "Acerca de"),
    ];

    /// <summary>A qué distancia atrae el imán (0.54), en píxeles: no depende de lo cerca que se vea el patrón.</summary>
    private static readonly (string Text, int Px)[] SnapChoices = [("Muy cerca", 5), ("Normal", 8), ("Lejos", 14), ("Muy lejos", 22)];

    private static readonly int[] AutosaveChoices = [0, 1, 2, 5, 10, 15, 30];

    private readonly UiSettings working;
    private readonly StackPanel nav = new() { Margin = new Thickness(10, 12, 10, 12) };
    private readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Dictionary<SettingsPage, FrameworkElement> built = [];
    private readonly TextBlock errorText = new() { Foreground = Res("ErrorBrush"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0) };

    private readonly ComboBox unitBox = Combo(190), menuBox = Combo(290), snapPxBox = Combo(150), baseBox = Combo(110), autosaveBox = Combo(190);
    private readonly CheckBox gridBox = new(), snapGridBox = new(), rulersBox = new(), namesBox = new(), snapBox = new(), updatesBox = new(), railBox = new();
    private readonly TextBox gridStepBox = Field(100), seamBox = Field(100), sizesBox = Field(240);
    private readonly TextBlock gridStepTitle = Head(""), seamTitle = Head(""), accentName = Muted("");
    private readonly List<RadioButton> themes = [], accents = [];
    private readonly Button resetQuickBar = new() { Content = "Volver a la de serie", Padding = new Thickness(12, 5, 12, 5) };
    private readonly Button check = new() { Content = "Buscar actualizaciones", Padding = new Thickness(16, 6, 16, 6) };
    private readonly TextBlock checkSays = Muted("");
    private SettingsPage page;
    private LengthUnit seamUnit;

    public SettingsWindow(UiSettings current, SettingsPage first = SettingsPage.Look)
    {
        working = current.Clone();
        seamUnit = LengthUnit.FromCode(working.Unit);
        Title = "Ajustes de GEBECAD";
        (Width, Height, MinWidth, MinHeight) = (820, 580, 720, 420);
        MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        Background = Res("CardBrush");
        Foreground = Res("TextBrush");

        FillChoices();
        ShowValues(working);
        var (themeAtStart, accentAtStart) = (working.Theme, working.Accent);
        Closed += (_, _) =>
        {
            if (!Saved && (Chrome.ThemeManager.Choice != themeAtStart || Chrome.ThemeManager.Accent != accentAtStart)) Chrome.ThemeManager.Apply(themeAtStart, accentAtStart);
        };

        foreach (var (which, icon, name) in Pages)
        {
            if (which == SettingsPage.Updates) nav.Children.Add(new Border { Height = 1, Background = Res("CardBorderBrush"), Margin = new Thickness(10, 8, 10, 8) });
            var row = new Button
            {
                Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, Margin = new Thickness(0, 1, 0, 1), MinHeight = 34,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { new TextBlock { Style = (Style)Application.Current.FindResource("GlyphOnly"), Text = icon, Width = 28, FontSize = 15 }, new TextBlock { Text = name, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center } },
                },
            };
            AutomationProperties.SetName(row, name);
            row.Click += (_, _) => Go(which);
            row.DataContext = which;
            nav.Children.Add(row);
        }

        var reset = new Button { Content = "Restablecer todo", Padding = new Thickness(14, 6, 14, 6), ToolTip = "Todos los ajustes como venían de serie. No se guarda hasta pulsar «Guardar»" };
        reset.Click += (_, _) => ResetToDefaults();
        var ok = PrimaryBtn("Guardar", () => Accept());
        (ok.Padding, ok.Margin) = (new Thickness(20, 6, 20, 6), new Thickness(0, 0, 8, 0));
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(18, 6, 18, 6) };
        var foot = new DockPanel { Margin = new Thickness(16, 11, 16, 12) };
        DockPanel.SetDock(reset, Dock.Left);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { ok, cancel } };
        DockPanel.SetDock(right, Dock.Right);
        foreach (UIElement e in new UIElement[] { reset, right, errorText }) foot.Children.Add(e);

        var bottom = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Child = foot };
        var left = new Border { Width = 212, Background = Res("InspectorBackBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0), Child = nav };
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(left, Dock.Left);
        Content = new DockPanel { Background = Res("CardBrush"), Children = { bottom, left, scroller } };
        Go(first);
    }

    /// <summary>Ajustes aceptados (solo válido si <see cref="Saved"/>).</summary>
    public UiSettings Result => working;

    /// <summary>Se ha pulsado «Guardar».</summary>
    public bool Saved { get; private set; }

    /// <summary>Hay una versión nueva y se ha pulsado instalarla: la ventana principal sigue desde aquí.</summary>
    public bool InstallAfter { get; private set; }

    /// <summary>¿Se ve el apartado entero, sin barra de desplazamiento? (Prueba de humo.)</summary>
    internal bool Fits => scroller.ScrollableHeight < 1;

    /// <summary>Un margen mal escrito no se guarda, y se enseña el apartado donde está. (Prueba de humo.)</summary>
    internal bool RefusesWrongSeam()
    {
        seamBox.Text = "mucho";
        Go(SettingsPage.Look);
        return !Accept() && !Saved && page == SettingsPage.NewProjects && errorText.Text.Length > 0;
    }

    /// <summary>Enseña ese apartado.</summary>
    internal void Go(SettingsPage to)
    {
        page = to;
        foreach (var row in nav.Children.OfType<Button>()) row.Tag = row.DataContext is SettingsPage p && p == to ? "on" : null;
        if (!built.TryGetValue(to, out var content)) built[to] = content = Build(to);
        errorText.Text = "";
        scroller.Content = content;
        scroller.ScrollToTop();
    }

    // ---------- Los apartados ----------

    private Border Build(SettingsPage which)
    {
        var rows = new StackPanel { Children = { new TextBlock { Text = Pages.First(p => p.Page == which).Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) } } };
        void Add(params FrameworkElement[] more)
        {
            foreach (var row in more) rows.Children.Add(row);
            // La última fila no lleva raya debajo.
            if (rows.Children[^1] is Border last) last.BorderThickness = new Thickness(0);
        }
        switch (which)
        {
            case SettingsPage.Look:
                var tiles = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var t in themes) tiles.Children.Add(t);
                var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                foreach (var a in accents) dots.Children.Add(a);
                accentName.HorizontalAlignment = HorizontalAlignment.Right;
                Add(Row("Modo de color", "Se ve al momento. «Cancelar» lo deja como estaba.", tiles), Row("Color principal", "La herramienta elegida y los botones importantes.", new StackPanel { Children = { dots, accentName } }),
                    Row("Unidad de medida", "Para escribir y ver las medidas.", unitBox));
                break;
            case SettingsPage.Drawing:
                Add(Row("Rejilla", null, gridBox), Row(gridStepTitle, null, gridStepBox), Row("Pegar a la rejilla", "Los puntos nuevos y los que arrastres caen en sus cruces.", snapGridBox), Row("Regla en los bordes", null, rulersBox),
                    Row("Nombres de los puntos", null, namesBox), Row("Imán a los puntos", "Un clic cerca de un punto usa ese punto.", snapBox), Row("A qué distancia atrae el imán", null, snapPxBox));
                break;
            case SettingsPage.NewProjects:
                Add(Row(seamTitle, Muted("El que llevan las piezas al crearlas."), seamBox), Row("Tallas", "De menor a mayor, separadas por comas.", sizesBox), Row("Talla base", "La que se dibuja; de ella salen las demás.", baseBox));
                break;
            case SettingsPage.Copies:
                Add(Row("Copia de recuperación", "Si GEBECAD se cierra de golpe, al abrirlo te ofrece recuperar el trabajo. No sustituye a tu archivo: guarda con Ctrl+S.", autosaveBox));
                break;
            case SettingsPage.Menus:
                Add(Row("Menú de arriba", null, menuBox), Row("Barra rápida solo con iconos", "La de la izquierda, sin los nombres.", railBox),
                    Row("Herramientas de la barra rápida", "Para poner o quitar una, clic derecho en ella o en el menú de arriba.", resetQuickBar));
                break;
            case SettingsPage.Updates:
                var web = new Button { Content = "Abrir la página", Padding = new Thickness(12, 5, 12, 5) };
                web.Click += (_, _) => Update.UpdateService.OpenPage();
                Add(Row(Head($"GEBECAD {App.CurrentVersion}"), checkSays, check), Row("Buscar al abrir GEBECAD", "Se conecta a GitHub solo para eso. Si está quitado, no se conecta nunca, salvo que pulses el botón.", updatesBox), Row("Descargarla a mano", "Por si el botón no puede. El instalador se pone encima de la que tienes.", web));
                break;
            default:
                AddAbout(Add);
                break;
        }
        return new Border { Padding = new Thickness(28, 22, 28, 16), Child = rows };
    }

    private static void AddAbout(Action<FrameworkElement[]> add)
    {
        // El icono trae varios tamaños: se usa el más grande para que el logo se vea nítido.
        var frames = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/gebecad.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        var logo = new Image { Source = frames.OrderByDescending(f => f.PixelWidth).First(), Width = 72, Height = 72, Margin = new Thickness(0, 0, 18, 0) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 14),
            Children =
            {
                logo,
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new TextBlock { Text = "GEBECAD Professional", FontSize = 17, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = $"Versión {App.CurrentVersion}", Margin = new Thickness(0, 2, 0, 0) }, Muted("Patronaje textil para Windows, gratis y sin conexión.") },
                },
            },
        };
        var web = new Button { Content = "Abrir en el navegador", Padding = new Thickness(12, 5, 12, 5) };
        web.Click += (_, _) => Open("https://github.com/alexcorrea2001-Lemon/GebeCAD");
        FrameworkElement license = new Border();
        if (LicenseFile() is { } file)
        {
            var read = new Button { Content = "Leer la licencia", Padding = new Thickness(12, 5, 12, 5) };
            read.Click += (_, _) => Open(file);
            license = read;
        }
        add([head, Row("Dueño", null, new TextBlock { Text = "Jose Alejandro Correa Vargas\nalexcorrea2001-Lemon", TextAlignment = TextAlignment.Right, FontSize = 13, LineHeight = 19 }),
            Row("Licencia", "Gratis para todos, también en talleres y empresas. No se puede vender. Apache 2.0 con Commons Clause. © 2026", license),
            Row("Privacidad", "No recopila datos. Solo se conecta a Internet para buscar actualizaciones.", new Border()), Row("Página del proyecto", null, web)]);
    }

    /// <summary>La licencia que se instala con el programa; null si no está (al probarlo sin instalar).</summary>
    private static string? LicenseFile() =>
        new[] { InstallLayout.FromAppDirectory(AppContext.BaseDirectory)?.Root, AppContext.BaseDirectory }.OfType<string>().Select(d => Path.Combine(d, "LICENCIA.txt")).FirstOrDefault(File.Exists);

    private static void Open(string what)
    {
        try
        {
            Process.Start(new ProcessStartInfo(what) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            // Sin programa para abrirlo no hay nada que hacer.
        }
    }

    // ---------- Actualizaciones ----------

    /// <summary>Mira si hay una versión nueva y lo dice aquí mismo.</summary>
    internal async Task LookForUpdate()
    {
        check.IsEnabled = false;
        checkSays.Text = "Buscando…";
        var (newer, says) = await Update.UpdateService.LookAsync();
        check.IsEnabled = true;
        ShowFound(newer, says);
    }

    /// <summary>Lo que se ha encontrado: si hay una versión nueva, el mismo botón pasa a instalarla.</summary>
    internal void ShowFound(AppVersion? newer, string says)
    {
        checkSays.Text = says;
        if (newer is null) return;
        check.Content = $"Ver e instalar la {newer}";
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accent) check.Style = accent;
        check.Click -= Check_Click;
        check.Click += (_, _) =>
        {
            // Lo cambiado en la ventana se guarda antes de seguir.
            InstallAfter = true;
            if (!Accept()) InstallAfter = false;
        };
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await LookForUpdate();

    // ---------- Filas ----------

    private static TextBlock Head(string text) => new() { Text = text, FontSize = 13.5, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Muted(string text) => new() { Text = text, FontSize = 12, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), LineHeight = 17 };

    private static ComboBox Combo(double width) => new() { Width = width };

    private static TextBox Field(double width) => new() { Width = width };

    private static Border Row(string title, string? more, FrameworkElement control) => Row(Head(title), more is null ? null : Muted(more), control);

    /// <summary>Un ajuste: a la izquierda qué es, a la derecha el control. En los de sí o no vale pulsar en cualquier sitio de la fila.</summary>
    private static Border Row(TextBlock title, TextBlock? more, FrameworkElement control)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0), Children = { title } };
        if (more is not null) words.Children.Add(more);
        control.VerticalAlignment = VerticalAlignment.Center;
        control.HorizontalAlignment = HorizontalAlignment.Right;
        if (control is ComboBox or TextBox or CheckBox) AutomationProperties.SetName(control, title.Text);
        var grid = new Grid { MinHeight = 34 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(control, 1);
        grid.Children.Add(words);
        grid.Children.Add(control);
        if (control is CheckBox box)
        {
            // Sin texto al lado: que no guarde sitio para él.
            (box.MinWidth, box.Padding) = (0, new Thickness(0));
            (words.Background, words.Cursor) = (Brushes.Transparent, Cursors.Hand);
            words.MouseLeftButtonUp += (_, _) => box.IsChecked = box.IsChecked != true;
        }
        return new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 9, 0, 9), Child = grid };
    }

    /// <summary>Un cuadrito con la ventana de GEBECAD en pequeño, en claro o en oscuro.</summary>
    private static UIElement Sample(bool dark)
    {
        Brush Of(string key) => Chrome.ThemeManager.Brush(ThemePalette.Ui(dark)[key]);
        var bar = new Border { Height = 10, Background = Of("CardBrush"), BorderBrush = Of("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        var side = new Border { Width = 16, Background = Of("CardBrush"), BorderBrush = Of("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0) };
        var piece = new Border { Width = 26, Height = 20, CornerRadius = new CornerRadius(2), BorderBrush = Of("AccentBrush"), BorderThickness = new Thickness(1.6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(side, Dock.Left);
        return new DockPanel { Background = Of("InspectorBackBrush"), Children = { bar, side, piece } };
    }

    /// <summary>Cuatro cuadritos blancos: el color que tenga Windows.</summary>
    private static UniformGrid WindowsMark()
    {
        var mark = new UniformGrid { Rows = 2, Columns = 2, Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 4; i++) mark.Children.Add(new Border { Background = Brushes.White, Margin = new Thickness(0.5) });
        return mark;
    }

    private void FillChoices()
    {
        foreach (var (theme, name) in new[] { (AppTheme.Light, "Claro"), (AppTheme.Dark, "Oscuro"), (AppTheme.System, "Windows") })
        {
            UIElement picture = Sample(theme == AppTheme.Dark);
            if (theme == AppTheme.System)
            {
                // Mitad claro y mitad oscuro: el que tenga Windows.
                var night = Sample(true);
                night.Clip = new RectangleGeometry(new Rect(40, 0, 40, 50));
                picture = new Grid { Children = { picture, night } };
            }
            var option = new RadioButton
            {
                Style = (Style)Application.Current.FindResource("PlotChip"), GroupName = "tema", Tag = theme, Padding = new Thickness(5, 5, 5, 4), Margin = new Thickness(8, 0, 0, 0),
                ToolTip = theme == AppTheme.System ? "El que tengas en Windows, claro u oscuro" : null,
                Content = new StackPanel
                {
                    Children =
                    {
                        new Border { Width = 80, Height = 50, ClipToBounds = true, BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), Child = picture },
                        new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) },
                    },
                },
            };
            AutomationProperties.SetName(option, "Modo " + name);
            option.Checked += (_, _) => Try();
            themes.Add(option);
        }
        foreach (var name in ThemePalette.AccentNames)
        {
            var sample = Chrome.ThemeManager.Brush(ThemePalette.Ui(false, name, Chrome.ThemeManager.SystemAccentColor())["AccentBrush"]);
            UIElement dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = sample };
            // El de Windows lleva su dibujo: su color puede ser igual que otro.
            if (name == ThemePalette.SystemAccent) dot = new Grid { Children = { dot, WindowsMark() } };
            var option = new RadioButton { Style = (Style)Application.Current.FindResource("PlotChip"), GroupName = "acento", Tag = name, Content = dot, Padding = new Thickness(5), Margin = new Thickness(6, 0, 0, 0), ToolTip = name };
            AutomationProperties.SetName(option, name);
            option.Checked += (_, _) =>
            {
                accentName.Text = name;
                Try();
            };
            accents.Add(option);
        }
        // Se ve al momento; al poner los valores de partida no hace falta.
        void Try()
        {
            if (IsLoaded) Chrome.ThemeManager.Apply(SelectedTheme, SelectedAccent);
        }

        unitBox.Items.Add(new ComboBoxItem { Content = "Centímetros (cm)", Tag = "cm" });
        unitBox.Items.Add(new ComboBoxItem { Content = "Milímetros (mm)", Tag = "mm" });
        unitBox.SelectionChanged += (_, _) => ConvertToSelectedUnit();
        foreach (var (text, px) in SnapChoices) snapPxBox.Items.Add(new ComboBoxItem { Content = text, Tag = px, ToolTip = $"{px} píxeles" });
        foreach (var m in AutosaveChoices) autosaveBox.Items.Add(new ComboBoxItem { Content = m == 0 ? "Desactivada" : $"Cada {m} minuto{(m == 1 ? "" : "s")}", Tag = m });
        menuBox.Items.Add(new ComboBoxItem { Content = "Pestañas con los botones a la vista", Tag = MenuStyle.Tabs });
        menuBox.Items.Add(new ComboBoxItem { Content = "Menús que se despliegan", Tag = MenuStyle.Menus });
        sizesBox.TextChanged += (_, _) => RefreshBase(baseBox.SelectedItem as string);
        (resetQuickBar.IsEnabled, resetQuickBar.ToolTip) = (working.QuickBar is not null, "Las herramientas que trae GEBECAD");
        resetQuickBar.Click += (_, _) => ForgetQuickBar();
        check.Click += Check_Click;
        checkSays.Text = "La versión que tienes.";
    }

    private void ForgetQuickBar()
    {
        if (working.QuickBar is null) return;
        working.QuickBar = null;
        (resetQuickBar.Content, resetQuickBar.IsEnabled) = ("Se cambia al guardar", false);
    }

    private void ShowValues(UiSettings s)
    {
        foreach (var t in themes) t.IsChecked = t.Tag is AppTheme theme && theme == s.Theme;
        var known = ThemePalette.AccentNames.Contains(s.Accent) ? s.Accent : ThemePalette.DefaultAccent;
        foreach (var a in accents) a.IsChecked = a.Tag as string == known;
        unitBox.SelectedIndex = s.Unit == "mm" ? 1 : 0;
        gridBox.IsChecked = s.ShowGrid;
        gridStepBox.Text = seamUnit.Format(s.GridStepMm);
        snapGridBox.IsChecked = s.SnapToGrid;
        rulersBox.IsChecked = s.ShowRulers;
        namesBox.IsChecked = s.ShowPointNames;
        snapBox.IsChecked = s.SnapToPoints;
        snapPxBox.SelectedIndex = Array.IndexOf(SnapChoices, SnapChoices.MinBy(c => Math.Abs(c.Px - s.SnapPx)));
        seamBox.Text = seamUnit.Format(s.DefaultSeamMm);
        sizesBox.Text = string.Join(", ", s.DefaultSizes);
        RefreshBase(s.DefaultSizes[s.DefaultBaseIndex]);
        autosaveBox.SelectedIndex = Math.Max(0, Array.IndexOf(AutosaveChoices, s.AutosaveMinutes));
        updatesBox.IsChecked = s.CheckUpdatesOnStart;
        railBox.IsChecked = s.RailCollapsed;
        menuBox.SelectedIndex = (int)s.MenuStyle;
        UnitTitles();
    }

    private void UnitTitles() => (gridStepTitle.Text, seamTitle.Text) = ($"Cada cuánto va la rejilla ({seamUnit.Symbol})", $"Margen de costura ({seamUnit.Symbol})");

    private AppTheme SelectedTheme => themes.FirstOrDefault(t => t.IsChecked == true)?.Tag is AppTheme t ? t : AppTheme.System;

    private string SelectedAccent => accents.FirstOrDefault(a => a.IsChecked == true)?.Tag as string ?? ThemePalette.DefaultAccent;

    private string SelectedUnitCode => (unitBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "cm";

    private void ConvertToSelectedUnit()
    {
        var newUnit = LengthUnit.FromCode(SelectedUnitCode);
        if (seamUnit.TryParse(seamBox.Text, out var mm)) seamBox.Text = newUnit.Format(mm);
        if (seamUnit.TryParse(gridStepBox.Text, out var step)) gridStepBox.Text = newUnit.Format(step);
        seamUnit = newUnit;
        UnitTitles();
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
        // Las medidas de serie, en la unidad de serie.
        unitBox.SelectedIndex = 0;
        ShowValues(new UiSettings());
        ForgetQuickBar();
        errorText.Text = "";
    }

    /// <summary>Lo que está mal escrito se dice, y se enseña el apartado donde está.</summary>
    private bool Wrong(SettingsPage where, string text, UIElement field)
    {
        Go(where);
        errorText.Text = text;
        field.Focus();
        return false;
    }

    private bool Accept()
    {
        if (!seamUnit.TryParse(seamBox.Text, out var seamMm) || PieceEntity.ValidateSeam(seamMm) is not null) return Wrong(SettingsPage.NewProjects, "El margen de costura no es válido (entre 0 y 100 cm).", seamBox);
        if (!seamUnit.TryParse(gridStepBox.Text, out var gridMm) || gridMm is not (>= 1 and <= 1000)) return Wrong(SettingsPage.Drawing, "La rejilla va cada 0,1 cm como poco y cada 100 cm como mucho.", gridStepBox);
        var sizes = ParseSizes();
        var baseIndex = Array.IndexOf(sizes, baseBox.SelectedItem as string);
        if (SizeTable.Validate(sizes, baseIndex) is { } sizeError) return Wrong(SettingsPage.NewProjects, sizeError, sizesBox);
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
        working.MenuStyle = (MenuStyle)Math.Max(0, menuBox.SelectedIndex);
        Saved = true;
        Close();
        return true;
    }
}
