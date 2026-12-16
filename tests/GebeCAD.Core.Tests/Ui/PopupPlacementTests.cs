using GebeCAD.Core.Geometry;
using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class PopupPlacementTests
{
    private const double W = 200, H = 120, AreaW = 1000, AreaH = 800, Gap = PopupPlacement.Gap;

    private static bool Covers(Vec2 topLeft, Vec2 p) =>
        p.X >= topLeft.X && p.X <= topLeft.X + W && p.Y >= topLeft.Y && p.Y <= topLeft.Y + H;

    [Fact]
    public void Sin_linea_empezada_sale_arriba_a_la_derecha_sin_tapar_el_cursor()
    {
        var at = PopupPlacement.Place(new Vec2(500, 400), null, W, H, AreaW, AreaH);
        Assert.Equal(new Vec2(500 + Gap, 400 - Gap - H), at);
    }

    [Fact]
    public void Sale_del_lado_contrario_a_la_linea_que_se_dibuja()
    {
        // La línea viene de arriba a la izquierda: el recuadro va abajo a la derecha, más allá del final.
        var cursor = new Vec2(500, 400);
        var at = PopupPlacement.Place(cursor, new Vec2(300, 300), W, H, AreaW, AreaH);
        Assert.Equal(new Vec2(500 + Gap, 400 + Gap), at);
        for (var t = 0.0; t <= 1; t += 0.05) Assert.False(Covers(at, new Vec2(300 + 200 * t, 300 + 100 * t)));

        // Viene de abajo a la derecha: arriba a la izquierda.
        at = PopupPlacement.Place(cursor, new Vec2(700, 600), W, H, AreaW, AreaH);
        Assert.Equal(new Vec2(500 - Gap - W, 400 - Gap - H), at);
    }

    [Fact]
    public void Si_no_cabe_se_da_la_vuelta_y_no_se_sale_del_lienzo()
    {
        var at = PopupPlacement.Place(new Vec2(950, 30), null, W, H, AreaW, AreaH);
        Assert.Equal(new Vec2(950 - Gap - W, 30 + Gap), at);
        at = PopupPlacement.Place(new Vec2(5, 5), new Vec2(100, 100), 2000, 2000, AreaW, AreaH);
        Assert.True(at.X >= 0 && at.Y >= 0);
    }
}
