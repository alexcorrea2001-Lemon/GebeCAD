using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.View;

public class ScreenPathTests
{
    [Fact]
    public void De_lejos_quita_puntos_sin_que_se_note()
    {
        var view = new ViewTransform();
        view.ZoomAt(Vec2.Zero, 0.3 / view.PixelsPerMm);
        Vec2[] arc = [.. Enumerable.Range(0, 401).Select(i => new Vec2(200 * Math.Cos(i * Math.PI / 400), 200 * Math.Sin(i * Math.PI / 400)))];
        var path = ScreenPath.Of(arc, view);
        Assert.True(path.Count < 90, $"{path.Count} puntos");
        Assert.Equal(view.WorldToScreen(arc[0]), path[0]);
        Assert.Equal(view.WorldToScreen(arc[^1]), path[^1]);
        foreach (var p in arc) Assert.True(Polyline.Closest(path, view.WorldToScreen(p)).Distance < 0.1);
    }

    [Fact]
    public void Las_esquinas_se_quedan_aunque_esten_muy_juntas()
    {
        var view = new ViewTransform();
        view.ZoomAt(Vec2.Zero, 0.3 / view.PixelsPerMm);
        Vec2[] steps = [new(0, 0), new(100, 0), new(100, 5), new(200, 5)];
        Assert.Equal(4, ScreenPath.Of(steps, view).Count);
        Assert.Single(ScreenPath.Of([new Vec2(1, 1)], view));
        Assert.Equal(2, ScreenPath.Of([new Vec2(1, 1), new Vec2(1, 1)], view).Count);
    }
}
