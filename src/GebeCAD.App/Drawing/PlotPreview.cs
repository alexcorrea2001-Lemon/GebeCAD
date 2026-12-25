using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.App.Chrome;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Output;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>Un dibujo de la vista previa: cómo se llama, qué ocupa (mm) y el borde de cada talla, para pintarlo de su color.</summary>
internal sealed record PlotPiece(string Text, Vec2 Min, Vec2 Max, IReadOnlyList<(int Size, IReadOnlyList<Vec2> Outline)> Cuts)
{
    /// <summary>Lo que se va a escribir en ella, línea a línea, si no es solo el nombre y la talla. Si no cabe, se lee el nombre.</summary>
    public string? Written { get; init; }
}

/// <summary>
/// El papel tal como va a salir (0.41). El rollo se enseña como en el plotter: el papel sale de la bobina, con las piezas y la línea por donde se
/// corta. Las hojas, numeradas y con lo que se solapan. Arriba y a la izquierda, reglas. Rueda para acercar, arrastrar para mover.
/// </summary>
internal sealed class PlotPreview : FrameworkElement
{
    private const double RulerPx = 24, SpoolPx = 30;
    private static readonly Typeface Font = new("Segoe UI"), Strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Brush PaperEdge = Solid(0xFFC9D1D9), Shade = Solid(0x22000000), LabelBack = Solid(0xD8FFFFFF), LabelInk = Solid(0xFF1B2733);
    private readonly ViewTransform view = new();
    private PlotInk? ink;
    private bool onRoll, empty = true;
    private IReadOnlyList<PrintTile> tiles = [];
    private IReadOnlyList<PlotPiece> pieces = [];
    private IReadOnlyList<(Brush Fill, Geometry Shape)> fills = [];
    private (Vec2 Min, Vec2 Max) box;
    private bool fitted;
    private Point? grabbed;
    private PlotPiece? pointed;

    /// <summary>Lo que se lee cuando no hay nada que sacar.</summary>
    public string Nothing { get; set; } = "";

    public PlotPreview()
    {
        ClipToBounds = true;
        Cursor = Cursors.SizeAll;
    }

    private static Brush Solid(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    /// <summary>Enseña un rollo (de <paramref name="paperMm"/> de ancho, o el justo) o unas hojas.</summary>
    public void Show(PlotSheet sheet, double? paperMm, IReadOnlyList<PrintTile> sheets, IReadOnlyList<PlotPiece> drawings)
    {
        var before = box;
        ink = new PlotInk(sheet);
        // Sin nada que sacar no hay papel que enseñar (1.1.1).
        empty = sheet.Paths.Count == 0 && sheet.Texts.Count == 0;
        (tiles, pieces, pointed) = (sheets, drawings, null);
        // Las tallas grandes debajo: una encima de otra se ve el escalón de cada una.
        fills = [.. drawings.SelectMany(d => d.Cuts.Reverse()).Select(c => (MarkerSurface.SizeBrush(c.Size), Filled(c.Outline)))];
        var (min, max) = sheet.Bounds;
        onRoll = sheets.Count == 0;
        if (!onRoll) box = (new Vec2(sheets.Min(t => t.Origin.X), sheets.Min(t => t.Origin.Y)), new Vec2(sheets.Max(t => t.Origin.X + t.WidthMm), sheets.Max(t => t.Origin.Y + t.HeightMm)));
        else
        {
            // El papel empieza donde empieza el dibujo; si hay algo por debajo de cero (los datos al pie), entra también.
            var bottom = Math.Min(0, min.Y);
            box = paperMm is double w ? (new Vec2(min.X, bottom), new Vec2(max.X, bottom + w)) : (min, max);
        }
        if (box != before) fitted = false;
        InvalidateVisual();
    }

    private static Geometry Filled(IReadOnlyList<Vec2> outline)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(outline[0].X, outline[0].Y), true, true);
            ctx.PolyLineTo([.. outline.Skip(1).Select(p => new Point(p.X, p.Y))], false, false);
        }
        g.Freeze();
        return g;
    }

    public void Fit()
    {
        fitted = false;
        InvalidateVisual();
    }

    /// <summary>Acerca o aleja desde el centro (los botones de la esquina).</summary>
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

    private Point P(Vec2 v)
    {
        var s = view.WorldToScreen(v);
        return new Point(s.X, s.Y);
    }

    /// <summary>Entero a la vista. El papel del rollo, pegado a la izquierda: a la derecha queda la bobina de la que sale.</summary>
    private void FitNow()
    {
        fitted = true;
        var (left, top, right, bottom) = (RulerPx + 18, RulerPx + 18, onRoll ? SpoolPx + 52 : 18, 66.0);
        var (w, h) = (Math.Max(ActualWidth - left - right, 20), Math.Max(ActualHeight - top - bottom, 20));
        view.FitTo(box.Min, box.Max, w, h, 0);
        view.OffsetPx += new Vec2(left, top);
        if (onRoll) view.OffsetPx += new Vec2(left - P(box.Min).X, 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(DialogParts.Res("SegmentBackBrush"), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (ink is null || ActualWidth < 80 || ActualHeight < 80) return;
        if (empty)
        {
            var nothing = Text(Nothing, 14, DialogParts.Res("MutedTextBrush"));
            dc.DrawText(nothing, new Point((ActualWidth - nothing.Width) / 2, (ActualHeight - nothing.Height) / 2));
            return;
        }
        if (!fitted) FitNow();
        if (onRoll) DrawRoll(dc);
        else
            foreach (var t in tiles)
            {
                var rect = TileRect(t);
                dc.DrawRectangle(Shade, null, Rect.Offset(rect, 2, 3));
            }
        if (!onRoll)
            foreach (var t in tiles) dc.DrawRectangle(Brushes.White, null, TileRect(t));

        dc.PushTransform(PlotInk.Map(P(Vec2.Zero), view.PixelsPerMm));
        dc.PushOpacity(0.75);
        foreach (var (fill, shape) in fills) dc.DrawGeometry(fill, null, shape);
        dc.Pop();
        dc.Pop();
        // De lejos lo escrito no se lee: en su lugar, el nombre y la talla de cada dibujo en letra de pantalla.
        var far = 7 * view.PixelsPerMm < 6;
        ink.Draw(dc, P(Vec2.Zero), view.PixelsPerMm, 1.2, smallest: far ? double.MaxValue : 4);
        if (far) foreach (var piece in pieces) DrawName(dc, piece);
        DrawTileEdges(dc);
        if (pointed is { } hot) DrawPointed(dc, hot);
        DrawRulers(dc);
    }

    // ---------- Papel ----------

    /// <summary>El papel saliendo de la bobina: hasta la línea de corte es lo que se gasta; lo de detrás sigue en el rollo.</summary>
    private void DrawRoll(DrawingContext dc)
    {
        var (from, to) = (P(new Vec2(box.Min.X, box.Max.Y)), P(new Vec2(box.Max.X, box.Min.Y)));
        var spool = Math.Max(to.X + 26, ActualWidth - SpoolPx - 14);
        dc.DrawRectangle(Shade, null, new Rect(from.X + 2, from.Y + 4, spool - from.X, to.Y - from.Y));
        dc.DrawRectangle(Brushes.White, new Pen(PaperEdge, 1), new Rect(from, new Point(spool + 4, to.Y)));
        // Lo que no se gasta, apagado.
        dc.DrawRectangle(Solid(ThemeManager.IsDark ? 0x66304050u : 0x14304050u), null, new Rect(to.X, from.Y, Math.Max(0, spool - to.X), to.Y - from.Y));

        // La bobina, con su tubo asomando por los dos lados.
        var body = new Rect(spool, from.Y - 7, SpoolPx, to.Y - from.Y + 14);
        dc.DrawRoundedRectangle(Solid(0xFF7C8793), null, new Rect(spool + 9, body.Top - 9, SpoolPx - 18, body.Height + 18), 3, 3);
        var round = new LinearGradientBrush(
            [new(Color.FromRgb(0xB4, 0xBE, 0xC8), 0), new(Color.FromRgb(0xF7, 0xF9, 0xFB), 0.35), new(Color.FromRgb(0xE3, 0xE8, 0xED), 0.65), new(Color.FromRgb(0xA6, 0xB1, 0xBC), 1)], new Point(0, 0), new Point(1, 0));
        dc.DrawRoundedRectangle(round, new Pen(Solid(0xFF9AA5B1), 1), body, 4, 4);

        // Por dónde se corta.
        var accent = DialogParts.Res("AccentBrush");
        dc.DrawLine(new Pen(accent, 1.5) { DashStyle = new DashStyle([5, 3], 0) }, new Point(to.X, from.Y - 10), new Point(to.X, to.Y + 10));
        var text = Text($"{Units.Format(box.Max.X - box.Min.X)} {Units.Symbol}", 12, DialogParts.Res("OnAccentBrush"), Strong);
        var x = Math.Min(to.X + 6, spool - text.Width - 16);
        if (x < to.X + 2) return;
        dc.DrawRoundedRectangle(accent, null, new Rect(x, to.Y - text.Height - 14, text.Width + 12, text.Height + 6), 4, 4);
        dc.DrawText(text, new Point(x + 6, to.Y - text.Height - 11));
    }

    private Rect TileRect(PrintTile t) => new(P(t.Origin), P(t.Origin + new Vec2(t.WidthMm, t.HeightMm)));

    /// <summary>Dónde acaba cada hoja y su número, en el orden en que salen de la impresora.</summary>
    private void DrawTileEdges(DrawingContext dc)
    {
        var accent = DialogParts.Res("AccentBrush");
        var edge = new Pen(accent, 1) { DashStyle = new DashStyle([4, 3], 0) };
        foreach (var t in tiles) dc.DrawRectangle(null, edge, TileRect(t));
        // La franja que se repite en dos hojas: por ahí se pegan.
        dc.PushOpacity(0.14);
        for (var i = 0; i < tiles.Count; i++)
            for (var j = i + 1; j < tiles.Count; j++)
            {
                var shared = Rect.Intersect(TileRect(tiles[i]), TileRect(tiles[j]));
                if (!shared.IsEmpty && shared.Width > 0.5 && shared.Height > 0.5) dc.DrawRectangle(accent, null, shared);
            }
        dc.Pop();
        for (var i = 0; i < tiles.Count; i++)
        {
            var rect = TileRect(tiles[i]);
            if (rect.Width < 34) continue;
            var inside = PaperPage.OverlapMm * view.PixelsPerMm + 6;
            var number = Text((i + 1).ToString(CultureInfo.InvariantCulture), 11, DialogParts.Res("OnAccentBrush"), Strong);
            var badge = new Rect(rect.Left + inside, rect.Top + inside, Math.Max(18, number.Width + 10), 18);
            dc.DrawRoundedRectangle(accent, null, badge, 9, 9);
            dc.DrawText(number, new Point(badge.Left + (badge.Width - number.Width) / 2, badge.Top + (badge.Height - number.Height) / 2));
        }
    }

    // ---------- Nombres y reglas ----------

    private static FormattedText Text(string text, double size, Brush brush, Typeface? face = null) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face ?? Font, size, brush, 1);

    private void DrawName(DrawingContext dc, PlotPiece piece)
    {
        if (piece.Written is { } written && DrawWritten(dc, piece, written)) return;
        var text = Text(piece.Text, 11.5, LabelInk, Strong);
        var room = (piece.Max.X - piece.Min.X) * view.PixelsPerMm - 12;
        var across = text.Width;
        if (across > room)
        {
            // No cabe en una línea: la talla, debajo del nombre.
            var cut = piece.Text.LastIndexOf(' ');
            if (cut > 0) text = Text(piece.Text[..cut] + "\n" + piece.Text[(cut + 1)..], 11.5, LabelInk, Strong);
            if (room < text.Width || 1.5 * text.Height > (piece.Max.Y - piece.Min.Y) * view.PixelsPerMm) return;
            (text.MaxTextWidth, text.TextAlignment, across) = (room, TextAlignment.Center, room);
        }
        var at = P(piece.Cuts.Count > 0 ? Polygon.Centroid(piece.Cuts[0].Outline) : (piece.Min + piece.Max) * 0.5);
        var back = new Rect(at.X - text.Width / 2 - 5, at.Y - text.Height / 2 - 1, text.Width + 10, text.Height + 2);
        dc.DrawRoundedRectangle(LabelBack, null, back, 4, 4);
        dc.DrawText(text, new Point(at.X - across / 2, back.Y + 1));
    }

    /// <summary>Lo que se va a escribir, tan grande como quepa. Devuelve si ha cabido.</summary>
    private bool DrawWritten(DrawingContext dc, PlotPiece piece, string written)
    {
        if (written.Length == 0) return true;
        foreach (var size in new[] { 11.5, 10, 9, 8 })
        {
            var text = Text(written, size, LabelInk, Strong);
            if (text.Width + 12 > (piece.Max.X - piece.Min.X) * view.PixelsPerMm || text.Height > 0.8 * (piece.Max.Y - piece.Min.Y) * view.PixelsPerMm) continue;
            var at = P(Polygon.Centroid(piece.Cuts[0].Outline));
            var width = text.Width;
            text.TextAlignment = TextAlignment.Center;
            dc.DrawRoundedRectangle(LabelBack, null, new Rect(at.X - width / 2 - 5, at.Y - text.Height / 2 - 1, width + 10, text.Height + 2), 4, 4);
            dc.DrawText(text, new Point(at.X, at.Y - text.Height / 2));
            return true;
        }
        return false;
    }

    /// <summary>El dibujo que está bajo el ratón: marcado, con lo que ocupa.</summary>
    private void DrawPointed(DrawingContext dc, PlotPiece piece)
    {
        var accent = DialogParts.Res("AccentBrush");
        var rect = new Rect(P(piece.Min), P(piece.Max));
        dc.DrawRectangle(null, new Pen(accent, 1.5), rect);
        var text = Text($"{piece.Text}: {Units.Format(piece.Max.X - piece.Min.X)} × {Units.Format(piece.Max.Y - piece.Min.Y)} {Units.Symbol}", 12, DialogParts.Res("OnAccentBrush"));
        var x = Math.Clamp(rect.Left, RulerPx + 4, Math.Max(RulerPx + 4, ActualWidth - text.Width - 16));
        var y = Math.Max(rect.Top - text.Height - 8, RulerPx + 4);
        dc.DrawRoundedRectangle(accent, null, new Rect(x, y, text.Width + 12, text.Height + 5), 4, 4);
        dc.DrawText(text, new Point(x + 6, y + 2));
    }

    /// <summary>Reglas en la unidad de la app, con el cero en la esquina del papel.</summary>
    private void DrawRulers(DrawingContext dc)
    {
        var (back, line, label) = (DialogParts.Res("CardBrush"), new Pen(DialogParts.Res("MutedTextBrush"), 1), DialogParts.Res("MutedTextBrush"));
        var mmPerUnit = Units.Symbol == "mm" ? 1.0 : 10.0;
        var step = new[] { 1.0, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000 }.FirstOrDefault(s => s * mmPerUnit * view.PixelsPerMm >= 46, 20000);
        var small = step * mmPerUnit / 5;
        dc.DrawRectangle(back, null, new Rect(0, 0, ActualWidth, RulerPx));
        dc.DrawRectangle(back, null, new Rect(0, 0, RulerPx, ActualHeight));
        var origin = P(box.Min);
        dc.PushClip(new RectangleGeometry(new Rect(RulerPx, 0, Math.Max(0, ActualWidth - RulerPx), RulerPx)));
        for (var i = (int)Math.Ceiling((RulerPx - origin.X) / (small * view.PixelsPerMm)); origin.X + i * small * view.PixelsPerMm < ActualWidth; i++)
        {
            var x = Math.Round(origin.X + i * small * view.PixelsPerMm) + 0.5;
            var big = i % 5 == 0;
            dc.DrawLine(line, new Point(x, big ? 13 : 19), new Point(x, RulerPx));
            if (big) dc.DrawText(Text((i / 5 * step).ToString("0", CultureInfo.InvariantCulture), 10, label), new Point(x + 3, 3));
        }
        dc.Pop();
        dc.PushClip(new RectangleGeometry(new Rect(0, RulerPx, RulerPx, Math.Max(0, ActualHeight - RulerPx))));
        for (var i = (int)Math.Ceiling((origin.Y - ActualHeight) / (small * view.PixelsPerMm)); origin.Y - i * small * view.PixelsPerMm > RulerPx; i++)
        {
            var y = Math.Round(origin.Y - i * small * view.PixelsPerMm) + 0.5;
            var big = i % 5 == 0;
            dc.DrawLine(line, new Point(big ? 13 : 19, y), new Point(RulerPx, y));
            if (!big) continue;
            var text = Text((i / 5 * step).ToString("0", CultureInfo.InvariantCulture), 10, label);
            dc.PushTransform(new RotateTransform(-90, 3, y - 3));
            dc.DrawText(text, new Point(3, y - 3));
            dc.Pop();
        }
        dc.Pop();
        dc.DrawRectangle(back, null, new Rect(0, 0, RulerPx, RulerPx));
        var unit = Text(Units.Symbol, 10, label);
        dc.DrawText(unit, new Point((RulerPx - unit.Width) / 2, (RulerPx - unit.Height) / 2));
        var edge = new Pen(DialogParts.Res("CardBorderBrush"), 1);
        dc.DrawLine(edge, new Point(0, RulerPx + 0.5), new Point(ActualWidth, RulerPx + 0.5));
        dc.DrawLine(edge, new Point(RulerPx + 0.5, 0), new Point(RulerPx + 0.5, ActualHeight));
    }

    // ---------- Ratón ----------

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        view.ZoomAt(new Vec2(p.X, p.Y), e.Delta > 0 ? 1.2 : 1 / 1.2);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            Fit();
            return;
        }
        grabbed = e.GetPosition(this);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (grabbed is { } from)
        {
            view.Pan(new Vec2(p.X - from.X, p.Y - from.Y));
            grabbed = p;
            InvalidateVisual();
            return;
        }
        PointAt(p);
    }

    /// <summary>Marca el dibujo que haya ahí.</summary>
    internal void PointAt(Point p)
    {
        if (empty) return;
        var at = view.ScreenToWorld(new Vec2(p.X, p.Y));
        var hit = p.X < RulerPx || p.Y < RulerPx ? null : pieces.FirstOrDefault(d => d.Cuts.Any(c => Polygon.Contains(c.Outline, at)));
        if (hit == pointed) return;
        pointed = hit;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (pointed is null) return;
        pointed = null;
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        grabbed = null;
        ReleaseMouseCapture();
    }
}
