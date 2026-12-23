using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: el borde sin los bultos que dejan los reflejos, y los piquetes cortados en el papel.</summary>
public class OutlineCleanerTests
{
    private static Vec2[] Box(params Vec2[] along) => [new(0, 0), .. along, new(300, 0), new(300, 200), new(0, 200)];

    [Fact]
    public void Un_bulto_en_un_lado_recto_se_quita()
    {
        var clean = OutlineCleaner.Clean(Box(new(120, 0), new(122, -3), new(150, -3.4), new(153, 0)));
        Assert.Empty(clean.Notches);
        Assert.Equal(136, Assert.Single(clean.Smoothed).X, 6.0);
        Assert.True(clean.Outline.Min(p => p.Y) > -0.3, $"{clean.Outline.Min(p => p.Y)}");
        Assert.Equal(300 * 200, Math.Abs(Polygon.SignedArea(clean.Outline)), 40.0);
    }

    [Fact]
    public void Un_corte_en_uve_es_un_piquete()
    {
        var clean = OutlineCleaner.Clean(Box(new(100, 0), new(103, 5), new(106, 0)));
        var notch = Assert.Single(clean.Notches);
        Assert.True(notch.DistanceTo(new Vec2(103, 0)) < 1, $"{notch}");
        Assert.Empty(clean.Smoothed);
        Assert.True(clean.Outline.Where(p => p.X is > 20 and < 280 && p.Y < 100).Max(p => p.Y) < 0.3);
    }

    [Fact]
    public void Las_esquinas_las_curvas_y_las_pestanas_se_quedan()
    {
        Vec2[] arc = [.. Enumerable.Range(1, 40).Select(i => new Vec2(300 - (110 * Math.Sin(i * Math.PI / 82)), 200 - (110 * (1 - Math.Cos(i * Math.PI / 82)))))];
        // Una pestaña de 12 mm de alto es de la pieza.
        Vec2[] ring = [new(0, 0), new(100, 0), new(100, -12), new(140, -12), new(140, 0), new(300, 0), new(300, 200), .. arc, new(190, 40), new(0, 40)];
        var clean = OutlineCleaner.Clean(ring);
        Assert.Empty(clean.Notches);
        Assert.Empty(clean.Smoothed);
        Assert.Equal(Math.Abs(Polygon.SignedArea(ring)), Math.Abs(Polygon.SignedArea(clean.Outline)), 60.0);
    }
}
