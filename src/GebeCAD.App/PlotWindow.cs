using System.Globalization;
using System.IO;
using System.Printing;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using Microsoft.Win32;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>En qué papel se saca: rollo de plotter u hojas para pegar, y qué hoja.</summary>
internal sealed record PlotPaper(string Sheet, bool Landscape)
{
    public static readonly PlotPaper Default = new("A4", false);

    /// <summary>Hojas que se ofrecen, con su medida en vertical (mm) y su nombre en Windows.</summary>
    public static readonly (string Name, double Width, double Height, PageMediaSizeName Media)[] Sheets =
    [
        ("A4", 210, 297, PageMediaSizeName.ISOA4), ("A3", 297, 420, PageMediaSizeName.ISOA3), ("A2", 420, 594, PageMediaSizeName.ISOA2),
        ("A1", 594, 841, PageMediaSizeName.ISOA1), ("A0", 841, 1189, PageMediaSizeName.ISOA0), ("Carta", 215.9, 279.4, PageMediaSizeName.NorthAmericaLetter),
    ];

    public PaperPage Page => Sheets.FirstOrDefault(s => s.Name == Sheet) is { Name: not null } s ? (Landscape ? new(s.Height, s.Width) : new(s.Width, s.Height)) : new(210, 297);
}

/// <summary>
/// «Imprimir y plotter» (0.41): a la izquierda lo que se elige (papel, tallas, piezas, qué se dibuja y qué se escribe) y al lado el papel tal como va a
/// salir. Cada talla tiene su color, el mismo en su botón y en el papel. En «Marcada» saca la marcada.
/// </summary>
internal sealed class PlotWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private const double DipPerMm = 96 / 25.4;

    private readonly PatternDocument doc;
    private readonly bool marker;
    private readonly IReadOnlyDictionary<int, int> stacks;
    private readonly Action<PiecePlot, MarkerPlot, PlotPaper> remember;
    private readonly string fileName;
    private readonly PlotPreview preview = new();
    private readonly TextBlock headline = new() { FontSize = 20, FontWeight = FontWeights.SemiBold }, detail = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock warning = new() { FontSize = 12, Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MaxHeight = 52, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock message = Message();
    private readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly Button print, plt;
    private readonly RadioButton toRoll, toSheets;
    private readonly ComboBox sheetSize = new(), sheetTurn = new();
    private readonly List<(ToggleButton Tile, PiecesPicture Picture, int PieceId)> pieces = [];
    private readonly List<ToggleButton> sizeChips = [];
    private readonly TextBlock piecesCount = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock usedText = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Border usedBar = new() { Height = 6, CornerRadius = new CornerRadius(3), Background = Res("TealBrush"), HorizontalAlignment = HorizontalAlignment.Left };
    private StackPanel usedPart = null!;
    private StackPanel rollPart = null!, sheetPart = null!;
    private readonly ScrollViewer scroller;
    private UniformGrid? severalPart;
    private ToggleButton? joinPart;
    private PiecePlot piecePlot;
    private MarkerPlot markerPlot;
    private PlotPaper paper;
    private bool filling = true;

    // Lo último calculado.
    private PlotSheet sheet = new([], []);
    private IReadOnlyList<PrintTile> tiles = [];

    public PlotWindow(PatternDocument doc, bool marker, bool sheets, PiecePlot piecePlot, MarkerPlot markerPlot, PlotPaper paper, IReadOnlyDictionary<int, int> stacks, string fileName,
        Action<PiecePlot, MarkerPlot, PlotPaper> remember)
    {
        (this.doc, this.marker, this.piecePlot, this.markerPlot, this.paper, this.stacks, this.fileName, this.remember) = (doc, marker, piecePlot, markerPlot, paper, stacks, fileName, remember);
        Setup(this, marker ? $"Imprimir y plotter: marcada de {doc.Marker.Fabric}" : "Imprimir y plotter", 1220);
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        Height = Math.Min(820, SystemParameters.WorkArea.Height - 40);
        (MinWidth, MinHeight) = (900, 540);
        Foreground = Res("TextBrush");
        FontSize = 13;
        print = PrimaryBtn("Imprimir…", Print);
        plt = PrimaryBtn("Guardar para el plotter…", SavePlt, "Guarda un archivo .plt (HP-GL) a su tamaño, que es el que entienden los plotters");
        (toRoll, toSheets) = (Picked("Rollo", "IconPaperRoll", "Para un plotter"), Picked("Hojas", "IconPaperSheets", "Se pegan unas con otras"));
        (sheets ? toSheets : toRoll).IsChecked = true;
        // Tallas escritas para otro patrón que en este no están: se empieza por la base.
        try
        {
            PiecePlotting.SizesOf(doc, this.piecePlot);
        }
        catch (ArgumentException)
        {
            this.piecePlot = this.piecePlot.Choosing(doc.CutSizes, []);
        }

        scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18, 16, 12, 8), Child = marker ? MarkerOptions() : PieceOptions() } };
        var options = new Border
        {
            Width = 356, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = scroller,
        };
        DockPanel.SetDock(options, Dock.Left);
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        var head = Head();
        DockPanel.SetDock(head, Dock.Top);
        Content = new DockPanel { Children = { foot, options, head, new Grid { Children = { preview, ZoomPill() } } } };
        wait.Tick += (_, _) => Recalculate();
        filling = false;
        Recalculate();
        Closed += (_, _) =>
        {
            wait.Stop();
            this.remember(this.piecePlot, this.markerPlot, this.paper);
        };
    }

    internal PlotSheet Sheet => sheet;
    internal int SheetCount => tiles.Count;
    internal string Headline => headline.Text;
    internal string Says => message.Visibility == Visibility.Visible ? message.Text : warning.Text;
    internal PiecePlot Pieces => piecePlot;
    internal void ScrollDown() => scroller.ScrollToEnd();

    /// <summary>Pulsa el botón de una talla (prueba de humo).</summary>
    internal void ToggleSize(int size)
    {
        sizeChips[size].IsChecked = sizeChips[size].IsChecked != true;
        Recalculate();
    }

    /// <summary>Marca o quita todas las piezas, como con «Todas» y «Ninguna» (prueba de humo).</summary>
    internal void TogglePieces(bool on)
    {
        foreach (var (tile, _, _) in pieces) tile.IsChecked = on;
        Recalculate();
    }

    internal bool CanPrint => print.IsEnabled;

    internal bool SizeOn(int size) => sizeChips[size].IsChecked == true;

    /// <summary>Marca el primer dibujo, como al poner el ratón encima (prueba de humo).</summary>
    internal void PointFirst() => preview.PointAt(new Point(preview.ActualWidth * 0.2, preview.ActualHeight * 0.7));

    /// <summary>Cambia los ajustes desde fuera de la ventana (prueba de humo). El ancho y la separación siguen siendo los escritos.</summary>
    internal void Use(PiecePlot next)
    {
        piecePlot = next;
        ((RadioButton)severalPart!.Children[next.Nested ? 1 : 0]).IsChecked = true;
        joinPart!.IsChecked = next.JoinGrades;
        ShowSizes();
        Recalculate();
    }

    // ---------- Lo que se elige ----------

    private bool Sheets => toSheets.IsChecked == true;

    private static StackPanel Section(string title, params UIElement[] items) => Section(title, null, items);

    /// <summary>Un apartado, con algo a la derecha de su título si hace falta.</summary>
    private static StackPanel Section(string title, UIElement? side, UIElement[] items)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 6, 8) };
        if (side is not null)
        {
            DockPanel.SetDock(side, Dock.Right);
            head.Children.Add(side);
        }
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        var part = new StackPanel { Margin = new Thickness(0, 0, 0, 16), Children = { head } };
        foreach (var i in items) part.Children.Add(i);
        return part;
    }

    private static Grid Two(UIElement left, UIElement right)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 6, 0), ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() } };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static Style ChipStyle => (Style)Application.Current.FindResource("PlotChip");

    internal static System.Windows.Shapes.Path Glyph(string key, double size, double thickness = 1.4) => new()
    {
        Data = (Geometry)Application.Current.FindResource(key), Width = size, Height = size, Stretch = Stretch.Uniform, Stroke = Res("IconBrush"), StrokeThickness = thickness,
        StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Botón que se queda encendido o apagado, con el dibujo de lo que hace.</summary>
    private ToggleButton Chip(string text, bool on, Action<bool> set, string? icon = null, string? tip = null)
    {
        var words = new TextBlock { Text = text };
        var chip = new ToggleButton
        {
            Style = ChipStyle, IsChecked = on, ToolTip = tip,
            Content = icon is null ? words : new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph(icon, 15), new Border { Width = 7 }, words } },
        };
        void Changed(object s, RoutedEventArgs e)
        {
            set(chip.IsChecked == true);
            Later();
        }
        chip.Checked += Changed;
        chip.Unchecked += Changed;
        return chip;
    }

    private static WrapPanel Chips(params ToggleButton[] chips)
    {
        var row = new WrapPanel();
        foreach (var c in chips) row.Children.Add(c);
        return row;
    }

    /// <summary>Una de las opciones de un grupo (las de su mismo panel): dibujo a la izquierda, qué es y para qué.</summary>
    internal static RadioButton Picked(string text, string? icon, string? more)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = text, FontWeight = more is null ? FontWeights.Normal : FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap } } };
        if (more is not null) words.Children.Add(new TextBlock { Text = more, FontSize = 11, Foreground = Res("MutedTextBrush"), TextWrapping = TextWrapping.Wrap });
        var row = new DockPanel();
        if (icon is not null)
        {
            var picture = Glyph(icon, 26, 1.3);
            picture.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(picture);
        }
        row.Children.Add(words);
        return new RadioButton { Style = ChipStyle, Content = row, HorizontalContentAlignment = icon is null ? HorizontalAlignment.Center : HorizontalAlignment.Left, Padding = icon is null ? new Thickness(6, 5, 6, 5) : new Thickness(10, 8, 6, 8) };
    }

    /// <summary>Varias opciones en una fila, de las que se elige una.</summary>
    private UniformGrid Choose<T>(IReadOnlyList<(string Text, string? Icon, T Value)> options, T now, Action<T> set)
    {
        var row = new UniformGrid { Rows = 1 };
        foreach (var o in options)
        {
            var option = Picked(o.Text, o.Icon, null);
            option.IsChecked = Equals(o.Value, now);
            option.Checked += (_, _) =>
            {
                set(o.Value);
                Later();
            };
            row.Children.Add(option);
        }
        return row;
    }

    private static Button Link(string text, Action action, string? tip = null)
    {
        var b = new Button { Content = new TextBlock { Text = text, FontSize = 12, Foreground = Res("AccentTextBrush") }, Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, ToolTip = tip };
        b.Click += (_, _) => action();
        return b;
    }

    private static StackPanel Links(params Button[] links)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, -4, 0, -4) };
        foreach (var l in links) row.Children.Add(l);
        return row;
    }

    private readonly List<Func<string?>> readers = [];

    /// <summary>Casilla para escribir. <paramref name="read"/> devuelve el motivo si lo escrito no vale.</summary>
    private TextBox Typed(string text, Func<string, string?> read)
    {
        var box = Box(text);
        readers.Add(() => read(box.Text.Trim()));
        box.TextChanged += (_, _) => Later();
        return box;
    }

    /// <summary>Casilla a todo lo ancho, enrasada con los botones.</summary>
    private static StackPanel Wide(string caption, UIElement input)
    {
        var field = DialogParts.Field(caption, input);
        field.Margin = new Thickness(0, 0, 6, 8);
        return field;
    }

    private static Grid Pair(string a, UIElement first, string b, UIElement second)
    {
        var (left, right) = (DialogParts.Field(a, first), DialogParts.Field(b, second));
        left.Margin = new Thickness(0, 0, 6, 8);
        right.Margin = new Thickness(6, 0, 0, 8);
        return Two(left, right);
    }

    private static string? ReadPct(string text, Action<double> set)
    {
        if (!double.TryParse(text.TrimEnd('%').Trim().Replace('.', ','), NumberStyles.Float, Es, out var v)) return "El tamaño es un tanto por ciento: 100 es el real.";
        set(v);
        return null;
    }

    private static string? ReadLength(string text, string what, Action<double> set)
    {
        if (!Units.TryParse(text, out var mm)) return $"{what}: escribe una medida en {Units.Symbol}.";
        set(mm);
        return null;
    }

    private StackPanel PaperSection(bool width)
    {
        foreach (var s in PlotPaper.Sheets) sheetSize.Items.Add(s.Name);
        sheetSize.SelectedIndex = Math.Max(0, Array.FindIndex(PlotPaper.Sheets, s => s.Name == paper.Sheet));
        sheetTurn.Items.Add("En vertical");
        sheetTurn.Items.Add("En horizontal");
        sheetTurn.SelectedIndex = paper.Landscape ? 1 : 0;
        void PaperChanged(object s, SelectionChangedEventArgs e)
        {
            paper = new PlotPaper((string)sheetSize.SelectedItem, sheetTurn.SelectedIndex == 1);
            Later();
        }
        sheetSize.SelectionChanged += PaperChanged;
        sheetTurn.SelectionChanged += PaperChanged;
        sheetPart = new StackPanel { Children = { Pair("Hoja", sheetSize, "Posición", sheetTurn) } };
        rollPart = new StackPanel();
        if (width)
            rollPart.Children.Add(Wide($"Ancho del papel ({Units.Symbol})", Typed(Units.Format(piecePlot.PaperWidthMm), t => Sheets ? null : ReadLength(t, "Ancho del papel", v => piecePlot = piecePlot with { PaperWidthMm = v }))));
        foreach (var r in new[] { toRoll, toSheets }) r.Checked += (_, _) => Later();
        rollPart.Margin = sheetPart.Margin = new Thickness(0, 4, 0, 0);
        return Section("Papel", new UniformGrid { Rows = 1, Children = { toRoll, toSheets } }, rollPart, sheetPart);
    }

    private StackPanel PieceOptions()
    {
        var how = Choose([("Cada una aparte", "IconSizesApart", false), ("Una encima de otra", "IconSizesNested", true)], piecePlot.Nested, v => piecePlot = piecePlot with { Nested = v });
        var join = Chip("Unir los puntos que escalan", piecePlot.JoinGrades, v => piecePlot = piecePlot with { JoinGrades = v }, null, "Una línea une cada punto con el mismo de las demás tallas");
        join.HorizontalAlignment = HorizontalAlignment.Left;
        (severalPart, joinPart) = (how, join);
        for (var k = 0; k < doc.CutSizes.Count; k++) sizeChips.Add(SizeChip(k));
        ShowSizes();
        void Use(PlotSizes which)
        {
            piecePlot = piecePlot with { Sizes = which, Chosen = "" };
            ShowSizes();
            Later();
        }
        var sizesPart = Section("Tallas", Links(Link("Todas", () => Use(PlotSizes.All)), Link("Solo la base", () => Use(PlotSizes.Base)), Link("Donde cambia", () => Use(PlotSizes.Breaks), "La primera, la última, la base y aquellas en las que cambia lo que crece")),
            [Chips([.. sizeChips]), how, join]);

        var draw = Section("Qué se dibuja", Chips(
            Chip("Costura", piecePlot.Sew, v => piecePlot = piecePlot with { Sew = v }, "IconSeam"), Chip("Hilo", piecePlot.Grain, v => piecePlot = piecePlot with { Grain = v }, "IconGrain"),
            Chip("Piquetes", piecePlot.Notches, v => piecePlot = piecePlot with { Notches = v }, "IconNotch"), Chip("Taladros", piecePlot.Drills, v => piecePlot = piecePlot with { Drills = v }, "IconDrill"),
            Chip("Líneas de dentro", piecePlot.Internals, v => piecePlot = piecePlot with { Internals = v }, "IconLine"),
            Chip("Mis textos", piecePlot.Notes, v => piecePlot = piecePlot with { Notes = v }, "IconAnnotation", "Los textos que has puesto tú en las piezas"),
            Chip("Nombres de los puntos", piecePlot.PointNames, v => piecePlot = piecePlot with { PointNames = v }, "IconLineName"),
            Chip("Talla en el borde", piecePlot.SizeOnEdge, v => piecePlot = piecePlot with { SizeOnEdge = v }, "IconTextOnLine", "La talla, escrita en cada lado de la pieza: con varias juntas se sabe de cuál es cada línea"),
            Chip("Reglas", piecePlot.RuleNumbers, v => piecePlot = piecePlot with { RuleNumbers = v }, "IconGradeRules", "El número de la regla de escalado de cada punto: R1, R2…")));

        ToggleButton Data(string text, PlotData what, string? tip = null) =>
            Chip(text, piecePlot.Data.HasFlag(what), v => piecePlot = piecePlot with { Data = v ? piecePlot.Data | what : piecePlot.Data & ~what }, null, tip);
        var write = Section("Qué se escribe en cada pieza", Chips(
            Data("Nombre", PlotData.Name), Data("Talla", PlotData.Size), Data("Cuántas y tejido", PlotData.Cut), Data("Modelo", PlotData.Reference, "Referencia y descripción del modelo"),
            Data("Categoría", PlotData.Category, "Categoría y descripción de la pieza"), Data("Área y contorno", PlotData.Measures), Data("Fecha", PlotData.Date)),
            Choose([("En el centro", null, PlotTextAt.Center), ("Junto al hilo", null, PlotTextAt.Grain)], piecePlot.TextAt, v => piecePlot = piecePlot with { TextAt = v }));

        var gap = Typed(Units.Format(piecePlot.GapMm), t => ReadLength(t, "Separación", v => piecePlot = piecePlot with { GapMm = v }));
        var place = Section("Colocación y tamaño",
            Choose([("Gastar menos", null, PlotTurn.LessPaper), ("Sin girar", null, PlotTurn.None), ("Giradas 90°", null, PlotTurn.Quarter)], piecePlot.Turn, v => piecePlot = piecePlot with { Turn = v }),
            Chips(Chip("Dejarlas donde están en la mesa", piecePlot.Layout == PlotLayout.OnTable, v => piecePlot = piecePlot with { Layout = v ? PlotLayout.OnTable : PlotLayout.Arranged }, null,
                "Sin colocarlas para ahorrar papel. Con varias tallas aparte no se puede: se montarían.")),
            Wide($"Separación entre piezas ({Units.Symbol})", gap),
            Scale(piecePlot.ScaleXPct, piecePlot.ScaleYPct, v => piecePlot = piecePlot with { ScaleXPct = v }, v => piecePlot = piecePlot with { ScaleYPct = v }));
        return new StackPanel { Children = { PaperSection(width: true), sizesPart, PiecesSection(), draw, write, place } };
    }

    /// <summary>Botón de una talla, con el color que lleva en el papel.</summary>
    private ToggleButton SizeChip(int size)
    {
        var isBase = size == doc.CutSizes.BaseIndex;
        var swatch = new Border { Width = 11, Height = 11, CornerRadius = new CornerRadius(3), Background = MarkerSurface.SizeBrush(size), BorderBrush = Res("IconBrush"), BorderThickness = new Thickness(0.8), VerticalAlignment = VerticalAlignment.Center };
        var chip = new ToggleButton
        {
            Style = ChipStyle, ToolTip = isBase ? "Talla base" : null, MinWidth = 52,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, new TextBlock { Text = doc.CutSizes.Names[size], Margin = new Thickness(6, 0, 0, 0), FontWeight = isBase ? FontWeights.Bold : FontWeights.Normal } } },
        };
        void Changed(object s, RoutedEventArgs e)
        {
            if (showingSizes) return;
            piecePlot = piecePlot.Choosing(doc.CutSizes, Enumerable.Range(0, sizeChips.Count).Where(k => sizeChips[k].IsChecked == true));
            ShowSizes(); // al apagar la última vuelve la base: sin tallas no hay nada que sacar
            Later();
        }
        chip.Checked += Changed;
        chip.Unchecked += Changed;
        return chip;
    }

    private bool showingSizes;

    private void ShowSizes()
    {
        if (sizeChips.Count == 0) return;
        IReadOnlyList<int> on;
        try
        {
            on = PiecePlotting.SizesOf(doc, piecePlot);
        }
        catch (ArgumentException)
        {
            on = []; // una talla que no está: lo dice el cálculo
        }
        showingSizes = true;
        for (var k = 0; k < sizeChips.Count; k++) sizeChips[k].IsChecked = on.Contains(k);
        showingSizes = false;
        // Lo de «aparte o encima» solo cuenta con varias tallas; lo de unir puntos, con ellas encima.
        severalPart!.Visibility = on.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        joinPart!.Visibility = on.Count > 1 && piecePlot.Nested ? Visibility.Visible : Visibility.Collapsed;
    }

    private StackPanel Scale(double x, double y, Action<double> setX, Action<double> setY)
    {
        var part = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        part.Children.Add(Pair("Tamaño a lo largo (%)", Typed(x.ToString("0.###", Es), t => ReadPct(t, setX)), "Tamaño a lo alto (%)", Typed(y.ToString("0.###", Es), t => ReadPct(t, setY))));
        return part;
    }

    private StackPanel PiecesSection()
    {
        var list = new WrapPanel();
        var shapes = PiecesPicture.Shapes(doc).ToDictionary(s => s.Id);
        foreach (var piece in doc.PiecesOnTable)
        {
            var picture = new PiecesPicture { Width = 84, Height = 58, Pad = 5 };
            picture.Show(shapes.TryGetValue(piece.Id, out var shape) ? [shape] : [], [piece.Id]);
            var tile = Chip("", true, _ => { }, null, piece.Name);
            tile.Content = new StackPanel { Width = 84, Children = { picture, new TextBlock { Text = piece.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center } } };
            tile.Padding = new Thickness(5, 4, 5, 5);
            System.Windows.Automation.AutomationProperties.SetName(tile, piece.Name);
            void Mark(object s, RoutedEventArgs e) => picture.Mark(tile.IsChecked == true ? [piece.Id] : []);
            tile.Checked += Mark;
            tile.Unchecked += Mark;
            pieces.Add((tile, picture, piece.Id));
            list.Children.Add(tile);
        }
        void All(bool on)
        {
            foreach (var (tile, _, _) in pieces) tile.IsChecked = on;
        }
        var side = Links(Link("Todas", () => All(true)), Link("Ninguna", () => All(false)));
        side.Children.Insert(0, piecesCount);
        return Section("Piezas", side, [new ScrollViewer { MaxHeight = 196, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list }]);
    }

    private StackPanel MarkerOptions()
    {
        return new StackPanel
        {
            Children =
            {
                PaperSection(width: false),
                Section("Qué se dibuja", Chips(
                    Chip("Piquetes", markerPlot.Notches, v => markerPlot = markerPlot with { Notches = v }, "IconNotch"), Chip("Taladros", markerPlot.Drills, v => markerPlot = markerPlot with { Drills = v }, "IconDrill"),
                    Chip("Hilo", markerPlot.Grain, v => markerPlot = markerPlot with { Grain = v }, "IconGrain"), Chip("Costura", markerPlot.Sew, v => markerPlot = markerPlot with { Sew = v }, "IconSeam"),
                    Chip("Líneas de dentro", markerPlot.Internals, v => markerPlot = markerPlot with { Internals = v }, "IconLine"),
                    Chip("Líneas de guía", markerPlot.Guides, v => markerPlot = markerPlot with { Guides = v }, "IconGuideAcross", "Las que hayas puesto en la marcada, con su texto"),
                    Chip("Rayas de la tela", markerPlot.Pattern, v => markerPlot = markerPlot with { Pattern = v }, "IconStripes", "Si la marcada las lleva"))),
                Section("Borde de la tela", Choose([("Todo alrededor", null, PlotFrame.All), ("Solo abajo", null, PlotFrame.Bottom), ("Sin borde", null, PlotFrame.None)], markerPlot.Frame, v => markerPlot = markerPlot with { Frame = v })),
                LabelsSection(),
                Section("Para el cortador", Chips(Chip("Datos al pie", markerPlot.Info, v => markerPlot = markerPlot with { Info = v }, "IconOrder", "Código, orden, modelo, tallas y cantidades, ancho, largo, aprovechamiento y fecha"))),
                Section("Tamaño", Scale(markerPlot.ScaleXPct, markerPlot.ScaleYPct, v => markerPlot = markerPlot with { ScaleXPct = v }, v => markerPlot = markerPlot with { ScaleYPct = v })),
            },
        };
    }

    // ---------- Qué se escribe en cada pieza de la marcada (0.51) ----------

    private readonly StackPanel labelChips = new();

    /// <summary>La categoría de la que se están eligiendo los textos, o null si son los de todas.</summary>
    private string? labelsOf;

    private StackPanel LabelsSection()
    {
        // Las categorías de las piezas de esta marcada, por si alguna lleva menos cosas.
        string[] categories = [.. MarkerGeometry.ValidPlacements(doc, doc.Marker).Select(p => doc.ForMarkers.InfoOf(p.Instance.PieceId).Category.Trim()).Where(c => c.Length > 0)
            .GroupBy(c => c.ToLowerInvariant()).Select(g => g.First()).Order(StringComparer.CurrentCultureIgnoreCase)];
        ShowLabelChips();
        var items = new List<UIElement>();
        if (categories.Length > 0)
        {
            var which = new ComboBox { Margin = new Thickness(0, 0, 6, 8) };
            System.Windows.Automation.AutomationProperties.SetName(which, "En qué piezas");
            which.Items.Add("En todas las piezas");
            foreach (var c in categories) which.Items.Add($"En las de categoría «{c}»");
            which.SelectedIndex = 0;
            which.SelectionChanged += (_, _) =>
            {
                labelsOf = which.SelectedIndex <= 0 ? null : categories[which.SelectedIndex - 1];
                ShowLabelChips();
            };
            items.Add(which);
        }
        items.Add(labelChips);
        items.Add(Choose([("En el centro", null, PlotTextAt.Center), ("Junto al hilo", null, PlotTextAt.Grain)], markerPlot.TextAt, v => markerPlot = markerPlot with { TextAt = v }));
        return Section("Qué se escribe en cada pieza", [.. items]);
    }

    private void ShowLabelChips()
    {
        labelChips.Children.Clear();
        static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.CurrentCultureIgnoreCase);
        MarkerData Now() => labelsOf is { } c && markerPlot.ByCategory.FirstOrDefault(x => Same(x.Category, c)) is { } own ? own.Data : markerPlot.Data;
        void Set(MarkerData what, bool on)
        {
            var data = on ? Now() | what : Now() & ~what;
            markerPlot = labelsOf is not { } c ? markerPlot with { Data = data } : markerPlot with { ByCategory = [.. markerPlot.ByCategory.Where(x => !Same(x.Category, c)), new CategoryData(c, data)] };
            ShowLabelChips();
        }
        var now = Now();
        ToggleButton Data(string text, MarkerData what, string? tip = null) => Chip(text, now.HasFlag(what), v => Set(what, v), null, tip);
        labelChips.Children.Add(Chips(
            Data("Nombre", MarkerData.Name), Data("Talla", MarkerData.Size),
            Data("Prenda", MarkerData.Garment, "Prenda 1, 2, 3…: para juntar después las piezas que van en la misma"),
            Data("Derecha o izquierda", MarkerData.Side, "En las piezas que van en pares"),
            Data("Modelo", MarkerData.Model, "La referencia del modelo. Con varios modelos en la misma tela, para no mezclarlos"),
            Data("Categoría", MarkerData.Category), Data("Descripción", MarkerData.Description, "La que tenga la pieza en sus datos"), Data("Un texto mío", MarkerData.Text)));
        if (labelsOf is { } name && markerPlot.ByCategory.Any(x => Same(x.Category, name)))
            labelChips.Children.Add(Links(Link("Que lleve lo mismo que las demás", () =>
            {
                markerPlot = markerPlot with { ByCategory = [.. markerPlot.ByCategory.Where(x => !Same(x.Category, name))] };
                ShowLabelChips();
                Later();
            })));
        if (now.HasFlag(MarkerData.Text)) labelChips.Children.Add(Wide("Mi texto", Loose(markerPlot.Text, MarkerPlot.MaxTextLength, t => markerPlot = markerPlot with { Text = t })));
        if (now.HasFlag(MarkerData.Garment))
        {
            labelChips.Children.Add(Wide("La primera prenda es la (un número o una letra)", Loose(markerPlot.FirstGarment, 6, t => markerPlot = markerPlot with { FirstGarment = t })));
            if (doc.Guests.Count > 0)
                labelChips.Children.Add(Chips(Chip("Empezar otra vez en cada modelo", markerPlot.GarmentsPerModel, v => markerPlot = markerPlot with { GarmentsPerModel = v })));
        }
        if (now.HasFlag(MarkerData.Side))
            labelChips.Children.Add(Choose([("La dibujada es la derecha", null, false), ("Es la izquierda", null, true)], markerPlot.DrawnIsLeft, v => markerPlot = markerPlot with { DrawnIsLeft = v }));
    }

    /// <summary>Casilla en la que vale cualquier cosa.</summary>
    private TextBox Loose(string text, int most, Action<string> set)
    {
        var box = Box(text);
        box.MaxLength = most;
        box.TextChanged += (_, _) =>
        {
            set(box.Text);
            Later();
        };
        return box;
    }

    /// <summary>Elige qué se escribe (prueba de humo).</summary>
    internal void Write(MarkerData data, string text)
    {
        markerPlot = markerPlot with { Data = data, Text = text };
        ShowLabelChips();
        Recalculate();
    }

    /// <summary>Encima del papel: cuánto se gasta y cuánto de eso acaba en piezas.</summary>
    private Border Head()
    {
        usedPart = new StackPanel { Width = 190, Margin = new Thickness(24, 6, 0, 0), Children = { usedText, new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Res("SegmentBackBrush"), Margin = new Thickness(0, 6, 0, 0), Child = usedBar } } };
        var row = new DockPanel();
        DockPanel.SetDock(usedPart, Dock.Right);
        row.Children.Add(usedPart);
        row.Children.Add(new StackPanel { Children = { headline, detail, warning } });
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 11, 18, 12), Child = row };
    }

    /// <summary>Acercar, alejar y verlo entero, sobre el papel.</summary>
    private Border ZoomPill()
    {
        Button Small(string text, Action action, string tip)
        {
            var b = new Button { Content = new TextBlock { Text = text, FontSize = 13, TextAlignment = TextAlignment.Center, MinWidth = 12 }, Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => action();
            return b;
        }
        return new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Margin = new Thickness(0, 0, 14, 10),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { Small("−", () => preview.Zoom(1 / 1.3), "Alejar"), Small("+", () => preview.Zoom(1.3), "Acercar"), Small("Verlo entero", preview.Fit, "También con doble clic en el papel") } },
        };
    }

    private Border Foot()
    {
        var row = new DockPanel { LastChildFill = false };
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
        foreach (var b in new[] { close, print, plt })
        {
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        row.Children.Add(new TextBlock { Text = "Rueda del ratón para acercar, arrastrar para mover.", FontSize = 12, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center });
        return new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 10, 18, 12), Child = new StackPanel { Children = { message, row } } };
    }

    // ---------- Cálculo ----------

    /// <summary>Se calcula cuando se deja de tocar, no con cada tecla.</summary>
    private void Later()
    {
        if (filling) return;
        wait.Stop();
        wait.Start();
    }

    internal void Recalculate()
    {
        wait.Stop();
        rollPart.Visibility = Sheets ? Visibility.Collapsed : Visibility.Visible;
        sheetPart.Visibility = Sheets ? Visibility.Visible : Visibility.Collapsed;
        ShowSizes();
        plt.Visibility = Sheets ? Visibility.Collapsed : Visibility.Visible;
        (print.IsDefault, plt.IsDefault) = (Sheets, !Sheets);
        if (Sheets && Application.Current.TryFindResource("AccentButtonStyle") is Style accent) print.Style = accent;
        else print.ClearValue(StyleProperty);
        print.FontWeight = Sheets ? FontWeights.SemiBold : FontWeights.Normal;
        print.Content = Sheets ? "Imprimir…" : "Imprimir en Windows…";
        print.ToolTip = Sheets ? null : "Para un plotter instalado como impresora, o para guardar en PDF";
        piecesCount.Text = $"{pieces.Count(p => p.Tile.IsChecked == true)} de {pieces.Count}";
        foreach (var read in readers)
            if (read() is { } wrong)
            {
                Cannot(wrong);
                return;
            }
        try
        {
            var (made, drawings, width, warnings) = Make(paper.Page);
            sheet = made;
            tiles = Sheets ? PrintTiles.For(sheet, paper.Page) : [];
            Note(message, "");
            Describe(drawings, width);
            warning.Text = string.Join(" ", warnings);
            warning.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            preview.Nothing = marker ? "Coloca alguna pieza en la tela y vuelve." : "Marca alguna pieza y se verá aquí.";
            preview.Show(sheet, width, tiles, drawings);
            print.IsEnabled = plt.IsEnabled = sheet.Paths.Count > 0;
        }
        catch (ArgumentException ex)
        {
            Cannot(ex.Message);
        }
    }

    private void Cannot(string why)
    {
        Note(message, why, error: true);
        print.IsEnabled = plt.IsEnabled = false;
    }

    /// <summary>Lo que sale con los ajustes de ahora, con cada dibujo para pintarlo en la vista previa.</summary>
    private (PlotSheet Sheet, IReadOnlyList<PlotPiece> Drawings, double? PaperMm, IReadOnlyList<string> Warnings) Make(PaperPage page)
    {
        if (marker)
        {
            var made = MarkerPlotting.Build(doc, doc.Marker, markerPlot, DateTime.Now);
            var problems = MarkerGeometry.Problems(doc, doc.Marker).Count;
            var left = MarkerGeometry.Unplaced(doc, doc.Marker).Count;
            var warnings = new List<string>();
            if (left > 0) warnings.Add(left == 1 ? "Falta 1 pieza por colocar." : $"Faltan {left} piezas por colocar.");
            if (problems > 0) warnings.Add(problems == 1 ? "Hay 1 pieza en rojo: mírala antes de cortar." : $"Hay {problems} piezas en rojo: míralas antes de cortar.");
            var (sx, sy) = (markerPlot.ScaleXPct / 100, markerPlot.ScaleYPct / 100);
            var placed = MarkerGeometry.ValidPlacements(doc, doc.Marker).Select(p =>
            {
                Vec2[] shape = [.. MarkerGeometry.PlacedShape(doc, doc.Marker, p).Select(v => new Vec2(v.X * sx, v.Y * sy))];
                return new PlotPiece($"{doc.ForMarkers.PieceOf(p.Instance.PieceId).Name} {doc.ForMarkers.SizeName(p.Instance)}", new Vec2(shape.Min(v => v.X), shape.Min(v => v.Y)), new Vec2(shape.Max(v => v.X), shape.Max(v => v.Y)),
                    [(MarkerBook.ColorOf(p.Instance), shape)])
                {
                    Written = markerPlot is { Data: MarkerPlotting.Usual, ByCategory.Count: 0 } ? null : string.Join("\n", MarkerPlotting.LinesOf(doc, doc.Marker, p, markerPlot).Select(l => l.Text)),
                };
            }).ToArray();
            return (made, placed, null, warnings);
        }
        var only = pieces.Where(p => p.Tile.IsChecked == true).Select(p => p.PieceId).ToHashSet();
        var r = Sheets ? PiecePlotting.BuildForSheets(doc, piecePlot, DateTime.Now, page, only, stacks) : PiecePlotting.Build(doc, piecePlot, DateTime.Now, only, stacks);
        string Sizes(PlotItem i) => i.Sizes.Count == 1 ? doc.CutSizes.Names[i.Sizes[0]] : $"{doc.CutSizes.Names[i.Sizes[0]]}–{doc.CutSizes.Names[i.Sizes[^1]]}";
        var drawings = r.Items.Select(i => new PlotPiece($"{i.Name} {Sizes(i)}", i.Min, i.Max, [.. i.Sizes.Zip(i.Cuts)])).ToArray();
        return (r.Sheet, drawings, r.PaperMm, r.Warnings);
    }

    private bool RealSize => marker ? markerPlot.IsRealSize : piecePlot.IsRealSize;

    private void Describe(IReadOnlyList<PlotPiece> drawings, double? paperMm)
    {
        var items = drawings.Count;
        var (min, max) = sheet.Bounds;
        ShowUsed(drawings, paperMm);
        if (sheet.Paths.Count == 0)
        {
            headline.Text = marker ? "La marcada está vacía" : "No hay nada que sacar";
            detail.Text = marker ? "Coloca alguna pieza en la tela y vuelve." : "Marca alguna pieza.";
            return;
        }
        var length = $"{Units.Format(max.X - min.X)} {Units.Symbol}";
        headline.Text = Sheets ? $"{tiles.Count} {(tiles.Count == 1 ? "hoja" : "hojas")} {paper.Sheet}" : $"{length} de papel";
        var what = marker ? $"{items} {(items == 1 ? "pieza colocada" : "piezas colocadas")}" : $"{items} {(items == 1 ? "dibujo" : "dibujos")}";
        var size = RealSize ? "a tamaño real" : "a otro tamaño, no el real";
        var join = Sheets && tiles.Count > 1 ? $" Se pegan con {Units.Format(PaperPage.OverlapMm)} {Units.Symbol} de solape; cada una lleva su fila y su columna." : "";
        var tall = marker && !Sheets ? $" Papel de {Units.Format(max.Y - min.Y)} {Units.Symbol} de ancho, por lo menos." : "";
        detail.Text = $"{what}, {size}.{join}{tall}";
    }

    /// <summary>Qué parte del papel (o de la tela, en la marcada) acaba en piezas.</summary>
    private void ShowUsed(IReadOnlyList<PlotPiece> drawings, double? paperMm)
    {
        var (min, max) = sheet.Bounds;
        double? share = null;
        if (drawings.Count > 0)
        {
            if (marker) share = MarkerGeometry.EfficiencyPercent(doc, doc.Marker) / 100;
            else
            {
                var used = drawings.Sum(d => d.Cuts.Max(c => Math.Abs(Polygon.SignedArea(c.Outline))));
                var total = Sheets ? tiles.Sum(t => t.WidthMm * t.HeightMm) : (max.X - min.X) * (paperMm ?? max.Y - min.Y);
                share = total > 0 ? used / total : null;
            }
        }
        usedPart.Visibility = share is null ? Visibility.Collapsed : Visibility.Visible;
        if (share is not double s) return;
        s = Math.Clamp(s, 0, 1);
        usedText.Text = $"{(marker ? "Tela aprovechada" : "Papel aprovechado")}: {(s * 100).ToString("0", Es)} %";
        usedBar.Width = usedPart.Width * s;
    }

    // ---------- Salida ----------

    private void SavePlt()
    {
        Recalculate();
        if (!plt.IsEnabled) return;
        var save = new SaveFileDialog { Filter = "Plotter HP-GL|*.plt", DefaultExt = ".plt", FileName = fileName + ".plt" };
        if (save.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(save.FileName, Hpgl.Write(sheet), Encoding.Latin1);
            var (min, max) = sheet.Bounds;
            Note(message, $"Guardado «{Path.GetFileName(save.FileName)}»: {Units.Format(max.X - min.X)} × {Units.Format(max.Y - min.Y)} {Units.Symbol}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note(message, $"No se pudo guardar. {ex.Message}", error: true);
        }
    }

    private void Print()
    {
        Recalculate();
        if (!print.IsEnabled) return;
        try
        {
            var dialog = new PrintDialog();
            if (Sheets)
            {
                var chosen = PlotPaper.Sheets.First(s => s.Name == paper.Sheet);
                dialog.PrintTicket.PageMediaSize = new PageMediaSize(chosen.Media, chosen.Width * DipPerMm, chosen.Height * DipPerMm);
                dialog.PrintTicket.PageOrientation = paper.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
            }
            if (dialog.ShowDialog() != true) return;
            // Manda el papel que se haya dejado en la ventana de la impresora: si no es el de aquí, se vuelve a colocar para ese.
            var page = new PaperPage(dialog.PrintableAreaWidth / DipPerMm, dialog.PrintableAreaHeight / DipPerMm);
            var made = Make(page).Sheet;
            var pages = PrintPages(made, page, RealSize);
            if (pages.Count == 0) return;
            // Antes de gastar un número de hojas distinto del que se estaba viendo, se pregunta.
            if (pages.Count != Math.Max(1, tiles.Count))
            {
                var ask = new Chrome.AppDialog(this, Chrome.DialogKind.Question, "Imprimir",
                    $"Con el papel elegido en la impresora ({Units.Format(page.WidthMm)} × {Units.Format(page.HeightMm)} {Units.Symbol}) {(pages.Count == 1 ? "sale 1 hoja" : $"salen {pages.Count} hojas para pegar")}.",
                    ["Imprimir", "Cancelar"], 0, 1);
                ask.ShowDialog();
                if (ask.Choice != 0) return;
            }
            var job = new FixedDocument();
            var size = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            job.DocumentPaginator.PageSize = size;
            foreach (var visual in pages)
            {
                var fixedPage = new FixedPage { Width = size.Width, Height = size.Height };
                fixedPage.Children.Add(new VisualHost(visual));
                var content = new PageContent();
                ((System.Windows.Markup.IAddChild)content).AddChild(fixedPage);
                job.Pages.Add(content);
            }
            dialog.PrintDocument(job.DocumentPaginator, "GEBECAD " + fileName);
            Note(message, $"{(pages.Count == 1 ? "Enviada 1 hoja" : $"Enviadas {pages.Count} hojas")} a la impresora." + (RealSize ? " Comprueba con una regla los 10 cm marcados al pie." : ""));
        }
        catch (Exception ex) when (ex is ArgumentException or PrintSystemException or InvalidOperationException)
        {
            Note(message, $"No se pudo imprimir. {ex.Message}", error: true);
        }
    }

    /// <summary>
    /// Las hojas, sin las que quedarían en blanco. Cada una lleva su fila y su columna, las marcas de pegado y, al pie, 10 cm marcados para comprobar con una
    /// regla que la impresora no ha cambiado el tamaño.
    /// </summary>
    internal static IReadOnlyList<DrawingVisual> PrintPages(PlotSheet sheet, PaperPage page, bool realSize)
    {
        var tiles = PrintTiles.For(sheet, page);
        if (tiles.Count == 0) return [];
        var used = tiles.Select(t => (t.Row, t.Col)).ToHashSet();
        var (rows, cols) = (tiles.Max(t => t.Row) + 1, tiles.Max(t => t.Col) + 1);
        var ink = new PlotInk(sheet);
        var guide = new Pen(Brushes.Gray, 0.4) { DashStyle = new DashStyle([4, 4], 0) };
        var font = new Typeface("Segoe UI");
        FormattedText Small(string text) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 3 * DipPerMm, Brushes.Black, 1);
        var pages = new List<DrawingVisual>();
        foreach (var t in tiles)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var (width, height, overlap) = (t.WidthMm * DipPerMm, t.HeightMm * DipPerMm, PaperPage.OverlapMm * DipPerMm);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));
                ink.Draw(dc, new Point(-t.Origin.X * DipPerMm, height + t.Origin.Y * DipPerMm), DipPerMm, 0.9);
                // Hasta dónde llega el solape con la hoja de la derecha y con la de arriba.
                if (used.Contains((t.Row, t.Col + 1))) dc.DrawLine(guide, new Point(width - overlap, 0), new Point(width - overlap, height));
                if (used.Contains((t.Row + 1, t.Col))) dc.DrawLine(guide, new Point(0, overlap), new Point(width, overlap));
                dc.Pop();
                if (realSize && t.WidthMm >= 200) Ruler(dc, new Point(width - 107 * DipPerMm, height + 4 * DipPerMm), Small("10 cm"));
                var place = tiles.Count == 1 ? "" : $" · fila {t.Row + 1} de {rows}, columna {t.Col + 1} de {cols}";
                dc.DrawText(Small($"GEBECAD · hoja {pages.Count + 1} de {tiles.Count}{place} · {(realSize ? "tamaño real" : "no es el tamaño real")}"), new Point(5 * DipPerMm, height + 2 * DipPerMm));
            }
            pages.Add(visual);
        }
        return pages;
    }

    /// <summary>Regla de 10 cm al pie, fuera del dibujo para que no se confunda con él.</summary>
    private static void Ruler(DrawingContext dc, Point from, FormattedText label)
    {
        var pen = new Pen(Brushes.Black, 0.8);
        var tick = 1.5 * DipPerMm;
        dc.DrawLine(pen, from, new Point(from.X + 100 * DipPerMm, from.Y));
        for (var cm = 0; cm <= 10; cm++)
        {
            var x = from.X + cm * 10 * DipPerMm;
            dc.DrawLine(pen, new Point(x, from.Y - (cm % 5 == 0 ? tick : tick / 2)), new Point(x, from.Y + (cm % 5 == 0 ? tick : 0)));
        }
        dc.DrawText(label, new Point(from.X + 25 * DipPerMm - label.Width / 2, from.Y + 0.2 * DipPerMm));
    }

    /// <summary>Pone un dibujo dentro de una página para imprimir.</summary>
    private sealed class VisualHost : FrameworkElement
    {
        private readonly Visual visual;

        public VisualHost(Visual visual)
        {
            this.visual = visual;
            AddVisualChild(visual);
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => visual;
    }
}
