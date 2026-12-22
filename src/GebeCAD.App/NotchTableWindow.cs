using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>
/// Tabla de piquetes (0.29): qué forma y qué medidas tiene cada número, con su dibujo. Las medidas que la forma no usa
/// salen apagadas. Se añaden al final y solo se quita el último, para que los demás no cambien de número.
/// </summary>
internal sealed class NotchTableWindow : Window
{
    private const double PreviewSize = 40;

    private readonly List<NotchType> types;
    private readonly StackPanel rows = new();
    private readonly List<TextBox[]> boxes = [];
    private readonly TextBlock message = DialogParts.Message();
    private readonly CheckBox forNew = new() { Content = "Usarla también en los proyectos nuevos", Margin = new Thickness(0, 0, 0, 12) };

    public NotchTableWindow(IReadOnlyList<NotchType> current)
    {
        types = [.. current];
        DialogParts.Setup(this, "Tabla de piquetes", 730);
        Foreground = DialogParts.Res("TextBrush");
        var card = new StackPanel();
        card.Children.Add(Row(DialogParts.Caption("Nº"), DialogParts.Caption("Forma"), DialogParts.Caption($"Ancho en el borde ({Units.Symbol})"),
            DialogParts.Caption($"Ancho por dentro ({Units.Symbol})"), DialogParts.Caption($"Profundidad ({Units.Symbol})"), DialogParts.Caption("")));
        card.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        card.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0),
            Children = { DialogParts.Btn("+  Añadir piquete", AddRow, "Añade un número más al final"), DialogParts.Btn("Quitar el último", RemoveLast), DialogParts.Btn("Los de serie", Reset, "Vuelve a las 7 formas de serie") },
        });
        var cancel = DialogParts.Btn("Cancelar", () => DialogResult = false);
        cancel.IsCancel = true;
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16, 20, 16),
            Children =
            {
                DialogParts.Heading("Tabla de piquetes"),
                DialogParts.Caption("Al poner un piquete se elige su número. Profundidad negativa: sale hacia fuera de la pieza. Cambiar una fila cambia todos los piquetes de ese número."),
                new Border { Height = 8 }, DialogParts.Card(card), forNew, message,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, DialogParts.PrimaryBtn("Aceptar", Accept) } },
            },
        };
        Rebuild();
    }

    public IReadOnlyList<NotchType> Types => types;

    public bool UseForNew => forNew.IsChecked == true;

    private static Grid Row(params UIElement[] cells)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        double[] widths = [32, 240, 104, 104, 104, 52];
        for (var i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]) });
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    private void Rebuild()
    {
        rows.Children.Clear();
        boxes.Clear();
        for (var i = 0; i < types.Count; i++)
        {
            var index = i;
            var t = types[i];
            var number = new TextBlock { Text = $"{i + 1}", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
            var shape = new ComboBox { ItemsSource = Enum.GetValues<NotchShape>().Select(NotchType.NameOf).ToArray(), SelectedIndex = (int)t.Shape, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            shape.SelectionChanged += (_, _) =>
            {
                Read();
                var now = types[index] with { Shape = (NotchShape)shape.SelectedIndex };
                // Una medida que antes no hacía falta empieza con un valor normal.
                if (NotchType.UsesEdge(now.Shape) && now.EdgeMm <= 0) now = now with { EdgeMm = 5 };
                if (NotchType.UsesInside(now.Shape) && now.InsideMm <= 0) now = now with { InsideMm = 5 };
                types[index] = now;
                Rebuild();
            };
            var preview = new Border { Width = PreviewSize, Height = PreviewSize, Child = new NotchPreview(t) };
            TextBox Cell(double mm, bool used)
            {
                var box = new TextBox { Text = used ? Units.Format(mm) : "", IsEnabled = used, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(6, 3, 6, 3), VerticalAlignment = VerticalAlignment.Center };
                box.TextChanged += (_, _) =>
                {
                    Read();
                    preview.Child = new NotchPreview(types[index]);
                };
                return box;
            }
            TextBox[] cells = [Cell(t.EdgeMm, NotchType.UsesEdge(t.Shape)), Cell(t.InsideMm, NotchType.UsesInside(t.Shape)), Cell(t.DepthMm, true)];
            boxes.Add(cells);
            rows.Children.Add(Row(number, shape, cells[0], cells[1], cells[2], preview));
        }
    }

    /// <summary>Pasa lo escrito a la tabla. Lo que no es un número queda como NaN y no deja aceptar.</summary>
    private void Read()
    {
        for (var i = 0; i < boxes.Count; i++)
        {
            double Value(int k, double before) => !boxes[i][k].IsEnabled ? before : Units.TryParse(boxes[i][k].Text, out var mm) ? mm : double.NaN;
            types[i] = types[i] with { EdgeMm = Value(0, types[i].EdgeMm), InsideMm = Value(1, types[i].InsideMm), DepthMm = Value(2, types[i].DepthMm) };
        }
    }

    internal void AddRow()
    {
        Read();
        if (types.Count >= NotchType.MaxTypes) DialogParts.Note(message, $"Como máximo {NotchType.MaxTypes} piquetes.", error: true);
        else types.Add(NotchType.Default[0]);
        Rebuild();
    }

    private void RemoveLast()
    {
        Read();
        if (types.Count > 1) types.RemoveAt(types.Count - 1);
        Rebuild();
    }

    private void Reset()
    {
        types.Clear();
        types.AddRange(NotchType.Default);
        Rebuild();
    }

    private void Accept()
    {
        Read();
        if (NotchType.Validate(types) is { } error)
        {
            DialogParts.Note(message, error, error: true);
            return;
        }
        DialogResult = true;
    }

    /// <summary>Dibujo del piquete en un trozo de borde, a escala fija.</summary>
    private sealed class NotchPreview(NotchType type) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            if (NotchType.Validate([type]) is not null) return;
            // Un rectángulo grande con el piquete en medio de su lado de abajo: la misma geometría y del mismo lado que en la pieza.
            var doc = new PatternDocument();
            var stack = new UndoStack(doc);
            var rect = Construct.Rectangle(new Vec2(-100, 0), 200, 200);
            stack.Execute(rect);
            var piece = new CreatePieceCommand(rect.CreatedLineIds, seamMm: 0);
            stack.Execute(new SetNotchTypesCommand([type]));
            stack.Execute(piece);
            var bottom = doc.Lines.First(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y) < 1e-9)).Id;
            stack.Execute(new AddNotchCommand(piece.CreatedId, bottom, 100));
            var owner = doc.Pieces[0];
            var biggest = Math.Max(Math.Max(type.EdgeMm, type.InsideMm), Math.Abs(type.DepthMm));
            var scale = PreviewSize * 0.62 / biggest;
            var baseY = type.DepthMm > 0 ? PreviewSize * 0.8 : PreviewSize * 0.2;
            Point At(Vec2 p) => new(PreviewSize / 2 + p.X * scale, baseY - p.Y * scale);
            var edge = new Pen(DialogParts.Res("MutedTextBrush"), 1);
            var ink = new Pen(DialogParts.Res("AccentBrush"), 1.6);
            dc.DrawLine(edge, new Point(0, baseY), new Point(PreviewSize, baseY));
            foreach (var line in doc.NotchLines(owner, owner.Notches[0]))
                for (var i = 1; i < line.Count; i++) dc.DrawLine(ink, At(line[i - 1]), At(line[i]));
        }
    }
}
