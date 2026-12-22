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
/// «Mis patrones» (0.39): los proyectos de la carpeta de patrones. A la izquierda, las carpetas (temporada › cliente o marca › modelo); en medio, los
/// proyectos y el buscador; a la derecha, el dibujo del elegido y sus piezas, para abrirlo o traerlas al proyecto de ahora.
/// </summary>
internal sealed class LibraryWindow : Window
{
    private const int MaxRows = 400;

    private readonly Func<string?> rootOf;
    private readonly Action<string> setRoot;
    private readonly TextBlock rootText = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedTextBrush") };
    private readonly TextBox search = new() { Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock searchHint = new()
    {
        Text = "Buscar por nombre, categoría o descripción…", IsHitTestVisible = false, Margin = new Thickness(11, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedTextBrush"),
    };
    private readonly ComboBox category = new() { ToolTip = "Solo los proyectos con piezas de esa categoría" };
    private readonly ComboBox order = new() { ToolTip = "Cómo se ordena la lista" };
    private readonly ListBox folders = PlainList();
    private readonly ListBox files = PlainList();
    private readonly TextBlock countText = new() { Foreground = Res("MutedTextBrush"), FontSize = 12, Margin = new Thickness(4, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox folderName = Box();
    private readonly TextBlock folderCaption = Caption("");
    private readonly PiecesPicture picture = new() { Height = 220 };
    private readonly StackPanel pieceRows = new();
    private readonly TextBlock title = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock about = Caption("");
    private readonly CheckBox prefix = new() { Content = new TextBlock { Text = "Poner el nombre del modelo delante del de cada pieza", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock message = Message();
    private readonly Button open, bring, saveHere, inWindows;
    private Button make = null!;
    private readonly List<(CheckBox Box, int Id)> pieceBoxes = [];
    private readonly Grid body = new();
    private readonly Border start;

    private PatternLibrary? library;
    private CancellationTokenSource stop = new();
    private (LibraryFile File, PatternDocument Doc)? shown;
    private bool filling;

    public LibraryWindow(Func<string?> root, Action<string> setRoot)
    {
        (rootOf, this.setRoot) = (root, setRoot);
        Title = "Mis patrones";
        Width = 1060;
        Height = 680;
        MinWidth = 820;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Res("InspectorBackBrush");
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        FontSize = 13;
        Foreground = Res("TextBrush");

        open = PrimaryBtn("Abrir", () => Finish(LibraryChoice.Open), "Abre el proyecto elegido (también con doble clic)");
        open.MinWidth = 96;
        bring = Btn("Traer piezas", () => Finish(LibraryChoice.Bring), "Copia las piezas marcadas al proyecto que tienes abierto; el otro no cambia");
        saveHere = Btn("Guardar aquí el de ahora…", () => Finish(LibraryChoice.SaveHere), "Guarda en la carpeta elegida el proyecto que tienes abierto");
        order.Items.Add("Por nombre");
        order.Items.Add("El último primero");
        order.SelectedIndex = 0;
        start = StartCard();

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var change = Btn("Cambiar de carpeta…", ChooseRoot, "Elige en qué carpeta guardas los patrones");
        change.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(change, Dock.Right);
        top.Children.Add(change);
        top.Children.Add(rootText);

        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
        var close = Btn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(6, 0, 0, 0);
        open.Margin = new Thickness(6, 0, 0, 0);
        bring.Margin = new Thickness(6, 0, 0, 0);
        foreach (var button in new[] { close, open, bring })
        {
            DockPanel.SetDock(button, Dock.Right);
            bottom.Children.Add(button);
        }
        bottom.Children.Add(saveHere);
        inWindows = Btn("Ver la carpeta en Windows", ShowInWindows, "Para cambiar nombres, mover o borrar archivos");
        bottom.Children.Add(inWindows);

        BuildBody();
        var rootGrid = new Grid();
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) rootGrid.RowDefinitions.Add(new RowDefinition { Height = height });
        UIElement[] rows = [top, body, message, bottom];
        for (var i = 0; i < rows.Length; i++)
        {
            Grid.SetRow(rows[i], i);
            rootGrid.Children.Add(rows[i]);
        }
        Grid.SetRow(start, 1);
        rootGrid.Children.Add(start);
        Content = new Border { Padding = new Thickness(18, 14, 18, 14), Child = rootGrid };

        search.TextChanged += (_, _) =>
        {
            searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshFiles();
        };
        category.SelectionChanged += (_, _) => RefreshFiles();
        order.SelectionChanged += (_, _) => RefreshFiles();
        folders.SelectionChanged += (_, _) =>
        {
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
            var ids = pieceBoxes.Where(p => p.Box.IsChecked == true).Select(p => p.Id).ToArray();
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
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch,
    };

    private static Border Panel(UIElement child)
    {
        var card = Card(child);
        card.Margin = new Thickness(0);
        card.Padding = new Thickness(10);
        return card;
    }

    private void BuildBody()
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(files, ScrollBarVisibility.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(folders, ScrollBarVisibility.Disabled);
        double?[] widths = [230, 10, null, 10, 310];
        foreach (var w in widths) body.ColumnDefinitions.Add(new ColumnDefinition { Width = w is double fix ? new GridLength(fix) : new GridLength(1, GridUnitType.Star) });

        var left = new DockPanel();
        var newFolder = new DockPanel();
        var create = Btn("Crear", CreateFolder, "Crea la carpeta dentro de la elegida");
        create.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(create, Dock.Right);
        newFolder.Children.Add(create);
        newFolder.Children.Add(folderName);
        var below = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Children = { folderCaption, newFolder } };
        DockPanel.SetDock(below, Dock.Bottom);
        var foldersTitle = Heading("Carpetas");
        DockPanel.SetDock(foldersTitle, Dock.Top);
        left.Children.Add(foldersTitle);
        left.Children.Add(below);
        left.Children.Add(folders);

        var middle = new DockPanel();
        var choices = new UniformGrid { Rows = 1, Margin = new Thickness(0, 8, 0, 0), Children = { category, order } };
        category.Margin = new Thickness(0, 0, 4, 0);
        order.Margin = new Thickness(4, 0, 0, 0);
        var filters = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Children = { new Grid { Children = { search, searchHint } }, choices } };
        DockPanel.SetDock(filters, Dock.Top);
        DockPanel.SetDock(countText, Dock.Bottom);
        middle.Children.Add(filters);
        middle.Children.Add(countText);
        middle.Children.Add(files);

        var right = new DockPanel();
        var head = new StackPanel { Children = { title, about, picture, Heading("Piezas") } };
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(prefix, Dock.Bottom);
        right.Children.Add(head);
        right.Children.Add(prefix);
        right.Children.Add(new ScrollViewer { Content = pieceRows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        UIElement[] cards = [Panel(left), Panel(middle), Panel(right)];
        for (var i = 0; i < cards.Length; i++)
        {
            Grid.SetColumn(cards[i], i * 2);
            body.Children.Add(cards[i]);
        }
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
                    Heading("¿En qué carpeta guardas los patrones?"),
                    new TextBlock
                    {
                        Text = "GEBECAD enseña aquí todos los proyectos que haya en esa carpeta y en las de dentro. Puedes ordenarlos como quieras, por ejemplo: temporada › cliente o marca › modelo. No se mueve ni se cambia ningún archivo.",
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
    internal bool IsBusy => reading || loading;

    private bool reading, loading;

    private async void Reload(string? select = null)
    {
        stop.Cancel();
        stop = new CancellationTokenSource();
        var token = stop.Token;
        var root = rootOf();
        var there = root is not null && Directory.Exists(root);
        start.Visibility = there ? Visibility.Collapsed : Visibility.Visible;
        body.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
        rootText.Text = root is null ? "Todavía no has elegido tu carpeta de patrones." : there ? root : $"No se encuentra la carpeta «{root}». Puede que el disco no esté conectado.";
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
            var row = new DockPanel { Margin = new Thickness(depth * 14, 0, 0, 0) };
            var number = new TextBlock { Text = count.ToString(), Foreground = Res("MutedTextBrush"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            DockPanel.SetDock(number, Dock.Right);
            row.Children.Add(number);
            row.Children.Add(new TextBlock { Text = f.Length == 0 ? "Todos" : f.Split('/')[^1], TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = depth == 0 ? FontWeights.SemiBold : FontWeights.Normal });
            folders.Items.Add(new ListBoxItem { Content = row, Tag = f, Padding = new Thickness(8, 5, 8, 5), ToolTip = f.Length == 0 ? null : f.Replace("/", " › ") });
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
        foreach (var hit in sorted.Take(MaxRows)) files.Items.Add(FileRow(hit));
        countText.Text = library.Files.Count == 0 ? "En esta carpeta todavía no hay proyectos. Guarda aquí el que tienes abierto con el botón de abajo."
            : hits.Count == 0 ? "No hay ningún proyecto así. Prueba con otra palabra o en «Todos»."
            : hits.Count > MaxRows ? $"{hits.Count} proyectos; se ven los {MaxRows} primeros. Escribe algo más para encontrar el tuyo."
            : hits.Count == 1 ? "1 proyecto" : $"{hits.Count} proyectos";
        files.SelectedItem = files.Items.OfType<ListBoxItem>().FirstOrDefault(i => ((LibraryHit)i.Tag).File.Path == before);
        filling = false;
        ShowFile();
    }

    private static ListBoxItem FileRow(LibraryHit hit)
    {
        var f = hit.File;
        var row = new StackPanel();
        var top = new DockPanel();
        var date = new TextBlock { Text = f.Modified.ToLocalTime().ToString("d MMM yyyy"), Foreground = Res("MutedTextBrush"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(date, Dock.Right);
        top.Children.Add(date);
        top.Children.Add(new TextBlock { Text = f.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        row.Children.Add(top);
        void Line(string text, Brush brush) =>
            row.Children.Add(new TextBlock { Text = text, Foreground = brush, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text });
        if (f.Problem is { } problem) Line(problem, ErrorBrush);
        else
        {
            var parts = new[] { f.Reference, f.Description, f.Pieces.Count == 1 ? "1 pieza" : $"{f.Pieces.Count} piezas", f.Folder.Replace("/", " › ") };
            Line(string.Join(" · ", parts.Where(p => p.Length > 0)), Res("MutedTextBrush"));
            if (hit.Pieces.Count > 0) Line("Piezas que coinciden: " + string.Join(", ", hit.Pieces.Take(6).Select(p => p.Name)) + (hit.Pieces.Count > 6 ? "…" : ""), Res("TealBrush"));
        }
        return new ListBoxItem { Content = row, Tag = hit, Padding = new Thickness(10, 6, 10, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch };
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
        title.Text = file?.Name ?? "Ningún proyecto elegido";
        about.Text = file is null ? "Elige uno para ver su dibujo y sus piezas." : file.Problem ?? string.Join(" · ", new[] { file.Reference, file.Description, file.Folder.Replace("/", " › ") }.Where(t => t.Length > 0));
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
            foreach (var piece in doc.Pieces) pieceRows.Children.Add(PieceRow(doc, piece, hit?.Pieces.Any(p => p.Id == piece.Id) == true));
            if (doc.Pieces.Count == 0) pieceRows.Children.Add(Caption("Este proyecto no tiene piezas."));
            picture.Show(shapes, Marked);
        }
        catch (Exception e) when (e is GbcFormatException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (ReferenceEquals(ChosenFile, file)) about.Text = e.Message;
        }
        finally
        {
            if (ReferenceEquals(ChosenFile, file)) loading = false;
        }
        RefreshButtons();
    }

    private int[] Marked => [.. pieceBoxes.Where(p => p.Box.IsChecked == true).Select(p => p.Id)];

    private CheckBox PieceRow(PatternDocument doc, PieceEntity piece, bool matches)
    {
        var info = doc.InfoOfPiece(piece.Id);
        var text = new StackPanel { Children = { new TextBlock { Text = piece.Name, TextTrimming = TextTrimming.CharacterEllipsis } } };
        var more = string.Join(" · ", new[] { info.Category, info.Description }.Where(t => t.Length > 0));
        if (more.Length > 0) text.Children.Add(new TextBlock { Text = more, Foreground = Res("MutedTextBrush"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        // Las que ha encontrado la búsqueda salen ya marcadas.
        var box = new CheckBox { Content = text, IsChecked = matches, Margin = new Thickness(0, 2, 0, 2) };
        box.Click += (_, _) =>
        {
            picture.Mark(Marked);
            RefreshButtons();
        };
        pieceBoxes.Add((box, piece.Id));
        return box;
    }

    private void RefreshButtons()
    {
        open.IsEnabled = ChosenFile is { Problem: null };
        bring.IsEnabled = shown is not null && Marked.Length > 0;
        prefix.Visibility = shown is { Doc.Pieces.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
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

    /// <summary>Línea de corte de cada pieza (o la de costura si el corte no cierra), colocadas como en el proyecto. Se puede llamar desde otro hilo.</summary>
    public static IReadOnlyList<(int Id, Vec2[] Outline)> Shapes(PatternDocument doc)
    {
        var list = new List<(int, Vec2[])>();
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
        var area = new Rect(0, 4, ActualWidth, Math.Max(ActualHeight - 12, 1));
        dc.DrawRoundedRectangle(Res("InspectorBackBrush"), null, area, 6, 6);
        if (shapes is not { Count: > 0 }) return;
        var all = shapes.SelectMany(s => s.Outline).ToArray();
        if (all.Length == 0) return;
        double minX = all.Min(p => p.X), maxX = all.Max(p => p.X), minY = all.Min(p => p.Y), maxY = all.Max(p => p.Y);
        var scale = Math.Min((area.Width - 24) / Math.Max(maxX - minX, 1), (area.Height - 24) / Math.Max(maxY - minY, 1));
        if (scale <= 0) return;
        Point At(Vec2 p) => new(area.X + area.Width / 2 + (p.X - (minX + maxX) / 2) * scale, area.Y + area.Height / 2 - (p.Y - (minY + maxY) / 2) * scale);
        var (plain, strong) = (new Pen(Res("MutedTextBrush"), 1.2), new Pen(Res("AccentBrush"), 2));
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
