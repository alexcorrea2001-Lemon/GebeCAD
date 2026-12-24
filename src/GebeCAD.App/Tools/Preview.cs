using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Dibujo de vistas previas de las herramientas.</summary>
internal static class Preview
{
    // Colores de la paleta clara u oscura (0.25); se rehacen al cambiar de modo.
    private static int version = -1;
    private static Pen pen = null!, highlight = null!, arrowPen = null!;
    private static Brush textBrush = null!, textBack = null!;

    private static void Ensure()
    {
        if (version == GebeCAD.App.Chrome.ThemeManager.Version) return;
        version = GebeCAD.App.Chrome.ThemeManager.Version;
        var c = GebeCAD.App.Chrome.ThemeManager.Canvas;
        var color = GebeCAD.App.Chrome.ThemeManager.ToColor(c.Preview);
        pen = Create(color, 2.2, dashed: true);
        highlight = Create(color, 3, dashed: false);
        arrowPen = Create(GebeCAD.App.Chrome.ThemeManager.ToColor(c.Arrow), 2.4, dashed: false);
        textBrush = GebeCAD.App.Chrome.ThemeManager.Brush(c.PreviewText);
        textBack = GebeCAD.App.Chrome.ThemeManager.Brush(c.PreviewBack);
    }

    public static Pen Pen
    {
        get
        {
            Ensure();
            return pen;
        }
    }

    public static Pen Highlight
    {
        get
        {
            Ensure();
            return highlight;
        }
    }

    private static Pen ArrowPen
    {
        get
        {
            Ensure();
            return arrowPen;
        }
    }

    private static Brush TextBrush
    {
        get
        {
            Ensure();
            return textBrush;
        }
    }

    private static Brush TextBack
    {
        get
        {
            Ensure();
            return textBack;
        }
    }
    private static readonly Typeface Font = new("Segoe UI");

    /// <summary>Lo que se va dibujando, si alguien lo apunta: la prueba de humo comprueba que lo que se ve es lo que sale (0.53).</summary>
    internal static List<IReadOnlyList<Vec2>>? Recorder { get; set; }

    /// <summary>Lo mismo con las marcas de puntos.</summary>
    internal static List<Vec2> Marks { get; } = [];

    public static void Polyline(DrawingContext dc, ViewTransform view, IReadOnlyList<Vec2> worldPts, Pen pen)
    {
        if (worldPts.Count < 2) return;
        Recorder?.Add(worldPts);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            var path = ScreenPath.Of(worldPts, view);
            ctx.BeginFigure(P(path[0]), false, false);
            for (var i = 1; i < path.Count; i++) ctx.LineTo(P(path[i]), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    public static void Marker(DrawingContext dc, ViewTransform view, Vec2 world)
    {
        if (Recorder is not null) Marks.Add(world);
        var s = view.WorldToScreen(world);
        dc.DrawEllipse(null, Highlight, P(s), 5, 5);
    }

    /// <summary>Trozo que se salta al caminar (0.54): rayitas cruzadas a lo largo.</summary>
    public static void Skipped(DrawingContext dc, ViewTransform view, IReadOnlyList<Vec2> path)
    {
        var length = GebeCAD.Core.Geometry.Polyline.Length(path);
        var gap = 7 / view.PixelsPerMm;
        for (var at = gap / 2; at < length; at += gap)
        {
            var (p, t) = GebeCAD.Core.Geometry.Polyline.AtDistance(path, at);
            var s = view.WorldToScreen(p);
            var across = new Vec2(t.X + t.Y, t.X - t.Y) * 4;
            dc.DrawLine(ArrowPen, P(s - across), P(s + across));
        }
    }

    /// <summary>Chincheta: marca llena en el principio o el final de un tramo.</summary>
    public static void Pin(DrawingContext dc, ViewTransform view, Vec2 world)
    {
        var s = view.WorldToScreen(world);
        dc.DrawRectangle(ArrowPen.Brush, null, new Rect(s.X - 5, s.Y - 5, 10, 10));
    }

    public static void Label(DrawingContext dc, Vec2 screen, string text, double pixelsPerDip)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, TextBrush, pixelsPerDip);
        var origin = new Point(screen.X + 12, screen.Y + 10);
        dc.DrawRectangle(TextBack, null, new Rect(origin.X - 3, origin.Y - 1, ft.Width + 6, ft.Height + 2));
        dc.DrawText(ft, origin);
    }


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

    /// <summary>
    /// Flecha de cota (0.28): desde <paramref name="from"/>, hacia dónde es positivo el campo en el que se escribe
    /// (X a la derecha, Y hacia arriba, Ang en sentido antihorario desde la horizontal).
    /// </summary>
    public static void FieldArrow(DrawingContext dc, ViewTransform view, Vec2 from, GebeCAD.Core.Input.DataField field)
    {
        const double size = 48;
        var o = view.WorldToScreen(from);
        Vec2 tip, dir;
        if (field is GebeCAD.Core.Input.DataField.X or GebeCAD.Core.Input.DataField.Y)
        {
            dir = field == GebeCAD.Core.Input.DataField.X ? new Vec2(1, 0) : new Vec2(0, -1);
            tip = o + dir * size;
            dc.DrawLine(ArrowPen, P(o), P(tip));
        }
        else if (field == GebeCAD.Core.Input.DataField.Ang)
        {
            dc.DrawLine(ArrowPen, P(o), P(o + new Vec2(size, 0)));
            var end = 60 * Math.PI / 180;
            tip = o + new Vec2(Math.Cos(end), -Math.Sin(end)) * (size * 0.75);
            dir = new Vec2(-Math.Sin(end), -Math.Cos(end));
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(P(o + new Vec2(size * 0.75, 0)), false, false);
                g.ArcTo(P(tip), new Size(size * 0.75, size * 0.75), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            arc.Freeze();
            dc.DrawGeometry(null, ArrowPen, arc);
        }
        else return;
        var n = new Vec2(-dir.Y, dir.X);
        dc.DrawLine(ArrowPen, P(tip), P(tip - dir * 10 + n * 5));
        dc.DrawLine(ArrowPen, P(tip), P(tip - dir * 10 - n * 5));
        dc.DrawEllipse(ArrowPen.Brush, null, P(o), 3, 3);
        Label(dc, tip, $"+ {GebeCAD.Core.Input.DataEntry.Name(field)}", PixelsPerDip);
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
