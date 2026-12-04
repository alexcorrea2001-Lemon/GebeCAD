using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

/// <summary>0.16: margen con un pliegue plano doblado (plegado en acordeón).</summary>
public class SeamFoldTests
{
    /// <summary>
    /// Pieza con un pliegue plano de 2 cm de profundidad ya abierto (4 cm de tela en x = 100…140). El borde de arriba
    /// tiene pendiente <paramref name="slopeDeg"/>; la parte de la derecha está desplazada 40 mm.
    /// </summary>
    private static (IReadOnlyList<IReadOnlyList<Vec2>> Edges, double[] Seams, SeamFold Fold) Knife(double slopeDeg, Affine2? close = null)
    {
        var t = Math.Tan(slopeDeg * Math.PI / 180);
        var yM = 100 + t * 100;
        var yR = 100 + t * 200;
        Vec2[] pts = [new(0, 0), new(100, 0), new(140, 0), new(240, 0), new(240, yR), new(140, yM), new(100, yM), new(0, 100)];
        var edges = Enumerable.Range(0, 8).Select(i => (IReadOnlyList<Vec2>)[pts[i], pts[(i + 1) % 8]]).ToArray();
        var fold = new SeamFold(5, 5, [(new Vec2(140, 0), new Vec2(140, yM)), (new Vec2(120, 0), new Vec2(120, yM))],
            close ?? Affine2.Translation(new Vec2(40, 0)), TowardPrev: true);
        return (edges, Enumerable.Repeat(10.0, 8).ToArray(), fold);
    }

    [Fact]
    public void Borde_recto_y_perpendicular_da_un_margen_recto()
    {
        var (edges, seams, fold) = Knife(0);
        var cut = SeamOutline.Build(edges, seams, null, [fold]);
        Assert.All(cut.Where(p => p.X > 90 && p.X < 150 && p.Y > 100), p => Assert.Equal(110, p.Y, 6));
    }

    [Fact]
    public void Borde_inclinado_cada_capa_plegada_cae_sobre_el_margen_cerrado()
    {
        var (edges, seams, fold) = Knife(10);
        var cut = SeamOutline.Build(edges, seams, null, [fold]);
        var t = Math.Tan(10 * Math.PI / 180);
        var zone = cut.Where(p => p.X >= 100 - 1e-9 && p.X <= 140 + 1e-9 && p.Y > 100).ToArray();
        Assert.NotEmpty(zone);
        foreach (var p in zone)
        {
            var folded = p.X >= 120 ? 280 - p.X : p.X + 40; // capa de fuera reflejada en x = 140; la de dentro, trasladada
            Assert.Equal(100 + t * (folded - 40) + 10 / Math.Cos(10 * Math.PI / 180), p.Y, 6);
        }
        Assert.Contains(cut, p => Math.Abs(p.X - 120) < 1e-6 && p.Y > 131);
    }

    [Fact]
    public void Plegado_que_no_cierra_no_hace_tejado()
    {
        var (edges, seams, fold) = Knife(10, Affine2.Translation(new Vec2(30, 0)));
        Assert.Equal(SeamOutline.Build(edges, seams), SeamOutline.Build(edges, seams, null, [fold]));
    }
}
