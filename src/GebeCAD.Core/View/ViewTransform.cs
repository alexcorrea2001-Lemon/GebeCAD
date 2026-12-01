using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.View;

/// <summary>
/// Conversión entre el mundo (mm, Y hacia arriba) y la pantalla (píxeles WPF, Y hacia abajo).
/// screen = (OffsetPx.X + x·k, OffsetPx.Y − y·k), con k = PixelsPerMm.
/// </summary>
public sealed class ViewTransform
{
    /// <summary>96 píxeles por pulgada: a este zoom el patrón se ve a tamaño real en un monitor bien calibrado.</summary>
    public const double RealSizePixelsPerMm = 96 / 25.4;
    public const double MinPixelsPerMm = 0.01;
    public const double MaxPixelsPerMm = 1000;

    public double PixelsPerMm { get; private set; } = RealSizePixelsPerMm;

    /// <summary>Posición en pantalla del origen del mundo.</summary>
    public Vec2 OffsetPx { get; set; } = Vec2.Zero;

    public double ZoomPercent => PixelsPerMm / RealSizePixelsPerMm * 100;

    public Vec2 WorldToScreen(Vec2 mm) => new(OffsetPx.X + mm.X * PixelsPerMm, OffsetPx.Y - mm.Y * PixelsPerMm);

    public Vec2 ScreenToWorld(Vec2 px) => new((px.X - OffsetPx.X) / PixelsPerMm, (OffsetPx.Y - px.Y) / PixelsPerMm);

    /// <summary>Amplía o reduce manteniendo fijo el punto del mundo que está bajo el cursor.</summary>
    public void ZoomAt(Vec2 screenPx, double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0) return;
        var anchor = ScreenToWorld(screenPx);
        PixelsPerMm = Math.Clamp(PixelsPerMm * factor, MinPixelsPerMm, MaxPixelsPerMm);
        OffsetPx = new Vec2(screenPx.X - anchor.X * PixelsPerMm, screenPx.Y + anchor.Y * PixelsPerMm);
    }

    public void Pan(Vec2 deltaPx) => OffsetPx += deltaPx;

    /// <summary>Encaja el rectángulo del mundo [min, max] en la ventana, centrado y con margen.</summary>
    public void FitTo(Vec2 min, Vec2 max, double viewportWidthPx, double viewportHeightPx, double marginPx = 20)
    {
        var w = Math.Max(max.X - min.X, 1);
        var h = Math.Max(max.Y - min.Y, 1);
        var availW = Math.Max(viewportWidthPx - 2 * marginPx, 1);
        var availH = Math.Max(viewportHeightPx - 2 * marginPx, 1);
        PixelsPerMm = Math.Clamp(Math.Min(availW / w, availH / h), MinPixelsPerMm, MaxPixelsPerMm);
        var center = new Vec2((min.X + max.X) / 2, (min.Y + max.Y) / 2);
        OffsetPx = new Vec2(viewportWidthPx / 2 - center.X * PixelsPerMm, viewportHeightPx / 2 + center.Y * PixelsPerMm);
    }
}
