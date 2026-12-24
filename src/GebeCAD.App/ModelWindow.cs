using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using static GebeCAD.App.DialogParts;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App;

/// <summary>
/// Modelo (0.19): la ficha de la prenda. Referencia, tejidos con su ancho, y por cada pieza de qué tejido es, cuántas se
/// cortan, si van por pares y en qué tallas. Las costuras por talla se ven aquí y se ponen con «Margen» y «Solo tallas».
/// </summary>
internal sealed class ModelWindow : Window
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private const string NoFabric = "— (sin datos)";

    private readonly Func<PatternDocument> document;
    private readonly Func<ICommand, string?> run;
    private readonly TextBox reference = Box();
    private readonly TextBox description = Box();
    private readonly StackPanel fabricRows = new();
    private readonly StackPanel pieceRows = new();
    private readonly StackPanel seamRows = new();
    private readonly TextBlock message = Message();
    internal readonly List<(ComboBox Name, ComboBox Width)> Fabrics = [];
    internal readonly List<(int PieceId, ComboBox Fabric, TextBox Quantity, CheckBox Pairs, TextBox Sizes)> Pieces = [];
    private List<SeamException> seams = [];

    public ModelWindow(Func<PatternDocument> document, Func<ICommand, string?> run, Action? openVariants = null)
    {
        this.document = document;
        this.run = run;
        Setup(this, "Modelo", 640);
        var doc = Doc;
        var model = doc.Model;

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "La ficha de la prenda: de qué tejido es cada pieza, cuántas se cortan y en qué tallas. Sale sola debajo del nombre de la pieza.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Res("MutedTextBrush"),
            Margin = new Thickness(0, 0, 0, 12),
        });

        // Referencia y descripción.
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        reference.Text = model.Reference;
        description.Text = model.Description;
        var desc = Field("Descripción (p. ej. «Chaqueta forrada»)", description);
        Grid.SetColumn(desc, 1);
        head.Children.Add(Field("Referencia", reference));
        head.Children.Add(desc);
        panel.Children.Add(Card(Stack(Heading("Modelo"), head)));

        // Tejidos.
        foreach (var f in model.Fabrics) AddFabricRow(f.Name, f.WidthMm, f);
        if (model.Fabrics.Count == 0) AddFabricRow("Principal", 1500);
        var addFabric = Btn("Añadir tejido", () =>
        {
            AddFabricRow(Fabric.CommonNames.FirstOrDefault(n => Fabrics.All(r => r.Name.Text != n)) ?? "", 1500);
            RefreshFabricChoices();
        }, "Forro, entretela, contraste…");
        addFabric.HorizontalAlignment = HorizontalAlignment.Left;
        addFabric.Margin = new Thickness(0, 4, 0, 0);
        panel.Children.Add(Card(Stack(Heading("Tejidos"), ColumnHeads(("Nombre", 200), ("Ancho (cm)", 120)), fabricRows, addFabric)));

        // Piezas.
        foreach (var piece in doc.Pieces) AddPieceRow(piece, model.CutOf(piece.Id));
        var pieceCard = doc.Pieces.Count == 0
            ? Stack(Heading("Piezas"), Hint("Aún no hay piezas. Crea las piezas y vuelve aquí."))
            : Stack(Heading("Piezas"),
                ColumnHeads(("Pieza", 150), ("Tejido", 150), ("Cortar", 60), ("Par", 46), ("Tallas (vacío = todas)", 150)),
                pieceRows,
                Hint("«Par»: izquierda y derecha (una reflejada); la cantidad tiene que ser par. Tallas: p. ej. 38-42, 46."));
        panel.Children.Add(Card(pieceCard));

        // Costuras por talla.
        seams = [.. model.SeamExceptions];
        RefreshSeams();
        panel.Children.Add(Card(Stack(Heading("Costura por talla"), seamRows,
            Hint("Para añadir: herramienta «Margen», escribe el margen y en «Solo tallas» las tallas (p. ej. 44-48), y haz clic en el tramo."))));

        panel.Children.Add(message);
        var bar = new DockPanel { LastChildFill = false };
        var close = new Button { Content = "Cerrar", IsCancel = true, Padding = new Thickness(16, 5, 16, 5) };
        var save = PrimaryBtn("Guardar", () => Apply(), "Guardar el modelo (Ctrl+Z lo deshace)");
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(save, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(save);
        if (openVariants is not null)
            bar.Children.Add(Btn("Variantes…", () =>
            {
                if (Apply()) openVariants();
            }, "La misma prenda con otras piezas o con alguna de otra tela: manga larga o corta, por ejemplo"));
        panel.Children.Add(bar);
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = SystemParameters.WorkArea.Height - 80,
            Content = new Border { Padding = new Thickness(18), Child = panel },
        };
        RefreshFabricChoices();
    }

    private PatternDocument Doc => document();

    private static StackPanel Stack(params UIElement[] items)
    {
        var p = new StackPanel();
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private static StackPanel ColumnHeads(params (string Text, double Width)[] cols)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
        foreach (var (text, width) in cols) row.Children.Add(new TextBlock { Text = text, Width = width, Foreground = Res("MutedTextBrush"), FontSize = 12 });
        return row;
    }

    private void AddFabricRow(string name, double widthMm, Fabric? known = null)
    {
        var nameBox = new ComboBox { IsEditable = true, Width = 190, Margin = new Thickness(0, 0, 10, 4), Text = name };
        nameBox.Tag = known; // el precio y lo demás del costo van con el tejido, aunque se le cambie el nombre
        foreach (var n in Fabric.CommonNames) nameBox.Items.Add(n);
        nameBox.Text = name;
        var widthBox = new ComboBox { IsEditable = true, Width = 110, Margin = new Thickness(0, 0, 10, 4) };
        foreach (var w in Fabric.CommonWidthsCm) widthBox.Items.Add(w.ToString("0", Es));
        widthBox.Text = (widthMm / 10).ToString("0.##", Es);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var entry = (nameBox, widthBox);
        var remove = Btn("Quitar", () =>
        {
            Fabrics.Remove(entry);
            fabricRows.Children.Remove(row);
            RefreshFabricChoices();
        }, "Quitar este tejido");
        remove.Margin = new Thickness(0, 0, 0, 4);
        nameBox.LostKeyboardFocus += (_, _) => RefreshFabricChoices();
        nameBox.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(RefreshFabricChoices);
        row.Children.Add(nameBox);
        row.Children.Add(widthBox);
        row.Children.Add(remove);
        fabricRows.Children.Add(row);
        Fabrics.Add(entry);
    }

    private void AddPieceRow(PieceEntity piece, PieceCut? cut)
    {
        var fabric = new ComboBox { Width = 140, Margin = new Thickness(0, 0, 10, 4), Tag = cut?.Fabric ?? NoFabric };
        var qty = Box(cut?.Quantity.ToString(Es) ?? "1", 50);
        qty.Margin = new Thickness(0, 0, 10, 4);
        qty.TextAlignment = TextAlignment.Right;
        var pairs = new CheckBox { IsChecked = cut?.Pairs ?? false, Width = 46, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
        pairs.Checked += (_, _) => { if (qty.Text.Trim() == "1") qty.Text = "2"; };
        var sizes = Box(cut?.Sizes is { } s ? Cutting.SizesText(Doc.Sizes, s) : "", 150);
        sizes.Margin = new Thickness(0, 0, 0, 4);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = piece.Name, Width = 150, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = piece.Name });
        row.Children.Add(fabric);
        row.Children.Add(qty);
        row.Children.Add(pairs);
        row.Children.Add(sizes);
        pieceRows.Children.Add(row);
        Pieces.Add((piece.Id, fabric, qty, pairs, sizes));
    }

    /// <summary>Las listas de tejido de cada pieza siguen a los tejidos escritos arriba.</summary>
    private void RefreshFabricChoices()
    {
        var names = Fabrics.Select(f => f.Name.Text.Trim()).Where(n => n.Length > 0).Distinct().ToList();
        foreach (var (_, combo, _, _, _) in Pieces)
        {
            var current = combo.SelectedItem as string ?? combo.Tag as string ?? NoFabric;
            combo.Items.Clear();
            combo.Items.Add(NoFabric);
            foreach (var n in names) combo.Items.Add(n);
            combo.SelectedItem = combo.Items.Contains(current) ? current : NoFabric;
            combo.Tag = null;
        }
    }

    private void RefreshSeams()
    {
        seamRows.Children.Clear();
        if (seams.Count == 0)
        {
            seamRows.Children.Add(new TextBlock { Text = "Todas las tallas usan el margen de la pieza.", Foreground = Res("MutedTextBrush") });
            return;
        }
        var doc = Doc;
        foreach (var e in seams.ToArray())
        {
            var name = doc.FindPiece(e.PieceId)?.Name ?? "?";
            var range = e.FromSize == e.ToSize ? $"talla {e.FromSize}" : $"tallas {e.FromSize}–{e.ToSize}";
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var remove = Btn("Quitar", () =>
            {
                seams.Remove(e);
                RefreshSeams();
            });
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(new TextBlock { Text = $"{name} · tramo {e.EdgeIndex + 1} · {range} · {Units.Format(e.SeamMm)} {Units.Symbol}", VerticalAlignment = VerticalAlignment.Center });
            seamRows.Children.Add(row);
        }
    }

    /// <summary>Lee la ventana y guarda el modelo. Devuelve false (y lo explica) si algo no vale.</summary>
    internal bool Apply()
    {
        var doc = Doc;
        var fabrics = new List<Fabric>();
        foreach (var (nameBox, widthBox) in Fabrics)
        {
            var name = nameBox.Text.Trim();
            if (name.Length == 0) continue;
            if (!Units.TryParse(widthBox.Text, out var width))
            {
                Note(message, $"El ancho de «{name}» no es un número. Escribe, por ejemplo, 150", error: true);
                return false;
            }
            fabrics.Add(nameBox.Tag is Fabric known ? known with { Name = name, WidthMm = width } : new Fabric(name, width));
        }
        var cuts = new Dictionary<int, PieceCut>();
        foreach (var (pieceId, fabricBox, qtyBox, pairsBox, sizesBox) in Pieces)
        {
            if (fabricBox.SelectedItem is not string fabric || fabric == NoFabric) continue;
            var name = doc.FindPiece(pieceId)?.Name ?? "";
            if (!int.TryParse(qtyBox.Text.Trim(), NumberStyles.Integer, Es, out var qty))
            {
                Note(message, $"{name}: «Cortar» tiene que ser un número entero, por ejemplo 2.", error: true);
                return false;
            }
            var (sizes, wrong) = Cutting.ParseSizes(doc.Sizes, sizesBox.Text);
            if (wrong is not null)
            {
                Note(message, $"{name}: {wrong}", error: true);
                return false;
            }
            cuts[pieceId] = new PieceCut(fabric, qty, pairsBox.IsChecked == true, sizes);
        }
        var model = new GarmentModel(reference.Text.Trim(), description.Text.Trim(), fabrics, cuts, seams) { Expenses = doc.Model.Expenses, Variants = doc.Model.Variants };
        if (run(new SetModelCommand(model)) is { } error)
        {
            Note(message, error, error: true);
            return false;
        }
        Note(message, "Modelo guardado.");
        return true;
    }
}
