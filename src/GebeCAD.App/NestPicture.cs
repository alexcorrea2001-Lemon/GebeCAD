using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using GebeCAD.App.Drawing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App;

/// <summary>Una pieza con todas sus tallas superpuestas (0.46), con los mismos colores que en el dibujo. La base, gruesa y rellena.</summary>
internal sealed class NestPicture : FrameworkElement
{
    /// <summary>Lo que se ve de una talla: su contorno de corte, sus líneas de dentro y sus taladros.</summary>
    internal sealed record Layer(IReadOnlyList<Vec2> Outline, IReadOnlyList<IReadOnlyList<Vec2>> Inner, IReadOnlyList<Vec2> Drills);

    private IReadOnlyList<Layer> layers = [];
    private int baseIndex;
    private Vec2? still;

    /// <summary>Sitio que se deja alrededor del dibujo.</summary>
    public double Air { get; init; } = 14;

    /// <summary>Talla que se resalta (al pasar por su columna), o -1.</summary>
    public int Highlighted
    {
        get => highlighted;
        set
        {
            if (highlighted == value) return;
            highlighted = value;
            InvalidateVisual();
        }
    }

    private int highlighted = -1;

    /// <param name="fixedPoint">Punto que no se mueve en ninguna talla: se marca con una diana.</param>
    public void Show(IReadOnlyList<Layer> sizes, int baseSize, Vec2? fixedPoint = null)
    {
        (layers, baseIndex, still) = (sizes, baseSize, fixedPoint);
        InvalidateVisual();
    }

    /// <summary>Las tallas de una pieza del documento. Donde una talla no se puede dibujar, su costura.</summary>
    public static Layer[] Of(PatternDocument doc, int pieceId) => [.. Enumerable.Range(0, doc.Sizes.Count).Select(k =>
    {
        var sized = doc.ForSize(k).Whole;
        var piece = sized.FindPiece(pieceId)!;
        IReadOnlyList<Vec2> outline;
        try
        {
            outline = sized.PieceCutLine(piece);
        }
        catch (ArgumentException)
        {
            outline = sized.PieceSewLine(piece);
        }
        return new Layer(outline, [.. piece.Internals.Select(i => sized.FindLine(i.LineId)).OfType<LineEntity>().Select(sized.LinePolyline)], [.. piece.Drills.Select(d => d.Position)]);
    })];

    /// <summary>Solo la talla base (para las piezas sueltas).</summary>
    public static Layer[] OnlyBase(PatternDocument document, int pieceId) => document.Whole is var doc &&
        doc.FindPiece(pieceId) is { } piece ? [new Layer(doc.PieceSewLine(piece), [.. piece.Internals.Select(i => doc.FindLine(i.LineId)).OfType<LineEntity>().Select(doc.LinePolyline)], [])] : [];

    protected override void OnRender(DrawingContext dc)
    {
        var all = layers.SelectMany(l => l.Outline).ToArray();
        if (all.Length == 0 || ActualWidth < 2 * Air + 10 || ActualHeight < 2 * Air + 10) return;
        var (min, max) = (new Vec2(all.Min(p => p.X), all.Min(p => p.Y)), new Vec2(all.Max(p => p.X), all.Max(p => p.Y)));
        var k = Math.Min((ActualWidth - 2 * Air) / Math.Max(max.X - min.X, 1), (ActualHeight - 2 * Air) / Math.Max(max.Y - min.Y, 1));
        var (left, bottom) = ((ActualWidth - (max.X - min.X) * k) / 2, (ActualHeight + (max.Y - min.Y) * k) / 2);
        Point At(Vec2 v) => new(left + (v.X - min.X) * k, bottom - (v.Y - min.Y) * k);
        void Path(IReadOnlyList<Vec2> shape, bool closed, Pen pen, Brush? fill)
        {
            if (shape.Count < 2) return;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(At(shape[0]), fill is not null, closed);
                ctx.PolyLineTo([.. shape.Skip(1).Select(At)], true, false);
            }
            g.Freeze();
            dc.DrawGeometry(fill, pen, g);
        }
        void Draw(int size, Brush brush, double width, Brush? fill)
        {
            var pen = new Pen(brush, width) { LineJoin = PenLineJoin.Round };
            var thin = new Pen(brush, Math.Max(0.8, width * 0.6));
            Path(layers[size].Outline, true, pen, fill);
            foreach (var line in layers[size].Inner) Path(line, false, thin, null);
            foreach (var d in layers[size].Drills)
            {
                var c = At(d);
                dc.DrawLine(thin, new Point(c.X - 3.5, c.Y), new Point(c.X + 3.5, c.Y));
                dc.DrawLine(thin, new Point(c.X, c.Y - 3.5), new Point(c.X, c.Y + 3.5));
            }
        }
        // La base, debajo; las demás, encima, para que no las tape el relleno.
        if (baseIndex < layers.Count) Draw(baseIndex, Res("TextBrush"), 1.8, Res("SegmentBackBrush"));
        for (var size = 0; size < layers.Count; size++)
            if (size != baseIndex) Draw(size, DrawingSurface.SizeBrush(size, baseIndex), size == Highlighted ? 2.4 : 1.2, null);
        if (still is { } s)
        {
            var c = At(s);
            var accent = Res("AccentBrush");
            dc.DrawEllipse(Res("CardBrush"), new Pen(accent, 2), c, 6, 6);
            dc.DrawEllipse(accent, null, c, 2.2, 2.2);
        }
    }

    /// <summary>Cuadradito del color de una talla, para rótulos y leyendas.</summary>
    public static Rectangle Swatch(int size, int baseSize) => new()
    {
        Width = 11, Height = 11, RadiusX = 3, RadiusY = 3, VerticalAlignment = VerticalAlignment.Center,
        Fill = size == baseSize ? Res("TextBrush") : DrawingSurface.SizeBrush(size, baseSize),
    };

    /// <summary>Leyenda: cada talla con su color, la base en negrita.</summary>
    public static WrapPanel Legend(SizeTable sizes)
    {
        var panel = new WrapPanel();
        for (var k = 0; k < sizes.Count; k++)
            panel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 4),
                Children =
                {
                    Swatch(k, sizes.BaseIndex),
                    new TextBlock { Text = k == sizes.BaseIndex ? $"{sizes.Names[k]} base" : sizes.Names[k], Margin = new Thickness(6, 0, 0, 0), FontSize = 12.5, FontWeight = k == sizes.BaseIndex ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Res("TextBrush") },
                },
            });
        return panel;
    }
}

/// <summary>Los nueve sitios de una pieza (esquinas, medios y centro) para elegir cuál no se mueve (0.46).</summary>
internal sealed class AnchorPicker : Grid
{
    private readonly List<(ToggleButton Button, Vec2 At)> spots = [];

    private static readonly string[] Names =
        ["Arriba a la izquierda", "Arriba, en medio", "Arriba a la derecha", "A la izquierda, en medio", "El centro", "A la derecha, en medio", "Abajo a la izquierda", "Abajo, en medio", "Abajo a la derecha"];

    public AnchorPicker(Vec2 start, Action changed)
    {
        (Width, Height) = (132, 104);
        HorizontalAlignment = HorizontalAlignment.Left;
        var frame = new Rectangle { Stroke = Res("MutedTextBrush"), StrokeThickness = 1.2, Margin = new Thickness(20, 16, 20, 16), StrokeDashArray = [3, 2] };
        SetColumnSpan(frame, 3);
        SetRowSpan(frame, 3);
        Children.Add(frame);
        for (var i = 0; i < 3; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition());
            RowDefinitions.Add(new RowDefinition());
        }
        for (var i = 0; i < 9; i++)
        {
            var at = new Vec2(i % 3 * 0.5, 1 - i / 3 * 0.5);
            var dot = new Ellipse { Width = 8, Height = 8, Fill = Res("MutedTextBrush") };
            var button = new RadioButton { Style = (Style)Application.Current.FindResource("PlotChip"), GroupName = "ancla", Content = dot, Width = 28, Height = 28, Padding = new Thickness(0), Margin = new Thickness(0), ToolTip = Names[i], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(button, $"No se mueve: {Names[i].ToLowerInvariant()}");
            button.Checked += (_, _) =>
            {
                dot.Fill = Res("AccentBrush");
                Value = at;
                changed();
            };
            button.Unchecked += (_, _) => dot.Fill = Res("MutedTextBrush");
            SetColumn(button, i % 3);
            SetRow(button, i / 3);
            Children.Add(button);
            spots.Add((button, at));
        }
        Choose(start);
    }

    /// <summary>De 0 a 1: 0 = izquierda o abajo.</summary>
    public Vec2 Value { get; private set; }

    public void Choose(Vec2 at) => spots.MinBy(s => s.At.DistanceTo(at)).Button.IsChecked = true;
}
