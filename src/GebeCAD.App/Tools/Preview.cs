using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Dibujo de vistas previas de las herramientas.</summary>
internal static class Preview
{
    public static readonly Pen Pen = Create(Color.FromRgb(0x1F, 0xA3, 0x9A), 2.2, dashed: true);
    public static readonly Pen Highlight = Create(Color.FromRgb(0x1F, 0xA3, 0x9A), 3, dashed: false);
    private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x17, 0x2C, 0x45)));
    private static readonly Brush TextBack = Freeze(new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)));
    private static readonly Typeface Font = new("Segoe UI");

    public static void Polyline(DrawingContext dc, ViewTransform view, IReadOnlyList<Vec2> worldPts, Pen pen)
    {
        if (worldPts.Count < 2) return;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(view.WorldToScreen(worldPts[0])), false, false);
            for (var i = 1; i < worldPts.Count; i++) ctx.LineTo(P(view.WorldToScreen(worldPts[i])), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    public static void Marker(DrawingContext dc, ViewTransform view, Vec2 world)
    {
        var s = view.WorldToScreen(world);
        dc.DrawEllipse(null, Highlight, P(s), 5, 5);
    }

    public static void Label(DrawingContext dc, Vec2 screen, string text, double pixelsPerDip)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, TextBrush, pixelsPerDip);
        var origin = new Point(screen.X + 12, screen.Y + 10);
        dc.DrawRectangle(TextBack, null, new Rect(origin.X - 3, origin.Y - 1, ft.Width + 6, ft.Height + 2));
        dc.DrawText(ft, origin);
    }

    private static readonly Pen ArrowPen = Create(Color.FromRgb(0xE0, 0x6C, 0x3C), 2.4, dashed: false);

    /// <summary>
    /// Flecha de dirección sobre una línea: sale del extremo elegido (inicio o fin) y avanza en el sentido
    /// en que se mide, hasta el punto que se va a crear (o un tercio de la línea). Con el largo total al lado.
    /// </summary>
    public static void DirectionArrow(DrawingContext dc, ViewTransform view, IReadOnlyList<Vec2> line, bool fromStart, Vec2? target)
    {
        if (line.Count < 2) return;
        var pts = fromStart ? line : line.Reverse().ToArray();
        var total = GebeCAD.Core.Geometry.Polyline.Length(pts);
        if (total <= 0) return;
        var reach = target is { } t ? Math.Clamp(GebeCAD.Core.Geometry.Polyline.Closest(pts, t).Along, total * 0.08, total) : total / 3;
        var path = new List<Vec2> { pts[0] };
        var walked = 0.0;
        for (var i = 1; i < pts.Count && walked < reach; i++)
        {
            var seg = pts[i].DistanceTo(pts[i - 1]);
            if (walked + seg >= reach)
            {
                path.Add(pts[i - 1] + (pts[i] - pts[i - 1]) * ((reach - walked) / seg));
                break;
            }
            path.Add(pts[i]);
            walked += seg;
        }
        Polyline(dc, view, path, ArrowPen);
        var tip = view.WorldToScreen(path[^1]);
        var back = view.WorldToScreen(path.Count > 1 ? path[^2] : pts[0]);
        var d = tip - back;
        if (d.Length > 0.1)
        {
            var u = d * (1 / d.Length);
            var n = new Vec2(-u.Y, u.X);
            var b = tip - u * 11;
            dc.DrawLine(ArrowPen, P(tip), P(b + n * 6));
            dc.DrawLine(ArrowPen, P(tip), P(b - n * 6));
        }
        dc.DrawEllipse(ArrowPen.Brush, null, P(view.WorldToScreen(pts[0])), 4, 4);
        Label(dc, view.WorldToScreen(pts[0]), $"{(fromStart ? "Ini" : "Fin")} · largo {Units.Format(total)} {Units.Symbol}", PixelsPerDip);
    }

    public static Point P(Vec2 v) => new(v.X, v.Y);

    public static double PixelsPerDip =>
        Application.Current?.MainWindow is { } w ? VisualTreeHelper.GetDpi(w).PixelsPerDip : 1;

    /// <summary>Etiqueta junto al cursor (en coordenadas del mundo).</summary>
    public static void LabelAt(DrawingContext dc, ViewTransform view, Vec2 world, string text) =>
        Label(dc, view.WorldToScreen(world), text, PixelsPerDip);

    private static Pen Create(Color c, double thickness, bool dashed)
    {
        var pen = new Pen(new SolidColorBrush(c), thickness);
        if (dashed) pen.DashStyle = DashStyles.Dash;
        pen.Freeze();
        return pen;
    }

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}
