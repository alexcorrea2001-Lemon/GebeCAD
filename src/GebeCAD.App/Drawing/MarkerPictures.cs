using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.App.Drawing;

/// <summary>Una pieza de la bandeja (0.42): su dibujo con el color de su talla, tal como entra en la tela, y cuántas faltan.</summary>
internal sealed class TrayPicture(IReadOnlyList<Vec2> shape, int size, int count) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 8 || ActualHeight < 8) return;
        MarkerPicture.Draw(dc, [(shape, size)], new Rect(3, 3, ActualWidth - 6, ActualHeight - 6), 1.1);
        if (count < 2) return;
        var text = new FormattedText("×" + count.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11, DialogParts.Res("OnAccentBrush"), 1);
        var badge = new Rect(ActualWidth - text.Width - 10, 0, text.Width + 10, 17);
        dc.DrawRoundedRectangle(DialogParts.Res("AccentBrush"), null, badge, 8.5, 8.5);
        dc.DrawText(text, new Point(badge.X + 5, 1));
    }
}

/// <summary>Una marcada en pequeño: la tela con sus piezas.</summary>
internal sealed class MarkerPicture : FrameworkElement
{
    private static readonly Pen Edge = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x2B, 0x33, 0x3D)), 1));
    private readonly (IReadOnlyList<Vec2> Shape, int Size)[] pieces;
    private readonly Vec2 cloth;

    public MarkerPicture(PatternDocument doc, Marker m)
    {
        pieces = [.. MarkerGeometry.ValidPlacements(doc, m).Select(p => (MarkerGeometry.PlacedShape(doc, m, p), MarkerBook.ColorOf(p.Instance)))];
        cloth = new Vec2(Math.Max(MarkerGeometry.Length(doc, m), 1), m.LayWidthMm);
    }

    private static Pen Frozen(Pen pen)
    {
        pen.Freeze();
        return pen;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 8 || ActualHeight < 8) return;
        var k = Math.Min((ActualWidth - 2) / cloth.X, (ActualHeight - 2) / cloth.Y);
        var area = new Rect((ActualWidth - cloth.X * k) / 2, (ActualHeight - cloth.Y * k) / 2, cloth.X * k, cloth.Y * k);
        dc.DrawRectangle(Brushes.White, new Pen(DialogParts.Res("CardBorderBrush"), 1), area);
        Draw(dc, pieces, area, 0.8, cloth);
    }

    /// <summary>Dibuja las piezas encajadas en ese sitio (o a la escala de una tela que lo llena).</summary>
    internal static void Draw(DrawingContext dc, IReadOnlyList<(IReadOnlyList<Vec2> Shape, int Size)> pieces, Rect area, double thickness, Vec2? cloth = null)
    {
        if (pieces.Count == 0) return;
        var all = pieces.SelectMany(p => p.Shape).ToArray();
        var (min, max) = cloth is { } c ? (Vec2.Zero, c) : (new Vec2(all.Min(v => v.X), all.Min(v => v.Y)), new Vec2(all.Max(v => v.X), all.Max(v => v.Y)));
        var k = Math.Min(area.Width / Math.Max(max.X - min.X, 1), area.Height / Math.Max(max.Y - min.Y, 1));
        Point At(Vec2 v) => new(area.X + area.Width / 2 + (v.X - (min.X + max.X) / 2) * k, area.Y + area.Height / 2 - (v.Y - (min.Y + max.Y) / 2) * k);
        var pen = thickness == 1 ? Edge : Frozen(new Pen(Edge.Brush, thickness));
        foreach (var (shape, size) in pieces)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(At(shape[0]), true, true);
                ctx.PolyLineTo([.. shape.Skip(1).Select(At)], true, false);
            }
            g.Freeze();
            dc.DrawGeometry(MarkerSurface.SizeBrush(size), pen, g);
        }
    }
}
