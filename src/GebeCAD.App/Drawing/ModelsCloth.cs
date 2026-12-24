using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using static GebeCAD.App.DialogParts;

namespace GebeCAD.App.Drawing;

/// <summary>El color de cada modelo cuando se cortan varios juntos (0.51): el nuestro, azul; los demás, por orden.</summary>
internal static class ModelColors
{
    private static readonly Color[] colors =
    [
        Color.FromRgb(0x2E, 0x72, 0xC9), Color.FromRgb(0xD9, 0x7B, 0x2B), Color.FromRgb(0x16, 0x91, 0x7F), Color.FromRgb(0x8F, 0x5F, 0xD6), Color.FromRgb(0xC2, 0x3B, 0x6B), Color.FromRgb(0x7A, 0x8F, 0x1F),
    ];

    /// <summary>Los modelos añadidos llevan su número; las otras variantes del nuestro (0.52), desde el final de la lista para no confundirse con ellos.</summary>
    public static Color Of(int model) => model <= GuestModel.MaxCount ? colors[model % colors.Length] : colors[^(1 + (model - GuestModel.MaxCount - 2) % (colors.Length - 1))];

    public static Brush Brush(int model, double alpha = 1)
    {
        var c = Of(model);
        var b = new SolidColorBrush(Color.FromArgb((byte)(255 * alpha), c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    public static Pen Pen(int model, double thickness, bool dashed = false)
    {
        var pen = new Pen(Brush(model), thickness) { LineJoin = PenLineJoin.Round };
        if (dashed) pen.DashStyle = new DashStyle([4, 3], 0);
        pen.Freeze();
        return pen;
    }
}

/// <summary>Una pieza con el color de su modelo.</summary>
internal sealed class ModelPiecePicture(IReadOnlyList<Vec2> shape, int model) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 8 || ActualHeight < 8) return;
        dc.DrawGeometry(ModelColors.Brush(model, 0.18), ModelColors.Pen(model, 1.4), ModelsCloth.Fit(shape, new Rect(3, 3, ActualWidth - 6, ActualHeight - 6)));
    }
}

/// <summary>
/// La tela extendida, saliendo de su rollo, con las piezas de cada modelo en su color (0.51). Las que aún no se han colocado van a trazos. Al pinchar una
/// pieza se elige su modelo.
/// </summary>
internal sealed class ModelsCloth : FrameworkElement
{
    private const double RollPx = 26;
    private readonly record struct Piece(int Model, Vec2[] Shape, bool Placed);

    private Piece[] pieces = [];
    private double widthMm = 1, usedMm, lengthMm;
    private int chosen;
    private Matrix at = Matrix.Identity;

    public event Action<int>? Picked;

    public void Show(PatternDocument doc, MarkerKey fabric, int model)
    {
        var (laid, placed) = MarkerModels.AsLaid(doc, fabric);
        pieces = [.. laid.Placements.Select((p, i) => new Piece(MarkerBook.ModelOf(p.Instance), [.. MarkerGeometry.PlacedShape(doc, laid, p)], i < placed))];
        (widthMm, chosen) = (laid.LayWidthMm, model);
        usedMm = pieces.Where(p => p.Placed).SelectMany(p => p.Shape).Select(v => v.X).DefaultIfEmpty(0).Max();
        lengthMm = pieces.SelectMany(p => p.Shape).Select(v => v.X).DefaultIfEmpty(0).Max();
        InvalidateVisual();
    }

    public void Choose(int model)
    {
        chosen = model;
        InvalidateVisual();
    }

    /// <summary>Piezas que se ven de un modelo (prueba de humo).</summary>
    public int CountOf(int model) => pieces.Count(p => p.Model == model);

    /// <summary>El contorno, tan grande como quepa en ese sitio.</summary>
    internal static Geometry Fit(IReadOnlyList<Vec2> shape, Rect area)
    {
        var (min, max) = (new Vec2(shape.Min(v => v.X), shape.Min(v => v.Y)), new Vec2(shape.Max(v => v.X), shape.Max(v => v.Y)));
        var k = Math.Min(area.Width / Math.Max(max.X - min.X, 1), area.Height / Math.Max(max.Y - min.Y, 1));
        return Outline(shape, v => new Point(area.X + area.Width / 2 + (v.X - (min.X + max.X) / 2) * k, area.Y + area.Height / 2 - (v.Y - (min.Y + max.Y) / 2) * k));
    }

    internal static StreamGeometry Outline(IReadOnlyList<Vec2> shape, Func<Vec2, Point> to)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(to(shape[0]), true, true);
            ctx.PolyLineTo([.. shape.Skip(1).Select(to)], true, true);
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 120 || ActualHeight < 60) return;
        const double ruler = 24;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var room = new Size(ActualWidth - RollPx - 14, ActualHeight - ruler - 8);
        var k = Math.Min(room.Height / widthMm, room.Width / Math.Max(lengthMm, 1));
        var tall = widthMm * k;
        var top = 4 + (room.Height - tall) / 2;
        at = new Matrix(k, 0, 0, -k, 1, top + tall);
        Point To(Vec2 v) => at.Transform(new Point(v.X, v.Y));
        var end = ActualWidth - RollPx;

        // La tela, entre sus dos orillos, y el rollo del que sale.
        dc.DrawRectangle(Res("InspectorBackBrush"), null, new Rect(1, top, end - 1, tall));
        var edge = new Pen(Res("MutedTextBrush"), 1.4);
        dc.DrawLine(edge, new Point(1, top), new Point(end, top));
        dc.DrawLine(edge, new Point(1, top + tall), new Point(end, top + tall));
        dc.DrawLine(new Pen(Res("MutedTextBrush"), 1), new Point(1, top), new Point(1, top + tall));
        dc.DrawRoundedRectangle(Res("SegmentBackBrush"), new Pen(Res("MutedTextBrush"), 1.2), new Rect(end - 4, top - 4, RollPx + 2, tall + 8), 7, 7);
        foreach (var x in new[] { 6.0, 13 }) dc.DrawLine(new Pen(Res("CardBorderBrush"), 1.4), new Point(end + x - 1, top + 2), new Point(end + x - 1, top + tall - 2));

        // Una raya en cada metro, para ver de un vistazo cuánta tela es; con mucha tela, cada 2, 5, 10…
        var each = new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000 }.FirstOrDefault(m => m * 1000 * k >= 44, 2000);
        var (used, y) = (usedMm, top + tall + 11);
        var measured = used > 0 ? Words($"{(used / 1000).ToString("0.00", CultureInfo.GetCultureInfo("es-ES"))} m colocados", "TealBrush", FontWeights.SemiBold) : null;
        var (from, to) = (To(new Vec2(0, 0)).X, To(new Vec2(used, 0)).X);
        var metre = new Pen(Res("CardBorderBrush"), 1);
        for (var m = each; To(new Vec2(m * 1000, 0)).X < end - 16; m += each)
        {
            var x = To(new Vec2(m * 1000, 0)).X;
            dc.DrawLine(metre, new Point(x, top + 1), new Point(x, top + tall - 1));
            var label = Words($"{m} m", "MutedTextBrush", FontWeights.Normal, 11);
            if (measured is null || x - label.Width / 2 > to + measured.Width + 16) dc.DrawText(label, new Point(x - label.Width / 2, y - label.Height / 2));
        }

        // Con cientos de piezas los trazos no se distinguen y tardan en dibujarse.
        var dashes = pieces.Length <= 600;

        // Primero las de los demás modelos y encima las del elegido.
        foreach (var p in pieces.OrderBy(p => p.Model == chosen))
        {
            var on = p.Model == chosen;
            dc.DrawGeometry(ModelColors.Brush(p.Model, p.Placed ? on ? 0.5 : 0.28 : on ? 0.16 : 0.07), ModelColors.Pen(p.Model, on ? 1.8 : 1.1, dashed: dashes && !p.Placed), Outline(p.Shape, To));
        }

        // Lo que se gasta. Si aún no hay nada colocado, no se sabe.
        if (measured is null) return;
        var line = new Pen(Res("TealBrush"), 1.4);
        // Si la tela llega casi al rollo, el texto va debajo del final de la raya, que se corta antes.
        var words = Math.Min(to + 8, end - measured.Width - 4);
        dc.DrawLine(line, new Point(from, y), new Point(Math.Min(to, words - 8), y));
        dc.DrawLine(line, new Point(from, y - 4), new Point(from, y + 4));
        if (to <= words) dc.DrawLine(line, new Point(to, y - 4), new Point(to, y + 4));
        dc.DrawText(measured, new Point(words, y - measured.Height / 2));
    }

    private FormattedText Words(string text, string color, FontWeight weight, double size = 12) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal), size, Res(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private int? ModelAt(Point where)
    {
        var back = at;
        if (!back.HasInverse) return null;
        back.Invert();
        var p = back.Transform(where);
        foreach (var piece in pieces)
            if (Polygon.Contains(piece.Shape, new Vec2(p.X, p.Y))) return piece.Model;
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = ModelAt(e.GetPosition(this)) is null ? null : Cursors.Hand;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (ModelAt(e.GetPosition(this)) is { } model) Picked?.Invoke(model);
    }
}

/// <summary>Varias piezas colocadas como en el patrón, llenas de un color (0.52): una prenda, o una de sus piezas.</summary>
internal sealed class GarmentPicture : FrameworkElement
{
    private IReadOnlyList<Vec2[]> outlines = [];
    private Brush fill = Brushes.Transparent, line = Brushes.Gray;

    public void Show(IReadOnlyList<Vec2[]> shapes, Brush inside, Brush edge)
    {
        (outlines, fill, line) = ([.. shapes.Where(s => s.Length > 2)], inside, edge);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (outlines.Count == 0 || ActualWidth < 10 || ActualHeight < 10) return;
        var all = outlines.SelectMany(o => o).ToArray();
        var (min, max) = (new Vec2(all.Min(v => v.X), all.Min(v => v.Y)), new Vec2(all.Max(v => v.X), all.Max(v => v.Y)));
        var k = Math.Min((ActualWidth - 6) / Math.Max(max.X - min.X, 1), (ActualHeight - 6) / Math.Max(max.Y - min.Y, 1));
        var pen = new Pen(line, 1.2) { LineJoin = PenLineJoin.Round };
        foreach (var o in outlines) dc.DrawGeometry(fill, pen, ModelsCloth.Outline(o, v => new Point(ActualWidth / 2 + (v.X - (min.X + max.X) / 2) * k, ActualHeight / 2 - (v.Y - (min.Y + max.Y) / 2) * k)));
    }
}
