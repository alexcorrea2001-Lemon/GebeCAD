using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Output;
using GebeCAD.Core.View;

namespace GebeCAD.App.Drawing;

/// <summary>Nombre de un dibujo, dónde va su centro y su ancho (mm).</summary>
internal readonly record struct PlotName(string Text, Vec2 At, double WidthMm);

/// <summary>El papel tal como va a salir (0.41): el rollo del plotter o las hojas que se pegan. Rueda para acercar y arrastrar para mover.</summary>
internal sealed class PlotPreview : FrameworkElement
{
    private static readonly Typeface Font = new("Segoe UI");
    private readonly ViewTransform view = new();
    private PlotInk? ink;
    private Rect? roll;
    private IReadOnlyList<PrintTile> tiles = [];
    private IReadOnlyList<PlotName> names = [];
    private (Vec2 Min, Vec2 Max) box;
    private bool fitted;
    private Point? grabbed;

    public PlotPreview()
    {
        ClipToBounds = true;
        Cursor = Cursors.SizeAll;
    }

    /// <summary>Enseña un rollo (de <paramref name="paperMm"/> de ancho, o el justo) o unas hojas.</summary>
    public void Show(PlotSheet sheet, double? paperMm, IReadOnlyList<PrintTile> sheets, IReadOnlyList<PlotName> labels)
    {
        var before = box;
        ink = new PlotInk(sheet);
        (tiles, names) = (sheets, labels);
        var (min, max) = sheet.Bounds;
        roll = null;
        if (sheets.Count > 0) box = (new Vec2(sheets.Min(t => t.Origin.X), sheets.Min(t => t.Origin.Y)), new Vec2(sheets.Max(t => t.Origin.X + t.WidthMm), sheets.Max(t => t.Origin.Y + t.HeightMm)));
        else
        {
            // El papel empieza donde empieza el dibujo; si hay algo por debajo de cero (los datos al pie), entra también.
            var bottom = Math.Min(0, min.Y);
            box = paperMm is double w ? (new Vec2(min.X, bottom), new Vec2(max.X, bottom + w)) : (min, max);
            roll = new Rect(new Point(box.Min.X, box.Min.Y), new Point(box.Max.X, box.Max.Y));
            box = (box.Min, new Vec2(box.Max.X, Math.Max(box.Max.Y, max.Y)));
        }
        if (box != before) fitted = false;
        InvalidateVisual();
    }

    public void Fit()
    {
        fitted = false;
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        fitted = false;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(DialogParts.Res("SegmentBackBrush"), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (ink is null || ActualWidth < 40 || ActualHeight < 40) return;
        if (!fitted)
        {
            view.FitTo(box.Min, box.Max, ActualWidth, ActualHeight, 24);
            fitted = true;
        }
        Point P(Vec2 v) => view.WorldToScreen(v) is var s ? new Point(s.X, s.Y) : default;
        var edge = new Pen(Brushes.Silver, 1);
        if (roll is Rect r) dc.DrawRectangle(Brushes.White, edge, new Rect(P(new Vec2(r.Left, r.Top)), P(new Vec2(r.Right, r.Bottom))));
        foreach (var t in tiles) dc.DrawRectangle(Brushes.White, null, TileRect(t));
        // De lejos lo escrito no se lee: en su lugar, el nombre y la talla de cada dibujo en letra de pantalla.
        var far = 7 * view.PixelsPerMm < 6;
        ink.Draw(dc, P(Vec2.Zero), view.PixelsPerMm, 1.2, smallest: far ? double.MaxValue : 4);
        if (far)
            foreach (var name in names)
            {
                var text = new FormattedText(name.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, Brushes.Black, 1);
                if (text.Width > name.WidthMm * view.PixelsPerMm) continue;
                var at = P(name.At);
                var where = new Rect(at.X - text.Width / 2 - 2, at.Y - text.Height / 2, text.Width + 4, text.Height);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF)), null, where);
                dc.DrawText(text, new Point(where.X + 2, where.Y));
            }
        // Dónde corta cada hoja, con su número, por encima del dibujo.
        var cut = new Pen(new SolidColorBrush(Color.FromRgb(0x5B, 0x8D, 0xEF)), 1) { DashStyle = new DashStyle([4, 3], 0) };
        for (var i = 0; i < tiles.Count; i++)
        {
            var rect = TileRect(tiles[i]);
            dc.DrawRectangle(null, cut, rect);
            if (rect.Width < 26) continue;
            var number = new FormattedText((i + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, cut.Brush, 1);
            var skip = PaperPage.OverlapMm * view.PixelsPerMm;
            dc.DrawText(number, new Point(rect.Left + skip + 4, rect.Top + skip + 2));
        }

        Rect TileRect(PrintTile t) => new(P(t.Origin), P(t.Origin + new Vec2(t.WidthMm, t.HeightMm)));
    }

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
        if (grabbed is not { } from) return;
        var p = e.GetPosition(this);
        view.Pan(new Vec2(p.X - from.X, p.Y - from.Y));
        grabbed = p;
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        grabbed = null;
        ReleaseMouseCapture();
    }
}
