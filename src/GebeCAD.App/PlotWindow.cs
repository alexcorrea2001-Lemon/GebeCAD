using System.Globalization;
using System.IO;
using System.Printing;
using System.Text;
using System.Windows;
using System.Windows.Controls;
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
/// salir. En «Marcada» saca la marcada.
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
    private readonly TextBlock headline = new() { FontSize = 16, FontWeight = FontWeights.SemiBold }, detail = new() { FontSize = 12, Foreground = Res("MutedTextBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock warning = new() { FontSize = 12, Foreground = Res("WarnBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MaxHeight = 52, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock message = Message();
    private readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly Button print, plt;
    private readonly RadioButton toRoll = new() { Content = "Rollo de plotter", GroupName = "destino" }, toSheets = new() { Content = "Hojas para pegar", GroupName = "destino" };
    private readonly ComboBox sheetSize = new(), sheetTurn = new();
    private readonly List<(CheckBox Box, int PieceId)> pieces = [];
    private readonly TextBlock piecesCount = Caption("");
    private StackPanel rollPart = null!, sheetPart = null!;
    private readonly ScrollViewer scroller;
    private UIElement? chosenPart;
    private TextBox? chosen;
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
        Setup(this, marker ? "Imprimir y plotter: marcada" : "Imprimir y plotter", 1140);
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        Height = Math.Min(780, SystemParameters.WorkArea.Height - 40);
        (MinWidth, MinHeight) = (860, 520);
        Foreground = Res("TextBrush");
        FontSize = 13;
        print = PrimaryBtn("Imprimir…", Print);
        plt = PrimaryBtn("Guardar para el plotter…", SavePlt, "Guarda un archivo .plt (HP-GL) a su tamaño, que es el que entienden los plotters");
        (sheets ? toSheets : toRoll).IsChecked = true;

        scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18, 14, 18, 14), Child = marker ? MarkerOptions() : PieceOptions() } };
        var options = new Border
        {
            Width = 336, Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = scroller,
        };
        DockPanel.SetDock(options, Dock.Left);
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        var head = new Border { Padding = new Thickness(18, 12, 18, 12), Child = new StackPanel { Children = { headline, detail, warning } } };
        DockPanel.SetDock(head, Dock.Top);
        Content = new DockPanel { Children = { foot, options, head, preview } };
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

    /// <summary>Cambia los ajustes desde fuera de la ventana (prueba de humo). El ancho y la separación siguen siendo los escritos.</summary>
    internal void Use(PiecePlot next)
    {
        piecePlot = next;
        if (chosen is not null) chosen.Text = next.Chosen;
        Recalculate();
    }

    // ---------- Lo que se elige ----------

    private bool Sheets => toSheets.IsChecked == true;

    private static StackPanel Section(string title, params UIElement[] items)
    {
        var part = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        part.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var i in items) part.Children.Add(i);
        return part;
    }

    /// <summary>Casillas en dos columnas.</summary>
    private static Grid Two(params UIElement[] items)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < items.Length; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(items[i], i / 2);
            Grid.SetColumn(items[i], i % 2);
            grid.Children.Add(items[i]);
        }
        return grid;
    }

    private CheckBox Check(string text, bool on, Action<bool> set, string? tip = null)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on, ToolTip = tip, Margin = new Thickness(0, 0, 8, 4), VerticalContentAlignment = VerticalAlignment.Center };
        void Changed(object s, RoutedEventArgs e)
        {
            set(box.IsChecked == true);
            Later();
        }
        box.Checked += Changed;
        box.Unchecked += Changed;
        return box;
    }

    private ComboBox Pick<T>(IReadOnlyList<(string Text, T Value)> options, T now, Action<T> set)
    {
        var combo = new ComboBox { ItemsSource = options.Select(o => o.Text).ToArray(), SelectedIndex = Math.Max(0, options.ToList().FindIndex(o => Equals(o.Value, now))), HorizontalAlignment = HorizontalAlignment.Stretch };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0) return;
            set(options[combo.SelectedIndex].Value);
            Later();
        };
        return combo;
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
            rollPart.Children.Add(DialogParts.Field($"Ancho del papel ({Units.Symbol})", Typed(Units.Format(piecePlot.PaperWidthMm), t => Sheets ? null : ReadLength(t, "Ancho del papel", v => piecePlot = piecePlot with { PaperWidthMm = v }))));
        toRoll.Margin = new Thickness(0, 0, 0, 2);
        toSheets.Margin = new Thickness(0, 0, 0, 8);
        foreach (var r in new[] { toRoll, toSheets }) r.Checked += (_, _) => Later();
        return Section("Papel", toRoll, toSheets, rollPart, sheetPart);
    }

    private StackPanel PieceOptions()
    {
        chosen = Typed(piecePlot.Chosen, t =>
        {
            piecePlot = piecePlot with { Chosen = t };
            return null;
        });
        var chosenField = DialogParts.Field("Cuáles, por ejemplo: 38-42, 46", chosen);
        chosenPart = chosenField;
        var sizes = Pick([("Solo la base", PlotSizes.Base), ("Todas", PlotSizes.All), ("Las que yo escriba", PlotSizes.Chosen), ("La más pequeña", PlotSizes.Smallest), ("La más grande", PlotSizes.Largest),
            ("Donde cambia el escalado", PlotSizes.Breaks)], piecePlot.Sizes, v => piecePlot = piecePlot with { Sizes = v });
        sizes.Margin = new Thickness(0, 0, 10, 8);
        var sizesPart = Section("Tallas", sizes, chosenField,
            Check("Una encima de otra", piecePlot.Nested, v => piecePlot = piecePlot with { Nested = v }, "Un dibujo por pieza con todas sus tallas. Si no, cada talla sale aparte."),
            Check("Unir los puntos que escalan", piecePlot.JoinGrades, v => piecePlot = piecePlot with { JoinGrades = v }, "Con las tallas una encima de otra, una línea une cada punto con el mismo de las demás tallas"));

        var turn = Pick([("Como gasten menos papel", PlotTurn.LessPaper), ("Como están en la mesa", PlotTurn.None), ("Todas giradas 90°", PlotTurn.Quarter)], piecePlot.Turn, v => piecePlot = piecePlot with { Turn = v });
        var gap = Typed(Units.Format(piecePlot.GapMm), t => ReadLength(t, "Separación", v => piecePlot = piecePlot with { GapMm = v }));
        turn.HorizontalAlignment = HorizontalAlignment.Stretch;
        var place = Section("Colocación", DialogParts.Field("Giro de las piezas", turn), DialogParts.Field($"Separación entre piezas ({Units.Symbol})", gap),
            Check("Dejarlas donde están en la mesa", piecePlot.Layout == PlotLayout.OnTable, v => piecePlot = piecePlot with { Layout = v ? PlotLayout.OnTable : PlotLayout.Arranged },
                "Sin colocarlas para ahorrar papel. Con varias tallas aparte no se puede: se montarían."),
            Scale(piecePlot.ScaleXPct, piecePlot.ScaleYPct, v => piecePlot = piecePlot with { ScaleXPct = v }, v => piecePlot = piecePlot with { ScaleYPct = v }));

        var draw = Section("Qué se dibuja", Two(
            Check("Costura", piecePlot.Sew, v => piecePlot = piecePlot with { Sew = v }), Check("Líneas de dentro", piecePlot.Internals, v => piecePlot = piecePlot with { Internals = v }),
            Check("Hilo", piecePlot.Grain, v => piecePlot = piecePlot with { Grain = v }), Check("Piquetes", piecePlot.Notches, v => piecePlot = piecePlot with { Notches = v }),
            Check("Taladros", piecePlot.Drills, v => piecePlot = piecePlot with { Drills = v }), Check("Mis textos", piecePlot.Notes, v => piecePlot = piecePlot with { Notes = v }, "Los textos que has puesto tú en las piezas"),
            Check("Nombres de los puntos", piecePlot.PointNames, v => piecePlot = piecePlot with { PointNames = v }), Check("Reglas de escalado", piecePlot.RuleNumbers, v => piecePlot = piecePlot with { RuleNumbers = v }, "El número de la regla de cada punto: R1, R2…")));

        CheckBox Data(string text, PlotData what, string? tip = null) =>
            Check(text, piecePlot.Data.HasFlag(what), v => piecePlot = piecePlot with { Data = v ? piecePlot.Data | what : piecePlot.Data & ~what }, tip);
        var at = Pick([("En el centro", PlotTextAt.Center), ("Junto al hilo", PlotTextAt.Grain)], piecePlot.TextAt, v => piecePlot = piecePlot with { TextAt = v });
        var write = Section("Qué se escribe en cada pieza", Two(
            Data("Nombre", PlotData.Name), Data("Talla", PlotData.Size), Data("Cuántas y tejido", PlotData.Cut), Data("Modelo", PlotData.Reference, "Referencia y descripción del modelo"),
            Data("Categoría", PlotData.Category, "Categoría y descripción de la pieza"), Data("Área y contorno", PlotData.Measures), Data("Fecha", PlotData.Date)), DialogParts.Field("Dónde", at));
        ((FrameworkElement)write.Children[^1]).Margin = new Thickness(0, 6, 0, 0);
        return new StackPanel { Children = { PaperSection(width: true), sizesPart, PiecesSection(), place, draw, write } };
    }

    private StackPanel Scale(double x, double y, Action<double> setX, Action<double> setY)
    {
        var part = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        part.Children.Add(Pair("Tamaño a lo largo (%)", Typed(x.ToString("0.###", Es), t => ReadPct(t, setX)), "Tamaño a lo alto (%)", Typed(y.ToString("0.###", Es), t => ReadPct(t, setY))));
        return part;
    }

    private StackPanel PiecesSection()
    {
        var list = new StackPanel();
        foreach (var piece in doc.PiecesOnTable)
        {
            var box = Check(piece.Name, true, _ => { });
            pieces.Add((box, piece.Id));
            list.Children.Add(box);
        }
        void All(bool on)
        {
            foreach (var (box, _) in pieces) box.IsChecked = on;
        }
        Button Link(string text, bool on)
        {
            var b = new Button { Content = new TextBlock { Text = text, FontSize = 12, Foreground = Res("AccentTextBrush") }, Style = (Style)Application.Current.FindResource("PanelRowButton"), Focusable = true };
            b.Click += (_, _) => All(on);
            return b;
        }
        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var link in new[] { Link("Ninguna", false), Link("Todas", true) })
        {
            DockPanel.SetDock(link, Dock.Right);
            row.Children.Add(link);
        }
        piecesCount.VerticalAlignment = VerticalAlignment.Center;
        piecesCount.Margin = new Thickness(0);
        row.Children.Add(piecesCount);
        return Section("Piezas", row, new Border
        {
            BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Child = new ScrollViewer { MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(10, 6, 6, 4), Child = list } },
        });
    }

    private StackPanel MarkerOptions()
    {
        var frame = Pick([("Todo alrededor", PlotFrame.All), ("Solo el de abajo", PlotFrame.Bottom), ("Ninguno", PlotFrame.None)], markerPlot.Frame, v => markerPlot = markerPlot with { Frame = v });
        var at = Pick([("En el centro", PlotTextAt.Center), ("Junto al hilo", PlotTextAt.Grain)], markerPlot.TextAt, v => markerPlot = markerPlot with { TextAt = v });
        return new StackPanel
        {
            Children =
            {
                PaperSection(width: false),
                Section("Qué se dibuja", Two(
                    Check("Piquetes", markerPlot.Notches, v => markerPlot = markerPlot with { Notches = v }), Check("Taladros", markerPlot.Drills, v => markerPlot = markerPlot with { Drills = v }),
                    Check("Hilo", markerPlot.Grain, v => markerPlot = markerPlot with { Grain = v }), Check("Líneas de dentro", markerPlot.Internals, v => markerPlot = markerPlot with { Internals = v }),
                    Check("Costura", markerPlot.Sew, v => markerPlot = markerPlot with { Sew = v })), DialogParts.Field("Borde de la tela", frame)),
                Section("Qué se escribe", DialogParts.Field("Nombre y talla de cada pieza", at),
                    Check("Datos al pie", markerPlot.Info, v => markerPlot = markerPlot with { Info = v }, "Código, orden, modelo, tallas y cantidades, ancho, largo, aprovechamiento y fecha")),
                Section("Tamaño", Scale(markerPlot.ScaleXPct, markerPlot.ScaleYPct, v => markerPlot = markerPlot with { ScaleXPct = v }, v => markerPlot = markerPlot with { ScaleYPct = v })),
            },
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
        row.Children.Add(new TextBlock { Text = "Rueda: acercar. Arrastrar: mover. Doble clic: verlo entero.", FontSize = 12, Foreground = Res("MutedTextBrush"), VerticalAlignment = VerticalAlignment.Center });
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
        if (chosenPart is not null) chosenPart.Visibility = piecePlot.Sizes == PlotSizes.Chosen ? Visibility.Visible : Visibility.Collapsed;
        plt.Visibility = Sheets ? Visibility.Collapsed : Visibility.Visible;
        (print.IsDefault, plt.IsDefault) = (Sheets, !Sheets);
        if (Sheets && Application.Current.TryFindResource("AccentButtonStyle") is Style accent) print.Style = accent;
        else print.ClearValue(StyleProperty);
        print.FontWeight = Sheets ? FontWeights.SemiBold : FontWeights.Normal;
        print.Content = Sheets ? "Imprimir…" : "Imprimir en Windows…";
        print.ToolTip = Sheets ? null : "Para un plotter instalado como impresora, o para guardar en PDF";
        var on = pieces.Count(p => p.Box.IsChecked == true);
        piecesCount.Text = on == pieces.Count ? $"Las {on}" : $"{on} de {pieces.Count}";
        foreach (var read in readers)
            if (read() is { } wrong)
            {
                Cannot(wrong);
                return;
            }
        try
        {
            var (made, names, width, warnings) = Make(paper.Page);
            sheet = made;
            tiles = Sheets ? PrintTiles.For(sheet, paper.Page) : [];
            Note(message, "");
            Describe(names.Count);
            warning.Text = string.Join(" ", warnings);
            warning.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            preview.Show(sheet, width, tiles, names);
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

    /// <summary>Lo que sale con los ajustes de ahora, con el nombre de cada dibujo y su sitio para señalarlo de lejos en la vista previa.</summary>
    private (PlotSheet Sheet, IReadOnlyList<PlotName> Names, double? PaperMm, IReadOnlyList<string> Warnings) Make(PaperPage page)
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
                var shape = MarkerGeometry.PlacedShape(doc, p);
                var center = Polygon.Centroid(shape);
                return new PlotName($"{doc.FindPiece(p.Instance.PieceId)!.Name} {doc.Sizes.Names[p.Instance.SizeIndex]}", new Vec2(center.X * sx, center.Y * sy), (shape.Max(v => v.X) - shape.Min(v => v.X)) * sx);
            }).ToArray();
            return (made, placed, null, warnings);
        }
        var only = pieces.Where(p => p.Box.IsChecked == true).Select(p => p.PieceId).ToHashSet();
        var r = Sheets ? PiecePlotting.BuildForSheets(doc, piecePlot, DateTime.Now, page, only, stacks) : PiecePlotting.Build(doc, piecePlot, DateTime.Now, only, stacks);
        var names = r.Items.Select(i => new PlotName($"{i.Name} {string.Join(", ", new[] { i.Sizes[0], i.Sizes[^1] }.Distinct().Select(k => doc.Sizes.Names[k])).Replace(", ", "–")}", (i.Min + i.Max) * 0.5, i.Max.X - i.Min.X)).ToArray();
        return (r.Sheet, names, r.PaperMm, r.Warnings);
    }

    private bool RealSize => marker ? markerPlot.IsRealSize : piecePlot.IsRealSize;

    private void Describe(int items)
    {
        var (min, max) = sheet.Bounds;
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
