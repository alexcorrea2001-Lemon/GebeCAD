using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.View;

public class ViewTransformTests
{
    [Fact]
    public void Initial_IsRealSizeAt96Dpi() => Assert.Equal(96 / 25.4, new ViewTransform().PixelsPerMm, 12);

    [Fact]
    public void RoundTrip_ScreenWorld()
    {
        var v = new ViewTransform { OffsetPx = new Vec2(300, 400) };
        v.ZoomAt(new Vec2(10, 10), 3.7);
        var w = new Vec2(12.34, -56.78);
        Assert.True(v.ScreenToWorld(v.WorldToScreen(w)).NearlyEquals(w));
    }

    [Fact]
    public void YAxisInverted()
    {
        var v = new ViewTransform { OffsetPx = new Vec2(0, 500) };
        Assert.True(v.WorldToScreen(new Vec2(0, 10)).Y < v.WorldToScreen(new Vec2(0, 0)).Y);
    }

    [Fact]
    public void ZoomAt_KeepsCursorPointFixed()
    {
        var v = new ViewTransform { OffsetPx = new Vec2(100, 600) };
        var cursor = new Vec2(250, 175);
        var before = v.ScreenToWorld(cursor);
        v.ZoomAt(cursor, 1.2);
        Assert.True(v.ScreenToWorld(cursor).NearlyEquals(before));
    }

    [Fact]
    public void Zoom_Clamped()
    {
        var v = new ViewTransform();
        v.ZoomAt(Vec2.Zero, 1e12);
        Assert.Equal(ViewTransform.MaxPixelsPerMm, v.PixelsPerMm);
        v.ZoomAt(Vec2.Zero, 1e-12);
        Assert.Equal(ViewTransform.MinPixelsPerMm, v.PixelsPerMm);
    }

    [Fact]
    public void Pan_MovesOffset()
    {
        var v = new ViewTransform();
        var w = v.ScreenToWorld(new Vec2(50, 50));
        v.Pan(new Vec2(10, -5));
        Assert.True(v.ScreenToWorld(new Vec2(60, 45)).NearlyEquals(w));
    }

    [Fact]
    public void ZoomPercent_100AtStart() => Assert.Equal(100.0, new ViewTransform().ZoomPercent, 9);

    [Fact]
    public void FitTo_ShowsWholeBox()
    {
        var v = new ViewTransform();
        v.FitTo(new Vec2(0, 0), new Vec2(1000, 500), viewportWidthPx: 800, viewportHeightPx: 600, marginPx: 20);
        var tl = v.WorldToScreen(new Vec2(0, 500));
        var br = v.WorldToScreen(new Vec2(1000, 0));
        Assert.True(tl.X >= 19.999 && tl.Y >= 19.999 && br.X <= 780.001 && br.Y <= 580.001);
    }
}
