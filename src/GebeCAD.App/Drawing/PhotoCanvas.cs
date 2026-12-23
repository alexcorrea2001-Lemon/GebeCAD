using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>
/// La foto enderezada con lo que se ha encontrado encima (0.50): el borde de cada pieza con sus esquinas, por dónde irá la costura, el folio y la
/// flecha del hilo. Clic en un lado para elegirlo, arrastrar las esquinas del folio, rueda para acercar y arrastrar para mover.
/// </summary>
internal sealed class PhotoCanvas : FrameworkElement
{
    private static readonly Typeface Strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // Encima de una foto los colores no pueden depender del tema: van con un borde blanco para que se vean en cualquier suelo.
    private static readonly Brush Edge = Solid(0xFF1769E0), Chosen = Solid(0xFFE8590C), Sheet = Solid(0xFF0B8F6A), Halo = Solid(0xB8FFFFFF), Pill = Solid(0xF2FFFFFF), Ink = Solid(0xFF1B2733), Off = Solid(0xFF7A8794), Fold = Solid(0xFF8E3FD1);
    private static readonly Pen HaloPen = Line(Halo, 6), EdgePen = Line(Edge, 2.6), OtherPen = Line(Edge, 1.8), ChosenPen = Line(Chosen, 4), SewPen = Line(Edge, 1.3, 5, 3), SheetPen = Line(Sheet, 2.2), OffPen = Line(Off, 1.8, 4, 3), FoldPen = Line(Fold, 4, 5, 1.5, 1, 1.5),
        BumpPen = Line(Chosen, 2), PillPen = Line(Solid(0x55000000), 1), GrainPen = Line(Ink, 2.2), PointPen = Line(Brushes.White, 1.6);

    private readonly ViewTransform view = new();
    private PhotoSession? session;
    private PhotoBackdrop? photo;
    private bool fitted;
    private Point? panFrom;
    private int? dragged;
    private Vec2[]? corners;
    private (int Piece, int Side)? hot;
    private Point? mouse;

    public PhotoCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
    }

    /// <summary>Lado elegido.</summary>
    public (int Piece, int Side)? Selected { get; set; }

    /// <summary>Se están marcando puntos: los clics van a <see cref="Picked"/>, y se dibujan los que ya hay (mm).</summary>
    public bool Picking { get; set; }
    public IReadOnlyList<Vec2> Points { get; set; } = [];

    /// <summary>Las esquinas del folio se pueden arrastrar.</summary>
    public bool SheetVisible { get; set; }

    public event Action<int, int>? SideClicked;
    public event Action<Vec2>? Picked;

    /// <summary>Se ha soltado una esquina del folio: las cuatro, en píxeles de la foto.</summary>
    public event Action<IReadOnlyList<Vec2>>? SheetMoved;

    private static Brush Solid(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    private static Pen Line(Brush brush, double width, params double[] dash)
    {
        var pen = new Pen(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (dash.Length > 0) (pen.DashStyle, pen.DashCap) = (new DashStyle(dash, 0), PenLineCap.Flat);
        pen.Freeze();
        return pen;
    }

    /// <summary>Enseña esa foto y lo que se ha leído de ella. Con <paramref name="fit"/>, entera.</summary>
    public void Show(PhotoSession reading, PhotoBackdrop straight, bool fit)
    {
        (session, photo) = (reading, straight);
        corners = reading.SheetCorners?.ToArray();
        if (fit) fitted = false;
        InvalidateVisual();
    }

    public void Fit()
    {
        fitted = false;
        InvalidateVisual();
    }

    public void Zoom(double factor)
    {
        view.ZoomAt(new Vec2(ActualWidth / 2, ActualHeight / 2), factor);
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        fitted = false;
        InvalidateVisual();
    }

    private Point P(Vec2 mm)
    {
        var s = view.WorldToScreen(mm);
        return new Point(s.X, s.Y);
    }

    private StreamGeometry Path(IReadOnlyList<Vec2> points, bool closed)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(points[0]), false, closed);
            ctx.PolyLineTo([.. points.Skip(1).Select(P)], true, true);
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(DialogParts.Res("SegmentBackBrush"), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (session is null || photo is null || ActualWidth < 60 || ActualHeight < 60) return;
        if (!fitted)
        {
            fitted = true;
            view.FitTo(photo.Min, photo.Max, ActualWidth, ActualHeight, 16);
        }
        photo.Draw(dc, view);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (SheetVisible && corners is { Length: 4 }) DrawSheet(dc, dpi);
        for (var i = 0; i < session.Pieces.Count; i++) DrawPiece(dc, i, dpi);
        foreach (var p in Points) Dot(dc, P(p), Chosen, 5);
        if (Points.Count > 0 && Picking && mouse is { } m)
        {
            dc.DrawLine(HaloPen, P(Points[^1]), m);
            dc.DrawLine(BumpPen, P(Points[^1]), m);
        }
        for (var i = 1; i < Points.Count; i++) dc.DrawLine(BumpPen, P(Points[i - 1]), P(Points[i]));
    }

    private void DrawSheet(DrawingContext dc, double dpi)
    {
        Vec2[] mm = [.. corners!.Select(session!.Plane.ToMm)];
        dc.DrawGeometry(null, HaloPen, Path(mm, true));
        dc.DrawGeometry(null, SheetPen, Path(mm, true));
        foreach (var c in mm) Dot(dc, P(c), Sheet, 6.5);
        Label(dc, dpi, "Folio", P((mm[0] + mm[1] + mm[2] + mm[3]) * 0.25), Sheet, 14);
    }

    private static void Dot(DrawingContext dc, Point at, Brush fill, double radius) => dc.DrawEllipse(fill, PointPen, at, radius, radius);

    private void DrawPiece(DrawingContext dc, int index, double dpi)
    {
        var piece = session!.Pieces[index];
        var mine = Selected?.Piece == index;
        Vec2[] outline = [.. piece.Sides.SelectMany(s => s.Points.Skip(1))];
        dc.DrawGeometry(null, HaloPen, Path(outline, true));
        if (!piece.Included)
        {
            dc.DrawGeometry(null, OffPen, Path(outline, true));
            return;
        }
        if (piece.Margins.Any(m => m > 0) && piece.SewingLine() is { Count: > 2 } sewing) dc.DrawGeometry(null, SewPen, Path(sewing, true));
        dc.DrawGeometry(null, mine ? EdgePen : OtherPen, Path(outline, true));
        if (piece.FoldSide is { } fold) dc.DrawGeometry(null, FoldPen, Path(piece.Sides[fold].Points, false));
        if (hot is { } h && h.Piece == index && h != Selected && h.Side < piece.Sides.Count) dc.DrawGeometry(null, EdgePen, Path(piece.Sides[h.Side].Points, false));
        if (mine) dc.DrawGeometry(null, ChosenPen, Path(piece.Sides[Selected!.Value.Side].Points, false));
        foreach (var at in piece.Smoothed) dc.DrawEllipse(null, BumpPen, P(at), 10, 10);
        foreach (var at in piece.Notches) Dot(dc, P(at), Chosen, 4.5);
        foreach (var s in piece.Sides) Dot(dc, P(s.Points[0]), Edge, mine ? 4.5 : 3.5);
        if (piece.Grain is { } g) DrawGrain(dc, P(g.Start), P(g.End));

        // Lo que mide cada lado, por fuera de la pieza. En los que no cabe, solo si está elegido.
        var way = Polygon.SignedArea(outline) > 0 ? 1.0 : -1.0;
        for (var i = 0; i < piece.Sides.Count; i++)
        {
            var side = piece.Sides[i];
            var chosen = mine && Selected!.Value.Side == i;
            if (!chosen && side.LengthMm * view.PixelsPerMm < 58) continue;
            var (at, t) = Polyline.AtDistance(side.Points, side.LengthMm / 2);
            var outward = new Vec2(t.Y, -t.X) * way;
            var text = $"{Units.Format(side.LengthMm)}{(chosen ? " " + Units.Symbol : "")}";
            var s = P(at);
            Label(dc, dpi, text, new Point(s.X + (outward.X * 30), s.Y - (outward.Y * 17)), chosen ? Chosen : Ink, chosen ? 13.5 : 12);
        }
        var middle = P(Polygon.Centroid(outline));
        Label(dc, dpi, piece.Name, middle, Edge, 14);
    }

    private static void Label(DrawingContext dc, double dpi, string text, Point middle, Brush ink, double size)
    {
        var t = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Strong, size, ink, dpi);
        var r = new Rect(middle.X - (t.Width / 2) - 6, middle.Y - (t.Height / 2) - 2, t.Width + 12, t.Height + 4);
        dc.DrawRoundedRectangle(Pill, PillPen, r, 6, 6);
        dc.DrawText(t, new Point(r.X + 6, r.Y + 2));
    }

    private static void DrawGrain(DrawingContext dc, Point a, Point b)
    {
        dc.DrawLine(HaloPen, a, b);
        dc.DrawLine(GrainPen, a, b);
        var d = b - a;
        if (d.Length < 1) return;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        dc.DrawLine(GrainPen, b, b - (d * 13) + (n * 6));
        dc.DrawLine(GrainPen, b, b - (d * 13) - (n * 6));
    }

    // ---------- Ratón ----------

    private Vec2 World(Point p) => view.ScreenToWorld(new Vec2(p.X, p.Y));

    private int? HandleAt(Point p)
    {
        if (!SheetVisible || corners is not { Length: 4 } || session is null) return null;
        for (var i = 0; i < 4; i++) if ((P(session.Plane.ToMm(corners[i])) - p).Length <= 13) return i;
        return null;
    }

    private (int Piece, int Side)? SideAt(Point p, double reach)
    {
        if (session is null) return null;
        var at = World(p);
        (int, int)? best = null;
        var near = reach / view.PixelsPerMm;
        for (var i = 0; i < session.Pieces.Count; i++)
            for (var k = 0; k < session.Pieces[i].Sides.Count; k++)
                if (Polyline.Closest(session.Pieces[i].Sides[k].Points, at).Distance is var d && d < near) (best, near) = ((i, k), d);
        return best;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        var p = e.GetPosition(this);
        Focus();
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 && !Picking && SideAt(p, 9) is null)
        {
            Fit();
            return;
        }
        if (e.ChangedButton == MouseButton.Left && !Press(p)) return;
        panFrom = p;
        CaptureMouse();
    }

    /// <summary>Un clic del ratón. Devuelve si lo que toca es mover la vista. También lo usa la prueba de humo.</summary>
    internal bool Press(Point p)
    {
        if (Picking)
        {
            Picked?.Invoke(World(p));
            return false;
        }
        if (HandleAt(p) is { } corner)
        {
            dragged = corner;
            CaptureMouse();
            return false;
        }
        if (SideAt(p, 9) is { } hit)
        {
            SideClicked?.Invoke(hit.Piece, hit.Side);
            return false;
        }
        return true;
    }

    internal Point OnScreen(Vec2 mm) => P(mm);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        mouse = p;
        if (dragged is { } corner && corners is not null && session is not null)
        {
            corners[corner] = session.Plane.ToPixel(World(p));
            InvalidateVisual();
            return;
        }
        if (panFrom is { } from)
        {
            view.Pan(new Vec2(p.X - from.X, p.Y - from.Y));
            panFrom = p;
            InvalidateVisual();
            return;
        }
        var under = Picking || HandleAt(p) is not null ? null : SideAt(p, 9);
        Cursor = Picking ? Cursors.Cross : HandleAt(p) is not null || under is not null ? Cursors.Hand : Cursors.SizeAll;
        if (under != hot || Picking)
        {
            hot = under;
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        panFrom = null;
        ReleaseMouseCapture();
        if (dragged is null || corners is null) return;
        dragged = null;
        SheetMoved?.Invoke([.. corners]);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var p = e.GetPosition(this);
        view.ZoomAt(new Vec2(p.X, p.Y), Math.Pow(1.0015, e.Delta));
        InvalidateVisual();
    }
}
