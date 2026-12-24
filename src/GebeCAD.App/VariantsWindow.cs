using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;
using Shape = System.Windows.Shapes;

namespace GebeCAD.App;

/// <summary>
/// Variantes del modelo (0.52): la misma prenda con otras piezas o con alguna de otra tela. Una columna por variante, con la prenda dibujada como queda, y una
/// fila por pieza: se enciende o se apaga en cada una.
/// </summary>
internal sealed class VariantsWindow : Window
{
    private const double PieceWidth = 236, ColumnWidth = 176;
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Una variante como está ahora en la ventana.</summary>
    private sealed class Column(int number, string name, IReadOnlyDictionary<int, PieceCut?> changes)
    {
        public int Number { get; } = number;
        public string Name { get; set; } = name;
        public Dictionary<int, PieceCut?> Changes { get; } = changes.ToDictionary(c => c.Key, c => c.Value);
        // Se hacen otra vez con cada tabla: no pueden estar en dos sitios.
        public GarmentPicture Picture { get; set; } = new();
        public TextBlock Count { get; set; } = new();
        public GarmentVariant Made => new(Number, Name.Trim(), Changes);
    }

    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly List<Column> columns = [];
    private readonly PieceEntity[] pieces;
    private readonly Dictionary<int, Vec2[]> outlines;
    private readonly Grid table = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(24, 18, 18, 10) };
    private readonly TextBlock message = Message();
    private readonly Button save;

    public VariantsWindow(Func<PatternDocument> document, Func<ICommand, string?> run)
    {
        (this.document, this.run) = (document, run);
        var doc = document();
        pieces = [.. doc.PiecesOnTable];
        outlines = PiecesPicture.Shapes(doc).ToDictionary(s => s.Id, s => s.Outline);
        foreach (var v in doc.Model.Variants) columns.Add(new Column(v.Number, v.Name, v.Changes));
        if (columns.Count == 0) columns.Add(new Column(0, "Normal", new Dictionary<int, PieceCut?>()));
        Setup(this, "Variantes de la prenda", 960);
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        (MinWidth, MinHeight) = (640, 440);
        Height = Math.Min(Math.Max(480, 372 + 48 * pieces.Length), Math.Min(820, SystemParameters.WorkArea.Height - 40));
        FontSize = 13;
        Foreground = Res("TextBrush");
        save = PrimaryBtn("Guardar", () => Save(), "Se puede deshacer");

        var top = new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(24, 14, 24, 14),
            Child = new TextBlock { Text = "La misma prenda con otras piezas, o con alguna de otra tela, sin hacer otro patrón. En la orden y en la marcada pides cuántas quieres de cada una.", TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedTextBrush") },
        };
        DockPanel.SetDock(top, Dock.Top);
        var close = Btn("Cerrar", Close);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { save, close } };
        DockPanel.SetDock(right, Dock.Right);
        message.Margin = new Thickness(0, 0, 14, 0);
        message.VerticalAlignment = VerticalAlignment.Center;
        var foot = new Border { Background = Res("CardBrush"), BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 10, 20, 12), Child = new DockPanel { Children = { right, message } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        Content = new DockPanel { Children = { top, foot, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = table } } };
        Build();
        save.IsEnabled = false;
    }

    internal string Says => message.Text;
    internal int Columns => columns.Count;

    private GarmentModel Model => document().Model;

    private PieceCut Usual(int pieceId) => Model.CutOf(pieceId) ?? new PieceCut(Costing.FabricsOf(document())[0].Name, 1, false, null);

    private void Build()
    {
        table.Children.Clear();
        table.RowDefinitions.Clear();
        table.ColumnDefinitions.Clear();
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PieceWidth) });
        foreach (var _ in columns) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColumnWidth) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        void Put(UIElement e, int row, int column, int span = 1)
        {
            while (table.RowDefinitions.Count <= row) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            Grid.SetColumnSpan(e, span);
            table.Children.Add(e);
        }
        Put(new TextBlock { Text = "Qué piezas lleva cada una", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap }, 0, 0);
        for (var c = 0; c < columns.Count; c++) Put(Head(columns[c]), 0, c + 1);
        Put(AddCard(), 0, columns.Count + 1);
        for (var r = 0; r < pieces.Length; r++)
        {
            // Una raya fina entre filas, para seguir la pieza hasta su columna.
            Put(new Border { BorderBrush = Res("CardBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 0), IsHitTestVisible = false }, r + 1, 0, columns.Count + 1);
            Put(PieceName(pieces[r]), r + 1, 0);
            for (var c = 0; c < columns.Count; c++) Put(Cell(columns[c], pieces[r]), r + 1, c + 1);
        }
        foreach (var c in columns) Draw(c);
    }

    private static Brush BrushOf(Column c, double alpha = 1) => ModelColors.Brush(MarkerBook.LineOfVariant(c.Number), alpha);

    /// <summary>Arriba de cada columna: la prenda como queda, su nombre y cuántas piezas lleva.</summary>
    private Border Head(Column c)
    {
        var name = Box(c.Name);
        (name.TextAlignment, name.FontWeight, name.MaxLength) = (TextAlignment.Center, FontWeights.SemiBold, GarmentVariant.MaxNameLength);
        AutomationProperties.SetName(name, "Nombre de la variante");
        name.GotKeyboardFocus += (_, _) => name.SelectAll();
        name.TextChanged += (_, _) =>
        {
            c.Name = name.Text;
            Changed();
        };
        c.Picture = new GarmentPicture { Height = 84 };
        c.Count = new TextBlock { FontSize = 12, Foreground = Res("MutedTextBrush"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
        var content = new StackPanel { Children = { c.Picture, new Border { Height = 8 }, name, c.Count } };
        var grid = new Grid { Children = { content } };
        if (c.Number != 0)
        {
            var remove = new Button { Style = (Style)FindResource("PanelRowButton"), Focusable = true, Content = "✕", FontSize = 11, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, -4, -4, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Foreground = Res("MutedTextBrush"), ToolTip = $"Quitar «{c.Name}»" };
            AutomationProperties.SetName(remove, $"Quitar {c.Name}");
            remove.Click += (_, _) => RemoveColumn(c);
            grid.Children.Add(remove);
        }
        // Se separa del dibujo de la anterior y lleva en el canto el color con el que sale en la marcada.
        return new Border { Background = Res("CardBrush"), BorderBrush = BrushOf(c), BorderThickness = new Thickness(0, 4, 0, 0), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 10, 10, 9), Margin = new Thickness(0, 0, 10, 12), Child = grid };
    }

    private Button AddCard()
    {
        var add = new Button
        {
            Style = (Style)FindResource("PanelRowButton"), Focusable = true, Width = 132, Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 12), VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = "Otra variante, igual que la última: luego enciende o apaga sus piezas",
            Content = new Grid
            {
                MinHeight = 150,
                Children =
                {
                    new Shape.Rectangle { RadiusX = 6, RadiusY = 6, Stroke = Res("AccentBrush"), StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 4, 3 } },
                    new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = "+", FontSize = 26, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center }, new TextBlock { Text = "Añadir variante", FontWeight = FontWeights.SemiBold, Foreground = Res("AccentTextBrush"), HorizontalAlignment = HorizontalAlignment.Center } } },
                },
            },
        };
        AutomationProperties.SetName(add, "Añadir variante");
        add.Click += (_, _) => AddColumn();
        return add;
    }

    private DockPanel PieceName(PieceEntity piece)
    {
        var picture = new GarmentPicture { Width = 46, Height = 36, Margin = new Thickness(0, 5, 10, 5) };
        if (outlines.TryGetValue(piece.Id, out var outline)) picture.Show([outline], Res("SegmentBackBrush"), Res("IconBrush"));
        DockPanel.SetDock(picture, Dock.Left);
        return new DockPanel { Children = { picture, new TextBlock { Text = piece.Name, ToolTip = piece.Name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 12, 0) } } };
    }

    private static string Words(PieceCut cut) => $"×{cut.Quantity.ToString(Es)} en {cut.Fabric}";

    /// <summary>Una pieza en una variante: encendida, la lleva; en los puntos, con qué tela y cuántas si no van como en el modelo.</summary>
    private Grid Cell(Column c, PieceEntity piece)
    {
        var (id, own) = (piece.Id, c.Changes.TryGetValue(piece.Id, out var change));
        var on = !own || change is not null;
        var text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5 };
        var chip = new ToggleButton { Style = (Style)FindResource("PlotChip"), IsChecked = on, Content = text, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 7, 0, 7), VerticalAlignment = VerticalAlignment.Center };
        void Say()
        {
            var now = c.Changes.TryGetValue(id, out var x) ? x : Usual(id);
            text.Text = now is null ? "No la lleva" : Words(now);
            // Lo que no va como en el modelo se ve a la primera.
            text.FontWeight = c.Changes.TryGetValue(id, out x) && x is not null ? FontWeights.SemiBold : FontWeights.Normal;
            chip.ToolTip = now is null ? $"{c.Name} no lleva {piece.Name}" : $"{c.Name} lleva {piece.Name}: {Words(now)}{(now.Pairs ? ", en par: izquierda y derecha" : "")}";
            AutomationProperties.SetName(chip, $"{piece.Name} en {c.Name}");
        }
        Say();
        void Set(PieceCut? cut)
        {
            if (cut is not null && cut == Usual(id)) c.Changes.Remove(id);
            else c.Changes[id] = cut;
            Say();
            Draw(c);
            Changed();
        }
        chip.Checked += (_, _) => Set(Usual(id));
        chip.Unchecked += (_, _) => Set(null);
        var more = new Button { Style = (Style)FindResource("PanelRowButton"), Focusable = true, Content = "⋯", FontWeight = FontWeights.Bold, Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(2, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedTextBrush"), ToolTip = "Con otra tela, o cuántas se cortan", Visibility = Model.Fabrics.Count > 0 ? Visibility.Visible : Visibility.Hidden };
        AutomationProperties.SetName(more, $"Cómo se corta {piece.Name} en {c.Name}");
        more.Click += (_, _) =>
        {
            var now = (c.Changes.TryGetValue(id, out var x) ? x : null) ?? Usual(id);
            var menu = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom };
            void Entry(string words, PieceCut cut)
            {
                var entry = new MenuItem { Header = words, IsChecked = chip.IsChecked == true && cut == now };
                entry.Click += (_, _) =>
                {
                    chip.IsChecked = true;
                    Set(cut);
                };
                menu.Items.Add(entry);
            }
            foreach (var f in Model.Fabrics) Entry("En " + f.Name, now with { Fabric = f.Name });
            menu.Items.Add(new Separator());
            foreach (var (n, pairs) in new[] { (1, false), (2, true), (2, false), (4, true) }) Entry($"Cortar {n}{(pairs ? n == 2 ? " (par)" : " (pares)" : "")}", now with { Quantity = n, Pairs = pairs });
            if (now != Usual(id))
            {
                menu.Items.Add(new Separator());
                Entry("Como en el modelo: " + Words(Usual(id)), Usual(id));
            }
            menu.IsOpen = true;
        };
        var cell = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } }, Children = { chip, more } };
        chip.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(more, 1);
        return cell;
    }

    /// <summary>La prenda como queda, con las piezas que lleva.</summary>
    private void Draw(Column c)
    {
        var worn = pieces.Where(p => c.Made.Carries(p.Id)).ToArray();
        c.Picture.Show([.. worn.Where(p => outlines.ContainsKey(p.Id)).Select(p => outlines[p.Id])], BrushOf(c, 0.2), BrushOf(c));
        var cut = worn.Sum(p => (c.Changes.TryGetValue(p.Id, out var x) ? x : Usual(p.Id))?.Quantity ?? 0);
        c.Count.Text = worn.Length == 0 ? "ninguna pieza" : $"{cut} {(cut == 1 ? "pieza" : "piezas")} en cada prenda";
    }

    private void Changed()
    {
        save.IsEnabled = true;
        Note(message, "");
    }

    /// <summary>Otra variante, igual que la última.</summary>
    internal void AddColumn(string? name = null)
    {
        var number = columns.Max(c => c.Number) + 1;
        columns.Add(new Column(number, name ?? $"Variante {columns.Count + 1}", columns[^1].Changes));
        Build();
        Changed();
    }

    private void RemoveColumn(Column c)
    {
        columns.Remove(c);
        Build();
        Changed();
    }

    /// <summary>Enciende o apaga una pieza en una columna, o la corta de otra manera (prueba de humo).</summary>
    internal void Set(int column, int pieceId, bool on, PieceCut? cut = null)
    {
        if (on && (cut is null || cut == Usual(pieceId))) columns[column].Changes.Remove(pieceId);
        else columns[column].Changes[pieceId] = on ? cut : null;
        Build();
        Changed();
    }

    internal void Call(int column, string name)
    {
        columns[column].Name = name;
        Build();
        Changed();
    }

    internal bool Save()
    {
        // Con una sola, y sin nada cambiado, no hay variantes.
        IReadOnlyList<GarmentVariant> made = columns.Count == 1 && columns[0].Changes.Count == 0 ? [] : [.. columns.Select(c => c.Made)];
        if (run(new SetModelCommand(Model with { Variants = made })) is { } error)
        {
            Note(message, error, error: true);
            return false;
        }
        save.IsEnabled = false;
        Note(message, made.Count > 1 ? "Guardadas. Ya las puedes pedir en la orden y en la marcada." : "Guardado.");
        return true;
    }
}
