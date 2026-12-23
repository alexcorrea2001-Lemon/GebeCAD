using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>Qué se ha pedido en «Mis patrones» al cerrarla.</summary>
internal enum LibraryChoice
{
    None,
    Open,
    Bring,
    SaveHere,
}

/// <summary>
/// «Mis patrones» (0.39; rediseño en la 0.40): los patrones de la carpeta, cada uno con su dibujo. A la izquierda, las carpetas (temporada › cliente o
/// marca › modelo); arriba, el buscador; a la derecha, la ficha del elegido con sus piezas y lo que se puede hacer con él.
/// </summary>
internal sealed class LibraryWindow : Window
{
    private const int MaxRows = 400;

    private readonly Func<string?> rootOf;
    private readonly Action<string> setRoot;
    private readonly TextBlock rootText = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedTextBrush"), FontSize = 12 };
    private readonly TextBox search = new() { Padding = new Thickness(36, 7, 8, 7), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14 };
    private readonly TextBlock searchHint = new()
    {
        Text = "Buscar por nombre, pieza, categoría o descripción", IsHitTestVisible = false, Margin = new Thickness(39, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 14,
        VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedTextBrush"),
    };
    private readonly ComboBox category = new() { Width = 172, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Solo los patrones con piezas de esa categoría", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ComboBox order = new() { Width = 156, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Cómo se ordenan", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ListBox folders = PlainList();
    private readonly ListBox files = PlainList();
    private readonly TextBlock place = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock countText = new() { Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 1) };
    private readonly TextBlock emptyText = new() { Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 90, 0, 0) };
    private readonly TextBox folderName = Box();
    private readonly TextBlock folderCaption = Caption("");
    private readonly PiecesPicture picture = new() { Height = 170, Framed = true };
    private readonly StackPanel pieceRows = new();
    private readonly StackPanel facts = new() { Margin = new Thickness(0, 8, 0, 10) };
    private readonly TextBlock title = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock piecesTitle = Heading("Piezas");
    private readonly CheckBox prefix = new() { Content = new TextBlock { Text = "Con el nombre del modelo delante", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 0, 0, 6), ToolTip = "«Delantero» llega como «313 Delantero»" };
    private readonly TextBlock message = Message();
    private readonly Button open, bring, saveHere, inWindows;
    private readonly Button tilesButton, listButton;
    private readonly Action<bool> saveView;
    private Button make = null!;
    private readonly List<(CheckBox Box, int Id, PiecesPicture Icon)> pieceBoxes = [];
    private readonly Grid body = new();
    private readonly Border start, searchBand;
    private static readonly System.Globalization.CultureInfo Spanish = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
    private readonly TextBlock lost = new() { Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
    private Border newFolder = null!;
    private DockPanel card = null!;
    private bool asList;

    private PatternLibrary? library;
    private CancellationTokenSource stop = new();
    private (LibraryFile File, PatternDocument Doc)? shown;
    private bool filling;

    public LibraryWindow(Func<string?> root, Action<string> setRoot, bool asList = false, Action<bool>? saveView = null)
    {
        (rootOf, this.setRoot, this.asList, this.saveView) = (root, setRoot, asList, saveView ?? (_ => { }));
        Title = "Mis patrones";
        Width = 1160;
        Height = 720;
        MinWidth = 900;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Res("InspectorBackBrush");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        FontSize = 13;
        Foreground = Res("TextBrush");

        open = PrimaryBtn("Abrir", () => Finish(LibraryChoice.Open), "Abre el patrón elegido (también con doble clic)");
        bring = Btn("Traer piezas", () => Finish(LibraryChoice.Bring), "Copia las piezas marcadas al patrón que tienes abierto; este no cambia");
        saveHere = Btn("Guardar aquí el patrón abierto…", () => Finish(LibraryChoice.SaveHere), "Guarda en la carpeta elegida el patrón que tienes abierto");
        inWindows = Btn("Ver la carpeta en Windows", ShowInWindows, "Para cambiar nombres, mover o borrar archivos");
        order.Items.Add("Por nombre");
        order.Items.Add("El último primero");
        order.SelectedIndex = 0;
        tilesButton = ViewButton("IconTiles", "Ver los dibujos", false);
        listButton = ViewButton("IconRows", "Ver como lista", true);
        start = StartCard();

        BuildBody();
        SetView(asList, save: false);
        var middle = new Grid { Children = { body, start } };
        searchBand = SearchBand();
        DockPanel.SetDock(searchBand, Dock.Top);
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel { Children = { searchBand, foot, middle } };

        search.TextChanged += (_, _) =>
        {
            searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshFiles();
        };
        category.SelectionChanged += (_, _) => RefreshFiles();
        order.SelectionChanged += (_, _) => RefreshFiles();
        folders.SelectionChanged += (_, _) =>
        {
            if (filling) return;
            RefreshFolderHint();
            RefreshFiles();
        };
        files.SelectionChanged += (_, _) =>
        {
            if (!filling) ShowFile();
        };
        // Escribir, Intro y ya está: Intro elige el primero de la lista y otra vez Intro lo abre.
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Down) || files.Items.Count == 0 || (files.SelectedItem is not null && e.Key == Key.Enter)) return;
            e.Handled = true;
            files.SelectedIndex = Math.Min(files.SelectedIndex + 1, files.Items.Count - 1);
            files.ScrollIntoView(files.SelectedItem);
        };
        files.MouseDoubleClick += (_, e) =>
        {
            if (open.IsEnabled && e.ChangedButton == MouseButton.Left && ItemsControl.ContainerFromElement(files, (DependencyObject)e.OriginalSource) is not null) Finish(LibraryChoice.Open);
        };
        folderName.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            CreateFolder();
        };
        // Los dibujos se leen según se van viendo.
        files.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => DrawTiles()));
        Loaded += (_, _) =>
        {
            search.Focus();
            Reload();
        };
        Closed += (_, _) => stop.Cancel();
        RefreshButtons();
    }

    // ---------- Lo que se ha elegido ----------

    public LibraryChoice Choice { get; private set; }

    public LibraryFile? ChosenFile => ChosenHit?.File;

    private LibraryHit? ChosenHit => (files.SelectedItem as ListBoxItem)?.Tag as LibraryHit;

    /// <summary>Texto de las piezas marcadas, para pegarlas.</summary>
    public string? ChosenPieces { get; private set; }

    /// <summary>Carpeta elegida, con su ruta entera.</summary>
    public string? ChosenFolder => library is null ? null : PatternLibrary.FullPath(library.Root, FolderNow);

    private string FolderNow => (folders.SelectedItem as ListBoxItem)?.Tag as string ?? "";

    private void Finish(LibraryChoice choice)
    {
        if (choice == LibraryChoice.Bring)
        {
            if (shown is not { } now) return;
            var ids = Marked;
            if (ids.Length == 0)
            {
                Note(message, "Marca las piezas que quieres traer.", error: true);
                return;
            }
            var name = now.File.Reference.Length > 0 ? now.File.Reference : now.File.Name;
            ChosenPieces = PatternLibrary.Take(now.Doc, ids, prefix.IsChecked == true ? name : null);
        }
        Choice = choice;
        Close();
    }

    // ---------- Ventana ----------

    private static ListBox PlainList() => new()
    {
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0),
    };

    private static System.Windows.Shapes.Path Glyph(string key, double size, string brush = "MutedTextBrush") => new()
    {
        Data = (Geometry)Application.Current.FindResource(key), Width = size, Height = size, Stretch = Stretch.Uniform, Stroke = Res(brush), StrokeThickness = 1.5,
        StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Style ItemStyle(string key) => (Style)Application.Current.FindResource(key);

    /// <summary>Botón sin caja, para lo que no es lo principal.</summary>
    private static Button Quiet(object content, Action action, string tip)
    {
        var button = new Button { Content = content, Style = (Style)Application.Current.FindResource("PanelRowButton"), ToolTip = tip, Focusable = true };
        button.Click += (_, _) => action();
        return button;
    }

    private Button ViewButton(string icon, string tip, bool list) => Quiet(Glyph(icon, 16, "TextBrush"), () => SetView(list, save: true), tip);

    /// <summary>Arriba, de lado a lado: buscar es lo primero que se hace aquí.</summary>
    private Border SearchBand()
    {
        var row = new DockPanel();
        var glass = Glyph("IconSearch", 16);
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.Margin = new Thickness(12, 0, 0, 0);
        glass.IsHitTestVisible = false;
        var views = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), Children = { tilesButton, listButton } };
        foreach (var right in new FrameworkElement[] { views, order, category })
        {
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
        }
        row.Children.Add(new Grid { Children = { search, searchHint, glass } });
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(16, 12, 16, 12), Child = row };
    }

    private Border Foot()
    {
        var row = new DockPanel { LastChildFill = false };
        var close = Btn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        row.Children.Add(saveHere);
        row.Children.Add(inWindows);
        message.Margin = new Thickness(0, 0, 0, 8);
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10, 16, 10), Child = new StackPanel { Children = { message, row } } };
    }

    private void BuildBody()
    {
        foreach (var list in new[] { files, folders }) ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        double?[] widths = [232, null, 320];
        foreach (var w in widths) body.ColumnDefinitions.Add(new ColumnDefinition { Width = w is double fix ? new GridLength(fix) : new GridLength(1, GridUnitType.Star) });

        // Carpetas.
        var left = new DockPanel { Margin = new Thickness(10, 14, 6, 10) };
        var root = new DockPanel { Margin = new Thickness(10, 6, 0, 0) };
        var change = Quiet(new TextBlock { Text = "Cambiar", FontSize = 12, Foreground = Res("AccentTextBrush") }, ChooseRoot, "Elige en qué carpeta guardas los patrones");
        DockPanel.SetDock(change, Dock.Right);
        root.Children.Add(change);
        root.Children.Add(rootText);
        DockPanel.SetDock(root, Dock.Bottom);
        var create = Btn("Crear", CreateFolder, "Crea la carpeta dentro de la elegida");
        create.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(create, Dock.Right);
        newFolder = new Border { Padding = new Thickness(10, 4, 6, 6), Visibility = Visibility.Collapsed, Child = new StackPanel { Children = { folderCaption, new DockPanel { Children = { create, folderName } } } } };
        DockPanel.SetDock(newFolder, Dock.Bottom);
        var add = Quiet(new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph("IconFolderNew", 16), new TextBlock { Text = "Carpeta nueva", Margin = new Thickness(8, 0, 0, 0) } } }, () =>
        {
            newFolder.Visibility = newFolder.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (newFolder.Visibility == Visibility.Visible) folderName.Focus();
        }, "Crea una carpeta dentro de la elegida");
        DockPanel.SetDock(add, Dock.Bottom);
        foreach (var part in new UIElement[] { root, newFolder, add, folders }) left.Children.Add(part);

        // Patrones.
        var middle = new DockPanel { Margin = new Thickness(10, 14, 6, 0) };
        var head = new DockPanel { Margin = new Thickness(6, 0, 6, 10), LastChildFill = false, Children = { place, countText } };
        DockPanel.SetDock(head, Dock.Top);
        middle.Children.Add(head);
        middle.Children.Add(new Grid { Children = { files, emptyText } });

        // Ficha del elegido.
        card = new DockPanel();
        open.Margin = bring.Margin = new Thickness(0, 6, 8, 0);
        open.Padding = bring.Padding = new Thickness(12, 8, 12, 8);
        var actions = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { prefix, new WrapPanel { Children = { open, bring } } } };
        DockPanel.SetDock(actions, Dock.Bottom);
        var about = new StackPanel { Children = { picture, title, facts, piecesTitle } };
        title.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(about, Dock.Top);
        card.Children.Add(actions);
        card.Children.Add(about);
        card.Children.Add(new ScrollViewer { Content = pieceRows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var nothing = new TextBlock { Text = "Elige un patrón para ver sus piezas.", Foreground = Res("MutedTextBrush"), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        card.IsVisibleChanged += (_, _) => nothing.Visibility = card.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        var right = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(16), Child = new Grid { Children = { card, nothing } } };

        UIElement[] parts = [left, middle, right];
        for (var i = 0; i < parts.Length; i++)
        {
            Grid.SetColumn(parts[i], i);
            body.Children.Add(parts[i]);
        }
    }

    /// <summary>Con dibujos o como lista.</summary>
    internal void SetView(bool list, bool save)
    {
        asList = list;
        (tilesButton.Tag, listButton.Tag) = (list ? null : "on", list ? "on" : null);
        files.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(list ? typeof(StackPanel) : typeof(WrapPanel)));
        if (save) saveView(list);
        RefreshFiles();
    }

    /// <summary>La primera vez, o si la carpeta ya no está: elegirla o crear una en Documentos.</summary>
    private Border StartCard()
    {
        make = PrimaryBtn("Crear «Patrones GEBECAD» en Documentos", () =>
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Patrones GEBECAD");
            if (Try(() => Directory.CreateDirectory(path))) UseRoot(path);
        });
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 520, Visibility = Visibility.Collapsed,
            Child = Card(new StackPanel
            {
                Children =
                {
                    lost,
                    Heading("¿En qué carpeta guardas los patrones?"),
                    new TextBlock
                    {
                        Text = "GEBECAD enseña aquí todos los patrones que haya en esa carpeta y en las de dentro. Puedes ordenarlos como quieras, por ejemplo: temporada › cliente o marca › modelo. No se mueve ni se cambia ningún archivo.",
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14),
                    },
                    new WrapPanel { Children = { Btn("Elegir una carpeta…", ChooseRoot), make } },
                },
            }),
        };
    }

    private void ChooseRoot()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Carpeta de los patrones" };
        if (rootOf() is { } now && Directory.Exists(now)) dialog.InitialDirectory = now;
        if (dialog.ShowDialog(this) == true) UseRoot(dialog.FolderName);
    }

    private void UseRoot(string path)
    {
        setRoot(path);
        library = null;
        Reload();
    }

    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            Note(message, e.Message, error: true);
            return false;
        }
    }

    private void ShowInWindows()
    {
        if (ChosenFolder is { } folder) Try(() => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false })?.Dispose());
    }

    // ---------- Leer la carpeta ----------

    /// <summary>¿Está leyendo la carpeta o un proyecto?</summary>
    internal bool IsBusy => reading || loading || drawing;

    private bool reading, loading, drawing;

    private async void Reload(string? select = null)
    {
        stop.Cancel();
        stop = new CancellationTokenSource();
        var token = stop.Token;
        var root = rootOf();
        var there = root is not null && Directory.Exists(root);
        start.Visibility = there ? Visibility.Collapsed : Visibility.Visible;
        body.Visibility = searchBand.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
        rootText.Text = root ?? "";
        lost.Text = root is null || there ? "" : $"No se encuentra la carpeta «{root}». Puede que el disco no esté conectado. Elige otra o vuelve a abrir esta ventana cuando lo esté.";
        lost.Visibility = lost.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        rootText.ToolTip = root;
        if (!there)
        {
            library = null;
            RefreshButtons();
            return;
        }
        RefreshButtons();
        if (library is null) countText.Text = "Leyendo la carpeta…";
        reading = true;
        try
        {
            var known = library;
            var read = await Task.Run(() => PatternLibrary.Read(root!, known, token), token);
            if (token.IsCancellationRequested) return;
            library = read;
            Fill(select ?? FolderNow);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Note(message, e.Message, error: true);
        }
        finally
        {
            if (!token.IsCancellationRequested) reading = false;
        }
    }

    private void Fill(string folder)
    {
        filling = true;
        folders.Items.Clear();
        foreach (var f in library!.Folders)
        {
            var depth = f.Length == 0 ? 0 : f.Split('/').Length;
            var count = library.Files.Count(x => f.Length == 0 || x.Folder == f || x.Folder.StartsWith(f + "/", StringComparison.Ordinal));
            var row = new DockPanel { Margin = new Thickness(Math.Max(depth - 1, 0) * 16, 0, 0, 0) };
            var number = new TextBlock { Text = count.ToString(), Foreground = Res("MutedTextBrush"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            DockPanel.SetDock(number, Dock.Right);
            row.Children.Add(number);
            var icon = Glyph(f.Length == 0 ? "IconLibrary" : "IconFolder", 16);
            icon.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text = f.Length == 0 ? "Todos los patrones" : f.Split('/')[^1], VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = depth == 0 ? FontWeights.SemiBold : FontWeights.Normal });
            folders.Items.Add(new ListBoxItem { Content = row, Tag = f, Style = ItemStyle("LibraryFolder"), ToolTip = f.Length == 0 ? null : f.Replace("/", " › ") });
        }
        folders.SelectedItem = folders.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == folder) ?? folders.Items[0];
        var chosen = category.SelectedIndex > 0 ? category.SelectedItem as string : null;
        category.Items.Clear();
        category.Items.Add("Cualquier categoría");
        foreach (var c in library.Categories) category.Items.Add(c);
        category.SelectedItem = chosen is not null && category.Items.Contains(chosen) ? chosen : category.Items[0];
        filling = false;
        RefreshFolderHint();
        RefreshFiles();
    }

    private void RefreshFolderHint()
    {
        var folder = FolderNow;
        folderCaption.Text = (folder.Length == 0 ? "Carpeta nueva" : $"Carpeta nueva en «{folder.Split('/')[^1]}»") + (PatternLibrary.LevelName(folder) is { } use ? $" (por ejemplo, {use})" : "");
    }

    private void CreateFolder()
    {
        if (library is null) return;
        string? made = null;
        if (!Try(() => made = PatternLibrary.CreateFolder(library.Root, FolderNow, folderName.Text))) return;
        folderName.Text = "";
        newFolder.Visibility = Visibility.Collapsed;
        Note(message, $"Carpeta «{made!.Split('/')[^1]}» creada.");
        Reload(made);
    }

    // ---------- Lista de proyectos ----------

    private void RefreshFiles()
    {
        if (library is null || filling) return;
        var before = ChosenFile?.Path;
        var hits = library.Find(search.Text, FolderNow, category.SelectedIndex > 0 ? category.SelectedItem as string : null);
        IEnumerable<LibraryHit> sorted = order.SelectedIndex == 1 ? hits.OrderByDescending(h => h.File.Modified) : hits.OrderBy(h => h.File.Name, StringComparer.CurrentCultureIgnoreCase);
        filling = true;
        files.Items.Clear();
        foreach (var hit in sorted.Take(MaxRows)) files.Items.Add(asList ? FileRow(hit) : Tile(hit));
        var folder = FolderNow;
        place.Text = folder.Length == 0 ? "Todos los patrones" : folder.Replace("/", " › ");
        place.ToolTip = place.Text;
        countText.Text = hits.Count == 0 ? "" : hits.Count > MaxRows ? $"{hits.Count}; se ven los {MaxRows} primeros" : hits.Count == 1 ? "1 patrón" : $"{hits.Count} patrones";
        emptyText.Text = hits.Count > 0 ? "" : library.Files.Count == 0 ? "Todavía no hay patrones en esta carpeta. Guarda aquí el que tienes abierto con el botón de abajo."
            : search.Text.Trim().Length > 0 || category.SelectedIndex > 0 ? "Ningún patrón coincide. Prueba con otra palabra, o busca en «Todos los patrones»." : "Esta carpeta está vacía.";
        files.SelectedItem = files.Items.OfType<ListBoxItem>().FirstOrDefault(i => ((LibraryHit)i.Tag).File.Path == before);
        filling = false;
        ShowFile();
        Dispatcher.BeginInvoke(DrawTiles, System.Windows.Threading.DispatcherPriority.Background);
    }

    private static ListBoxItem FileRow(LibraryHit hit)
    {
        var f = hit.File;
        var row = new StackPanel();
        var top = new DockPanel();
        var date = new TextBlock { Text = f.Modified.ToLocalTime().ToString("d MMM yyyy", Spanish), Foreground = Res("MutedTextBrush"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(date, Dock.Right);
        top.Children.Add(date);
        top.Children.Add(new TextBlock { Text = f.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        row.Children.Add(top);
        void Line(string text, Brush brush) =>
            row.Children.Add(new TextBlock { Text = text, Foreground = brush, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text });
        if (f.Problem is { } problem) Line(problem, ErrorBrush);
        else
        {
            var parts = new[] { f.Reference, f.Description, Pieces(f), f.Folder.Replace("/", " › ") };
            Line(string.Join(" · ", parts.Where(p => p.Length > 0)), Res("MutedTextBrush"));
            if (hit.Pieces.Count > 0) Line("Piezas que coinciden: " + string.Join(", ", hit.Pieces.Take(6).Select(p => p.Name)) + (hit.Pieces.Count > 6 ? "…" : ""), Res("TealBrush"));
        }
        return new ListBoxItem { Content = row, Tag = hit, Style = ItemStyle("LibraryRow") };
    }

    private static string Pieces(LibraryFile f) => f.Pieces.Count == 1 ? "1 pieza" : $"{f.Pieces.Count} piezas";

    // ---------- Dibujos ----------

    /// <summary>Contornos ya leídos, por archivo y fecha: al volver a la ventana salen al momento.</summary>
    private static readonly Dictionary<(string Path, DateTime Modified), IReadOnlyList<(int Id, Vec2[] Outline)>> outlines = [];

    /// <summary>Un patrón con su dibujo, como una hoja sobre la mesa. Las piezas que coinciden con la búsqueda, resaltadas.</summary>
    private static ListBoxItem Tile(LibraryHit hit)
    {
        var f = hit.File;
        var drawing = new PiecesPicture { Height = 128, Margin = new Thickness(0, 0, 0, 8) };
        TextBlock Line(string text, string brush, FontWeight weight, double size) =>
            new() { Text = text, Foreground = Res(brush), FontWeight = weight, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text };
        var sheet = new StackPanel { Width = 164, Children = { drawing, Line(f.Name, "TextBrush", FontWeights.SemiBold, 13) } };
        if (f.Problem is { } problem) sheet.Children.Add(Line(problem, "ErrorBrush", FontWeights.Normal, 12));
        else
        {
            sheet.Children.Add(Line(f.Reference.Length > 0 ? $"{f.Reference}, {Pieces(f)}" : Pieces(f), "MutedTextBrush", FontWeights.Normal, 12));
            if (hit.Pieces.Count > 0) sheet.Children.Add(Line(string.Join(", ", hit.Pieces.Select(p => p.Name)), "AccentTextBrush", FontWeights.Normal, 12));
        }
        if (outlines.TryGetValue((f.Path, f.Modified), out var ready)) drawing.Show(ready, [.. hit.Pieces.Select(p => p.Id)]);
        return new ListBoxItem { Content = sheet, Tag = hit, Style = ItemStyle("LibraryTile") };
    }

    /// <summary>Lee, uno a uno y sin parar la ventana, los dibujos que se están viendo.</summary>
    private async void DrawTiles()
    {
        if (drawing || asList) return;
        drawing = true;
        try
        {
            while (!stop.IsCancellationRequested && NextTile() is (var hit, var view))
            {
                var key = (hit.File.Path, hit.File.Modified);
                var shapes = await Task.Run<IReadOnlyList<(int Id, Vec2[] Outline)>>(() =>
                {
                    try
                    {
                        return PiecesPicture.Shapes(GbcSerializer.Load(hit.File.Path));
                    }
                    catch (Exception e) when (e is GbcFormatException or IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        return [];
                    }
                });
                outlines[key] = shapes;
                view.Show(shapes, [.. hit.Pieces.Select(p => p.Id)]);
            }
        }
        finally
        {
            drawing = false;
        }
    }

    private (LibraryHit Hit, PiecesPicture View)? NextTile()
    {
        foreach (var item in files.Items.OfType<ListBoxItem>())
        {
            if (item.Tag is not LibraryHit { File.Problem: null } hit || (item.Content as Panel)?.Children[0] is not PiecesPicture { Ready: false } view || !item.IsVisible) continue;
            var top = item.TranslatePoint(new Point(0, 0), files).Y;
            if (top > files.ActualHeight || top + item.ActualHeight < 0) continue;
            if (!outlines.TryGetValue((hit.File.Path, hit.File.Modified), out var known)) return (hit, view);
            view.Show(known, [.. hit.Pieces.Select(p => p.Id)]);
        }
        return null;
    }

    // ---------- Proyecto elegido ----------

    private async void ShowFile()
    {
        var file = ChosenFile;
        if (file is not null && shown?.File == file) return;
        shown = null;
        loading = false;
        pieceBoxes.Clear();
        pieceRows.Children.Clear();
        picture.Show(null, []);
        card.Visibility = file is null ? Visibility.Collapsed : Visibility.Visible;
        title.Text = file?.Name ?? "";
        facts.Children.Clear();
        piecesTitle.Text = file is null || file.Problem is not null ? "" : Pieces(file);
        if (file?.Problem is { } bad) Fact("", bad, "ErrorBrush");
        else if (file is not null)
        {
            Fact("Referencia", file.Reference);
            Fact("Descripción", file.Description);
            Fact("Carpeta", file.Folder.Replace("/", " › "));
            Fact("Guardado", file.Modified.ToLocalTime().ToString("d MMM yyyy, H:mm", Spanish));
        }
        RefreshButtons();
        if (file is null || file.Problem is not null) return;
        var hit = ChosenHit;
        loading = true;
        try
        {
            var (doc, shapes) = await Task.Run(() =>
            {
                var read = GbcSerializer.Load(file.Path);
                return (read, PiecesPicture.Shapes(read));
            });
            if (!ReferenceEquals(ChosenFile, file)) return;
            shown = (file, doc);
            foreach (var piece in doc.Pieces) pieceRows.Children.Add(PieceRow(doc, piece, shapes, hit?.Pieces.Any(p => p.Id == piece.Id) == true));
            if (doc.Pieces.Count == 0) pieceRows.Children.Add(Caption("Este patrón no tiene piezas."));
            picture.Show(shapes, Marked);
        }
        catch (Exception e) when (e is GbcFormatException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (ReferenceEquals(ChosenFile, file)) Fact("", e.Message, "ErrorBrush");
        }
        finally
        {
            if (ReferenceEquals(ChosenFile, file)) loading = false;
        }
        RefreshButtons();
    }

    private void Fact(string name, string value, string brush = "TextBrush")
    {
        if (value.Length == 0) return;
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        if (name.Length > 0) row.Children.Add(new TextBlock { Text = name, Width = 84, Foreground = Res("MutedTextBrush"), FontSize = 12 });
        row.Children.Add(new TextBlock { Text = value, Foreground = Res(brush), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        facts.Children.Add(row);
    }

    private int[] Marked => [.. pieceBoxes.Where(p => p.Box.IsChecked == true).Select(p => p.Id)];

    private CheckBox PieceRow(PatternDocument doc, PieceEntity piece, IReadOnlyList<(int Id, Vec2[] Outline)> shapes, bool matches)
    {
        var info = doc.InfoOfPiece(piece.Id);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = piece.Name, TextTrimming = TextTrimming.CharacterEllipsis } } };
        var more = string.Join(", ", new[] { info.Category, info.Description }.Where(t => t.Length > 0));
        if (more.Length > 0) text.Children.Add(new TextBlock { Text = more, Foreground = Res("MutedTextBrush"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        var icon = new PiecesPicture { Width = 40, Height = 40, Pad = 3, Margin = new Thickness(0, 0, 10, 0) };
        icon.Show([.. shapes.Where(s => s.Id == piece.Id)], matches ? [piece.Id] : []);
        DockPanel.SetDock(icon, Dock.Left);
        // Las que ha encontrado la búsqueda salen ya marcadas.
        var box = new CheckBox { Content = new DockPanel { Children = { icon, text } }, IsChecked = matches, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) };
        box.Click += (_, _) =>
        {
            picture.Mark(Marked);
            icon.Mark(box.IsChecked == true ? [piece.Id] : []);
            RefreshButtons();
        };
        pieceBoxes.Add((box, piece.Id, icon));
        return box;
    }

    private void RefreshButtons()
    {
        open.IsEnabled = ChosenFile is { Problem: null };
        bring.IsEnabled = shown is not null && Marked.Length > 0;
        // Traer piezas solo asoma cuando hay alguna marcada.
        prefix.Visibility = bring.Visibility = bring.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        bring.Content = Marked.Length == 1 ? "Traer 1 pieza al patrón abierto" : $"Traer {Marked.Length} piezas al patrón abierto";
        saveHere.IsEnabled = inWindows.IsEnabled = library is not null;
        // Intro: abrir el elegido, o crear la carpeta si aún no hay.
        make.IsDefault = start.Visibility == Visibility.Visible;
        open.IsDefault = !make.IsDefault;
    }

    // ---------- Para la prueba de humo ----------

    internal void Type(string text) => search.Text = text;
    internal void PickFolder(string folder) => folders.SelectedItem = folders.Items.OfType<ListBoxItem>().First(i => (string)i.Tag == folder);
    internal void PickCategory(int index) => category.SelectedIndex = index;
    internal string[] Listed => [.. files.Items.OfType<ListBoxItem>().Select(i => ((LibraryHit)i.Tag).File.Name)];
    internal void PickFile(string name) => files.SelectedItem = files.Items.OfType<ListBoxItem>().First(i => ((LibraryHit)i.Tag).File.Name == name);
    internal int MarkedCount => Marked.Length;
    internal void NewFolder(string name)
    {
        folderName.Text = name;
        CreateFolder();
    }
    internal string[] FolderList => [.. folders.Items.OfType<ListBoxItem>().Select(i => (string)i.Tag)];
    internal void Bring(bool withModel)
    {
        prefix.IsChecked = withModel;
        Finish(LibraryChoice.Bring);
    }
    internal string Says => message.Text;
}

/// <summary>Dibujo pequeño de las piezas de un proyecto: las marcadas, resaltadas.</summary>
internal sealed class PiecesPicture : FrameworkElement
{
    private IReadOnlyList<(int Id, Vec2[] Outline)>? shapes;
    private IReadOnlyCollection<int> marked = [];

    /// <summary>¿Lleva fondo?</summary>
    public bool Framed { get; init; }

    public double Pad { get; init; } = 8;

    /// <summary>¿Ya tiene su dibujo (aunque esté vacío)?</summary>
    public bool Ready => shapes is not null;

    /// <summary>Línea de corte de cada pieza (o la de costura si el corte no cierra), colocadas como en el proyecto. Se puede llamar desde otro hilo.</summary>
    public static IReadOnlyList<(int Id, Vec2[] Outline)> Shapes(PatternDocument doc)
    {
        var list = new List<(int, Vec2[])>();
        doc = doc.Whole;
        foreach (var piece in doc.Pieces)
        {
            try
            {
                list.Add((piece.Id, [.. doc.PieceCutLine(piece)]));
            }
            catch (ArgumentException)
            {
            }
        }
        return list;
    }

    public void Show(IReadOnlyList<(int Id, Vec2[] Outline)>? outlines, IReadOnlyCollection<int> chosen)
    {
        (shapes, marked) = (outlines, chosen);
        InvalidateVisual();
    }

    public void Mark(IReadOnlyCollection<int> chosen)
    {
        marked = chosen;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(0, 0, Math.Max(ActualWidth, 1), Math.Max(ActualHeight, 1));
        if (Framed) dc.DrawRoundedRectangle(Res("InspectorBackBrush"), null, area, 6, 6);
        var pad = 2 * (Framed ? Pad + 6 : Pad);
        if (shapes is not { Count: > 0 }) return;
        var all = shapes.SelectMany(s => s.Outline).ToArray();
        if (all.Length == 0) return;
        double minX = all.Min(p => p.X), maxX = all.Max(p => p.X), minY = all.Min(p => p.Y), maxY = all.Max(p => p.Y);
        var scale = Math.Min((area.Width - pad) / Math.Max(maxX - minX, 1), (area.Height - pad) / Math.Max(maxY - minY, 1));
        if (scale <= 0) return;
        Point At(Vec2 p) => new(area.X + area.Width / 2 + (p.X - (minX + maxX) / 2) * scale, area.Y + area.Height / 2 - (p.Y - (minY + maxY) / 2) * scale);
        var (plain, strong) = (new Pen(Res("IconBrush"), 1.1), new Pen(Res("AccentBrush"), 2));
        foreach (var (id, outline) in shapes.Where(s => s.Outline.Length > 2).OrderBy(s => marked.Contains(s.Id)))
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(At(outline[0]), true, true);
                ctx.PolyLineTo([.. outline.Skip(1).Select(At)], true, false);
            }
            g.Freeze();
            var on = marked.Contains(id);
            dc.DrawGeometry(on ? Res("AccentSoftBrush") : null, on ? strong : plain, g);
        }
    }
}
