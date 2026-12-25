using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>El tapete de corte de «Digitalizar foto»: un cuadro de 10 cm de verdad, y dentro los de 1 o 5 cm si caben.</summary>
internal static class CuttingMat
{
    private static readonly Brush Day = Solid(0xFF2D4D49), Night = Solid(0xFF16231F), DayVeil = Solid(0xB02D4D49), NightVeil = Solid(0xBC16231F), Numbers = Solid(0x9CFFFFFF);
    private static readonly Pen Fine = Line(Solid(0x14FFFFFF), 1), Coarse = Line(Solid(0x38FFFFFF), 1);

    public static Brush Colour => Chrome.ThemeManager.IsDark ? Night : Day;

    /// <summary>Lo que se echa por encima del suelo de la foto, para que las piezas queden como puestas en el tapete.</summary>
    public static Brush Veil => Chrome.ThemeManager.IsDark ? NightVeil : DayVeil;

    public static Brush Solid(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    public static Pen Line(Brush brush, double width, params double[] dash)
    {
        var pen = new Pen(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (dash.Length > 0) (pen.DashStyle, pen.DashCap) = (new DashStyle(dash, 0), PenLineCap.Flat);
        pen.Freeze();
        return pen;
    }

    /// <summary>Las rayas del tapete. <paramref name="zero"/>: dónde cae el 0, en la pantalla.</summary>
    public static void Grid(DrawingContext dc, double width, double height, Point zero, double pixelsPerMm)
    {
        if (pixelsPerMm * 100 < 5) return;
        var step = pixelsPerMm * 10 >= 9 ? 10 : pixelsPerMm * 50 >= 9 ? 50 : 100;
        var gap = step * pixelsPerMm;
        for (var k = (int)Math.Ceiling(-zero.X / gap); zero.X + (k * gap) <= width; k++)
        {
            var x = Math.Round(zero.X + (k * gap)) + 0.5;
            dc.DrawLine(k * step % 100 == 0 ? Coarse : Fine, new Point(x, 0), new Point(x, height));
        }
        for (var k = (int)Math.Ceiling(-zero.Y / gap); zero.Y + (k * gap) <= height; k++)
        {
            var y = Math.Round(zero.Y + (k * gap)) + 0.5;
            dc.DrawLine(k * step % 100 == 0 ? Coarse : Fine, new Point(0, y), new Point(width, y));
        }
    }

    /// <summary>Los números de los cuadros grandes, en los bordes de arriba y de la izquierda, como en un tapete de verdad.</summary>
    public static void Ruler(DrawingContext dc, double width, double height, Point zero, double pixelsPerMm, double dpi)
    {
        var step = pixelsPerMm * 100 >= 36 ? 100 : 500;
        var gap = step * pixelsPerMm;
        if (gap < 30) return;
        FormattedText Number(int k) => new((Units.Symbol == "mm" ? k * step : k * step / 10).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, PhotoCanvas.Strong, 10.5, Numbers, dpi);
        for (var k = Math.Max(1, (int)Math.Ceiling((26 - zero.X) / gap)); zero.X + (k * gap) <= width - 14; k++) dc.DrawText(Number(k), new Point(zero.X + (k * gap) + 4, 3));
        for (var k = Math.Max(1, (int)Math.Ceiling((26 - zero.Y) / gap)); zero.Y + (k * gap) <= height - 14; k++) dc.DrawText(Number(k), new Point(5, zero.Y + (k * gap) + 2));
    }
}

/// <summary>
/// La foto enderezada sobre un tapete de corte, con las piezas tal como se van a crear encima (0.50): el corte, la costura con sus puntos, el folio y
/// la flecha del hilo. Clic en un lado para elegirlo, arrastrar sus esquinas y sus puntos (1.1.0) o las esquinas del folio, clic en un piquete para quitarlo,
/// rueda para acercar y arrastrar para mover.
/// </summary>
internal sealed class PhotoCanvas : FrameworkElement
{
    internal static readonly Typeface Strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // Encima de una foto los colores no pueden depender del tema: van con un borde claro para que se vean en cualquier suelo.
    internal static readonly Brush Seam = CuttingMat.Solid(0xFF1769E0), Chosen = CuttingMat.Solid(0xFFE8590C), Ink = CuttingMat.Solid(0xFF1B2733);
    private static readonly Brush Sheet = CuttingMat.Solid(0xFF3FD0A4), Halo = CuttingMat.Solid(0x90FFFFFF), Pill = CuttingMat.Solid(0xF5FFFFFF), Off = CuttingMat.Solid(0xFFB9C4C2), Faded = CuttingMat.Solid(0xFF66726F), Fold = CuttingMat.Solid(0xFF8E3FD1), Paper = CuttingMat.Solid(0xFFFBFAF6), Bad = CuttingMat.Solid(0xFFD92D20), Hollow = CuttingMat.Solid(0xB0FFFFFF);
    private static readonly Pen HaloPen = CuttingMat.Line(Halo, 4), CutPen = CuttingMat.Line(Ink, 1.3), SeamPen = CuttingMat.Line(Seam, 1.7), HotPen = CuttingMat.Line(Seam, 3), ChosenPen = CuttingMat.Line(Chosen, 3.2), SheetPen = CuttingMat.Line(Sheet, 1.8),
        OffPen = CuttingMat.Line(Off, 1.6, 4, 3), FoldPen = CuttingMat.Line(Fold, 3.6, 5, 1.5, 1, 1.5), BumpPen = CuttingMat.Line(Chosen, 2), GrainPen = CuttingMat.Line(Ink, 2), PointPen = CuttingMat.Line(Brushes.White, 1.3), CornerPen = CuttingMat.Line(Seam, 2), ChosenCornerPen = CuttingMat.Line(Chosen, 2),
        BadPen = CuttingMat.Line(Bad, 3.2), TipPen = CuttingMat.Line(Chosen, 1.8, 3, 2.4), MarkPen = CuttingMat.Line(Chosen, 1.8, 2, 1.4), NotchHalo = CuttingMat.Line(Halo, 5), NotchPen = CuttingMat.Line(Chosen, 2.6);

    /// <summary>Un punto de la costura que se puede agarrar: el 0 es la esquina donde empieza el lado.</summary>
    internal readonly record struct Grip(int Piece, int Side, int Point);

    /// <summary>Lo que se mueve el ratón, en píxeles, antes de que un clic pase a ser arrastrar.</summary>
    private const double DragStart = 4;

    private readonly ViewTransform view = new();
    private PhotoSession? session;
    private PhotoBackdrop? photo;
    private bool fitted;
    private Point? panFrom;
    private int? dragged;
    private Vec2[]? corners;
    private (int Piece, int Side)? hot;
    private Point? mouse;
    private Grip? held, over;
    private Point heldFrom;
    private Vec2? heldAt;
    private readonly List<Rect> taken = [];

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

    /// <summary>Lo que se marca está en el suelo (el folio, una medida): la foto se ve entera, sin tapete por encima.</summary>
    public bool WholePhoto { get; set; }

    /// <summary>Solo se mira: las piezas no se tocan aquí (1.1.1).</summary>
    public bool Locked { get; set; }

    /// <summary>Lo que hay encima del dibujo: las barras y la leyenda (1.1.1).</summary>
    public Func<IEnumerable<Rect>>? Covered { get; set; }

    /// <summary>Con la foto debajo, o solo las piezas.</summary>
    public bool PhotoVisible { get; set; } = true;

    /// <summary>Las esquinas del folio se pueden arrastrar.</summary>
    public bool SheetVisible { get; set; }

    public string SheetName { get; set; } = "";

    /// <summary>El último punto que se ha tocado: las flechas del teclado lo mueven y Supr lo quita.</summary>
    public Grip? Grabbed { get; set; }

    public event Action<int, int>? SideClicked;

    /// <summary>Se ha soltado un punto de la costura en otro sitio (mm).</summary>
    public event Action<Grip, Vec2>? PointMoved;

    /// <summary>Clic en un piquete o en una rayita propuesta: de qué pieza y dónde (mm).</summary>
    public event Action<int, Vec2>? NotchClicked;
    public event Action<Vec2>? Picked;

    /// <summary>Se ha soltado una esquina del folio: las cuatro, en píxeles de la foto.</summary>
    public event Action<IReadOnlyList<Vec2>>? SheetMoved;

    /// <summary>Enseña esa foto y lo que se ha leído de ella. Con <paramref name="fit"/>, entera.</summary>
    public void Show(PhotoSession reading, PhotoBackdrop straight, bool fit)
    {
        if (reading != session) (hot, over, held, heldAt, dragged) = (null, null, null, null, null);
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

    /// <summary>Encaja las piezas y el folio, no todo el suelo de la foto.</summary>
    private void FitView()
    {
        fitted = true;
        var (min, max) = (photo!.Min, photo.Max);
        Vec2[] seen = [.. session!.Pieces.SelectMany(p => p.Sides).SelectMany(s => s.Points), .. SheetVisible && corners is { Length: 4 } c ? c.Select(session.ToMm) : Enumerable.Empty<Vec2>()];
        if (session.Pieces.Count > 0 && !WholePhoto) (min, max) = (new Vec2(seen.Min(p => p.X), seen.Min(p => p.Y)), new Vec2(seen.Max(p => p.X), seen.Max(p => p.Y)));
        // Sitio para las medidas, que van por fuera, y para lo que hay arriba y abajo encima del tapete.
        const double below = 58;
        var air = Math.Min(ActualWidth, ActualHeight) * 0.09;
        var (above, aside) = session.Pieces.Count > 0 && !WholePhoto ? (Math.Max(30, 92 - air), 32) : (0, 0);
        view.FitTo(min, max, Math.Max(60, ActualWidth - (2 * aside)), Math.Max(60, ActualHeight - below - above), air);
        view.Pan(new Vec2(aside, above));
    }

    private Point P(Vec2 mm)
    {
        var s = view.WorldToScreen(mm);
        return new Point(s.X, s.Y);
    }

    private void Figure(StreamGeometryContext ctx, IReadOnlyList<Vec2> points, bool filled, bool closed)
    {
        ctx.BeginFigure(P(points[0]), filled, closed);
        ctx.PolyLineTo([.. points.Skip(1).Select(P)], true, true);
    }

    private StreamGeometry Path(IReadOnlyList<Vec2> points, bool closed, bool filled = false)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open()) Figure(ctx, points, filled, closed);
        g.Freeze();
        return g;
    }

    private static Vec2[] Outline(DigitizedPiece piece) => [.. piece.Sides.SelectMany(s => s.Points.Skip(1))];

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawRectangle(CuttingMat.Colour, null, all);
        if (session is null || photo is null || ActualWidth < 60 || ActualHeight < 60) return;
        if (!fitted) FitView();
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var zero = P(new Vec2(photo.Min.X, photo.Max.Y));
        CuttingMat.Grid(dc, ActualWidth, ActualHeight, zero, view.PixelsPerMm);
        if (PhotoVisible || WholePhoto)
        {
            photo.Draw(dc, view);
            if (!WholePhoto && session.Pieces.Any(p => p.Included))
            {
                var floor = new StreamGeometry { FillRule = FillRule.EvenOdd };
                using (var ctx = floor.Open())
                {
                    ctx.BeginFigure(all.TopLeft, true, true);
                    ctx.PolyLineTo([all.TopRight, all.BottomRight, all.BottomLeft], false, false);
                    foreach (var p in session.Pieces.Where(p => p.Included)) Figure(ctx, Outline(p), true, true);
                }
                floor.Freeze();
                dc.DrawGeometry(CuttingMat.Veil, null, floor);
                dc.PushClip(floor);
                CuttingMat.Grid(dc, ActualWidth, ActualHeight, zero, view.PixelsPerMm);
                dc.Pop();
            }
        }
        // Mientras no se sabe el tamaño, los números engañarían.
        if (session.HasScale) CuttingMat.Ruler(dc, ActualWidth, ActualHeight, zero, view.PixelsPerMm, dpi);
        if (SheetVisible && corners is { Length: 4 }) DrawSheet(dc, dpi);
        taken.Clear();
        // Ninguna medida debajo de lo que flota encima del tapete.
        if (Covered is not null) taken.AddRange(Covered());
        // La elegida, la última: queda por encima.
        foreach (var i in Enumerable.Range(0, session.Pieces.Count).OrderBy(i => Selected?.Piece == i ? 1 : 0)) DrawPiece(dc, i, dpi);
        for (var i = 1; i < Points.Count; i++) dc.DrawLine(BumpPen, P(Points[i - 1]), P(Points[i]));
        if (Points.Count > 0 && Picking && mouse is { } m)
        {
            dc.DrawLine(HaloPen, P(Points[^1]), m);
            dc.DrawLine(BumpPen, P(Points[^1]), m);
        }
        foreach (var p in Points) dc.DrawEllipse(Chosen, PointPen, P(p), 5, 5);
    }

    private void DrawSheet(DrawingContext dc, double dpi)
    {
        Vec2[] mm = [.. corners!.Select(session!.ToMm)];
        dc.DrawGeometry(null, SheetPen, Path(mm, true));
        foreach (var c in mm) dc.DrawEllipse(Sheet, PointPen, P(c), 6, 6);
        // El nombre, arriba a la izquierda: en medio lo taparían las medidas de la pieza de al lado.
        if (WholePhoto || new[] { 0, 1 }.Min(i => (P(mm[i + 1]) - P(mm[i])).Length) < 76) return;
        var middle = P((mm[0] + mm[1] + mm[2] + mm[3]) * 0.25);
        var tip = mm.Select(P).MinBy(p => p.X + p.Y);
        var name = Text(SheetName, 14, Brushes.White, dpi);
        dc.DrawText(name, new Point(tip.X + ((middle.X - tip.X) * 0.14) + 4, tip.Y + ((middle.Y - tip.Y) * 0.1) + 4));
    }

    private static FormattedText Text(string text, double size, Brush ink, double dpi) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Strong, size, ink, dpi);

    private void DrawPiece(DrawingContext dc, int index, double dpi)
    {
        var piece = session!.Pieces[index];
        var mine = Selected?.Piece == index;
        var outline = Outline(piece);
        if (!piece.Included)
        {
            dc.DrawGeometry(null, OffPen, Path(outline, true));
            Label(dc, dpi, null, piece.Name, [P(Polygon.Centroid(outline))], Faded, 13, true);
            return;
        }
        var bare = !PhotoVisible && !WholePhoto;
        if (piece.Preview is { } made)
        {
            // Lo que se va a crear: el corte, la costura y sus puntos.
            if (bare) dc.DrawGeometry(Paper, null, Path(made.Cut, true, true));
            dc.DrawGeometry(null, HaloPen, Path(made.Cut, true));
            dc.DrawGeometry(null, CutPen, Path(made.Cut, true));
            var pulled = Pulled(index, made);
            for (var i = 0; i < made.Sides.Count; i++)
            {
                var chosen = mine && Selected!.Value.Side == i;
                if (made.Sides[i].Points.Count == 0)
                {
                    // La punta de una esquina: ahí no hay costura, solo el papel.
                    dc.DrawGeometry(null, chosen ? ChosenPen : TipPen, Path(piece.Sides[i].Points, false));
                    continue;
                }
                var moving = pulled.TryGetValue(i, out var points);
                var pen = chosen || moving ? ChosenPen : made.Refused.Contains(i) ? BadPen : piece.FoldSide == i ? FoldPen : hot is { } h && h == (index, i) ? HotPen : SeamPen;
                dc.DrawGeometry(null, pen, Path(moving ? points!.Length == 2 ? points : CatmullRom.Sample(points, 16) : made.Sides[i].Path, false));
            }
            for (var i = 0; i < made.Sides.Count; i++)
            {
                var points = pulled.TryGetValue(i, out var moved) ? moved : made.Sides[i].Points;
                for (var k = 1; k < points.Count - 1; k++)
                {
                    var big = over == new Grip(index, i, k) || Grabbed == new Grip(index, i, k);
                    dc.DrawEllipse(big || (mine && Selected!.Value.Side == i) ? Chosen : Seam, PointPen, P(points[k]), big ? 5.5 : 3.6, big ? 5.5 : 3.6);
                }
            }
            for (var i = 0; i < made.Sides.Count; i++)
            {
                var points = pulled.TryGetValue(i, out var moved) ? moved : made.Sides[i].Points;
                if (points.Count == 0) continue;
                var big = over == new Grip(index, i, 0) || Grabbed == new Grip(index, i, 0);
                var chosen = big || (mine && (Selected!.Value.Side == i || (Selected.Value.Side + 1) % made.Sides.Count == i));
                dc.DrawEllipse(Brushes.White, chosen ? ChosenCornerPen : CornerPen, P(points[0]), big ? 6 : 4, big ? 6 : 4);
            }
        }
        else
        {
            // Así no se puede crear: se enseña el borde del papel.
            if (bare) dc.DrawGeometry(Paper, null, Path(outline, true, true));
            dc.DrawGeometry(null, HaloPen, Path(outline, true));
            dc.DrawGeometry(null, CutPen, Path(outline, true));
            if (mine) dc.DrawGeometry(null, ChosenPen, Path(piece.Sides[Selected!.Value.Side].Points, false));
        }
        foreach (var at in piece.Smoothed) dc.DrawEllipse(null, BumpPen, P(at), 10, 10);
        foreach (var at in piece.Notches)
        {
            // Como se verá en el corte: una raya de medio centímetro hacia dentro.
            var (mouth, end) = (P(at), P(at + (Inward(piece, at) * 5)));
            dc.DrawLine(NotchHalo, mouth, end);
            dc.DrawLine(NotchPen, mouth, end);
            dc.DrawEllipse(Chosen, PointPen, mouth, 4, 4);
        }
        foreach (var at in piece.Marks) dc.DrawEllipse(Hollow, MarkPen, P(at), 7, 7);
        // Que ninguna medida tape un piquete.
        taken.AddRange(piece.Notches.Concat(piece.Marks).Select(at => new Rect(P(at) - new Vector(8, 8), new Size(16, 16))));
        if (piece.Grain is { } g) DrawGrain(dc, P(g.Start), P(g.End));

        // El número de cada lado, como en la lista, y lo que mide su borde. Primero el elegido y los largos; si uno no cabe sin montarse en otro, se aparta, se
        // queda en solo el número o no sale.
        var way = Polygon.SignedArea(outline) > 0 ? 1.0 : -1.0;
        foreach (var i in Enumerable.Range(0, piece.Sides.Count).OrderByDescending(i => mine && Selected!.Value.Side == i ? double.MaxValue : piece.Sides[i].LengthMm))
        {
            var side = piece.Sides[i];
            var chosen = mine && Selected!.Value.Side == i;
            var room = side.LengthMm * view.PixelsPerMm;
            var (at, t) = Polyline.AtDistance(side.Points, side.LengthMm / 2);
            var outward = new Vec2(t.Y, -t.X) * way;
            var s = P(at);
            IEnumerable<Point> Spots(double aside, double apart)
            {
                foreach (var far in new[] { 0, 22, 44 })
                    foreach (var along in new[] { 0, 18, -18 })
                        yield return new Point(s.X + (outward.X * (aside + far)) + (t.X * along), s.Y - (outward.Y * (apart + far)) - (t.Y * along));
            }
            var ink = chosen ? Chosen : piece.Preview?.Refused.Contains(i) == true ? Bad : Ink;
            if ((chosen || room >= 78) && Label(dc, dpi, $"{i + 1}", $"{Units.Format(side.LengthMm)}{(chosen ? " " + Units.Symbol : "")}", Spots(46, 20), ink, chosen ? 13.5 : 12, chosen)) continue;
            if (room >= 9) Label(dc, dpi, $"{i + 1}", "", Spots(20, 20), ink, 12, false);
        }
        Label(dc, dpi, null, piece.Name, [P(Polygon.Centroid(outline))], Seam, 14, true);
    }

    /// <summary>Los lados que cambian mientras se arrastra un punto, con sus puntos.</summary>
    private Dictionary<int, Vec2[]> Pulled(int index, PhotoPreview made)
    {
        if (held is not { } h || h.Piece != index || heldAt is not { } to) return [];
        var pulled = new Dictionary<int, Vec2[]> { [h.Side] = [.. made.Sides[h.Side].Points.Select((p, i) => i == h.Point ? to : p)] };
        if (h.Point > 0) return pulled;
        for (var k = 1; k < made.Sides.Count; k++)
        {
            var before = (h.Side + made.Sides.Count - k) % made.Sides.Count;
            if (made.Sides[before].Points.Count == 0) continue;
            pulled[before] = [.. made.Sides[before].Points.SkipLast(1), to];
            break;
        }
        return pulled;
    }

    /// <summary>Hacia dentro de la pieza, a escuadra con el borde en ese sitio.</summary>
    private static Vec2 Inward(DigitizedPiece piece, Vec2 at)
    {
        var side = piece.Sides.MinBy(s => Polyline.Closest(s.Path, at).Distance)!;
        var (along, length) = (Polyline.Closest(side.Path, at).Along, Polyline.Length(side.Path));
        var way = (Polyline.AtDistance(side.Path, Math.Min(length, along + 4)).Point - Polyline.AtDistance(side.Path, Math.Max(0, along - 4)).Point).Normalized();
        return new Vec2(-way.Y, way.X) * (Polygon.SignedArea(Outline(piece)) > 0 ? 1 : -1);
    }

    /// <summary>
    /// Etiqueta blanca con su texto; delante, si lo lleva, un número en un círculo. Va en el primer sitio donde no tape a otra; si no hay ninguno, no sale, salvo
    /// que <paramref name="must"/>. Devuelve si se ha puesto.
    /// </summary>
    private bool Label(DrawingContext dc, double dpi, string? number, string text, IEnumerable<Point> spots, Brush ink, double size, bool must)
    {
        var t = Text(text, size, ink, dpi);
        var ball = number is null ? 0 : size + 6;
        var width = (text.Length == 0 ? 0 : t.Width + 12) + (number is null ? 0 : ball + (text.Length == 0 ? 4 : -2));
        var height = Math.Max(t.Height + 4, ball + 4);
        Rect At(Point middle)
        {
            // Que no se corte en el borde de la ventana, si la pieza se ve.
            if (middle.X > 0 && middle.X < ActualWidth && middle.Y > 0 && middle.Y < ActualHeight)
                middle = new Point(Math.Max((width / 2) + 4, Math.Min(ActualWidth - (width / 2) - 4, middle.X)), Math.Max((height / 2) + 4, Math.Min(ActualHeight - (height / 2) - 4, middle.Y)));
            return new Rect(middle.X - (width / 2), middle.Y - (height / 2), width, height);
        }
        Rect? place = null;
        foreach (var spot in spots)
        {
            var here = At(spot);
            if (must && place is null) place = here;
            if (taken.Any(t0 => t0.IntersectsWith(here))) continue;
            place = here;
            break;
        }
        if (place is not { } r) return false;
        taken.Add(r);
        var middleY = r.Y + (height / 2);
        dc.DrawRoundedRectangle(Pill, null, r, height / 2, height / 2);
        var x = r.X + 6;
        if (number is not null)
        {
            var center = new Point(r.X + 2 + (ball / 2), middleY);
            dc.DrawEllipse(ink, null, center, ball / 2, ball / 2);
            var n = Text(number, size - 1, Brushes.White, dpi);
            dc.DrawText(n, new Point(center.X - (n.Width / 2), center.Y - (n.Height / 2)));
            x = r.X + ball + 6;
        }
        if (text.Length > 0) dc.DrawText(t, new Point(x, middleY - (t.Height / 2)));
        return true;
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
        for (var i = 0; i < 4; i++) if ((P(session.ToMm(corners[i])) - p).Length <= 13) return i;
        return null;
    }

    /// <summary>El punto de la costura que hay ahí, el más cercano.</summary>
    private Grip? GripAt(Point p)
    {
        if (session is null || Locked) return null;
        Grip? best = null;
        var near = 9.0;
        for (var i = 0; i < session.Pieces.Count; i++)
        {
            if (!session.Pieces[i].Included || session.Pieces[i].Preview is not { } made) continue;
            for (var s = 0; s < made.Sides.Count; s++)
                for (var k = 0; k < made.Sides[s].Points.Count - 1; k++)
                    if ((P(made.Sides[s].Points[k]) - p).Length is var d && d <= near) (best, near) = (new Grip(i, s, k), d);
        }
        return best;
    }

    /// <summary>El piquete o la rayita propuesta que hay ahí.</summary>
    private (int Piece, Vec2 At, bool Proposed)? NotchAt(Point p)
    {
        if (session is null || Locked) return null;
        for (var i = 0; i < session.Pieces.Count; i++)
        {
            if (!session.Pieces[i].Included) continue;
            foreach (var at in session.Pieces[i].Marks) if ((P(at) - p).Length <= 9) return (i, at, true);
            foreach (var at in session.Pieces[i].Notches) if ((P(at) - p).Length <= 8) return (i, at, false);
        }
        return null;
    }

    /// <summary>Cuántos mm son esos píxeles tal como se ve ahora.</summary>
    internal double Reach(double pixels) => pixels / view.PixelsPerMm;

    /// <summary>El lado que hay ahí: vale pulsar en el borde del papel o en su costura.</summary>
    private (int Piece, int Side)? SideAt(Point p, double reach)
    {
        if (session is null || Locked) return null;
        var at = World(p);
        (int, int)? best = null;
        var near = reach / view.PixelsPerMm;
        for (var i = 0; i < session.Pieces.Count; i++)
        {
            var (side, d) = session.Pieces[i].NearestSide(at);
            if (d < near) (best, near) = ((i, side), d);
        }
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
        if (NotchAt(p) is { } notch)
        {
            NotchClicked?.Invoke(notch.Piece, notch.At);
            return false;
        }
        if (GripAt(p) is { } grip)
        {
            (held, heldFrom, heldAt) = (grip, p, null);
            CaptureMouse();
            return false;
        }
        if (SideAt(p, 9) is { } hit)
        {
            Grabbed = null;
            SideClicked?.Invoke(hit.Piece, hit.Side);
            return false;
        }
        return true;
    }

    /// <summary>El ratón se mueve con un punto agarrado.</summary>
    internal void Carry(Point p)
    {
        if (held is null || (heldAt is null && (p - heldFrom).Length < DragStart)) return;
        heldAt = World(p);
        InvalidateVisual();
    }

    /// <summary>Se suelta el punto. Si casi no se ha movido, era un clic: elige su lado.</summary>
    internal void LetGo()
    {
        if (held is not { } grip) return;
        var to = heldAt;
        (held, heldAt, Grabbed) = (null, null, grip);
        if (to is { } mm) PointMoved?.Invoke(grip, mm);
        else SideClicked?.Invoke(grip.Piece, grip.Side);
        InvalidateVisual();
    }

    /// <summary>Deja de arrastrar y el punto vuelve a su sitio. Devuelve si se estaba arrastrando.</summary>
    internal bool Release()
    {
        if (held is null) return false;
        (held, heldAt) = (null, null);
        ReleaseMouseCapture();
        InvalidateVisual();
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
            corners[corner] = session.ToPixel(World(p));
            InvalidateVisual();
            return;
        }
        if (held is not null)
        {
            // Si se ha soltado fuera de la ventana, el punto vuelve a su sitio.
            if (e.LeftButton == MouseButtonState.Pressed) Carry(p);
            else Release();
            return;
        }
        if (panFrom is { } from)
        {
            view.Pan(new Vec2(p.X - from.X, p.Y - from.Y));
            panFrom = p;
            InvalidateVisual();
            return;
        }
        Hover(p);
    }

    /// <summary>El ratón pasa por ahí sin nada agarrado: se marca lo que hay debajo. También lo usa la prueba de humo.</summary>
    internal void Hover(Point p)
    {
        var sheet = !Picking && HandleAt(p) is not null;
        var notch = Picking || sheet ? null : NotchAt(p);
        var grip = Picking || sheet || notch is not null ? null : GripAt(p);
        var under = Picking || sheet || notch is not null || grip is not null ? null : SideAt(p, 9);
        var tip = sheet ? "Si no cae en la esquina del folio, arrástrala" : notch is { } n ? n.Proposed ? "Rayita a lápiz: clic para ponerla como piquete" : "Piquete: clic para quitarlo"
            : grip is { } g ? g.Point == 0 ? "Esquina: arrástrala. Con las flechas se mueve 1 mm" : "Punto de la curva: arrástralo. Con las flechas se mueve 1 mm y con Supr se quita" : null;
        if (!Equals(ToolTip, tip)) ToolTip = tip;
        Cursor = Picking ? Cursors.Cross : sheet || notch is not null || grip is not null || under is not null ? Cursors.Hand : Cursors.SizeAll;
        if (under != hot || grip != over || Picking)
        {
            (hot, over) = (under, grip);
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        panFrom = null;
        ReleaseMouseCapture();
        LetGo();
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
