using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.View;

/// <summary>0.26 nota 5: el nombre de la pieza no se monta sobre la flecha del hilo ni sobre «HILO».</summary>
public class PieceLabelTests
{
    private static double DistanceToRect(Vec2 a, Vec2 b, Vec2 topLeft, double w, double h)
    {
        // Distancia más corta entre el tramo a-b y el rectángulo (0 si se tocan), muestreando el tramo.
        var best = double.MaxValue;
        for (var i = 0; i <= 400; i++)
        {
            var p = a + (b - a) * (i / 400.0);
            var dx = Math.Max(Math.Max(topLeft.X - p.X, 0), p.X - (topLeft.X + w));
            var dy = Math.Max(Math.Max(topLeft.Y - p.Y, 0), p.Y - (topLeft.Y + h));
            best = Math.Min(best, Math.Sqrt(dx * dx + dy * dy));
        }
        return best;
    }

    [Fact]
    public void Hilo_vertical_por_el_centro_el_nombre_va_al_otro_lado_de_HILO()
    {
        // Como en la captura: hilo vertical que pasa por el centro de la pieza.
        var (center, a, b) = (new Vec2(400, 300), new Vec2(400, 150), new Vec2(400, 450));
        var at = PieceLabel.Place(center, a, b, 60, 18);
        Assert.True(DistanceToRect(a, b, at, 60, 18) >= PieceLabel.Clearance - 1e-6, $"Pisa el hilo: {at}");
        var side = PieceLabel.GrainTextSide(a, b);
        var labelCenter = at + new Vec2(30, 9);
        Assert.True((labelCenter - center).Dot(side) < 0, "Tiene que ir al lado contrario del rótulo «HILO»");
        Assert.InRange(labelCenter.Y, 290, 310);
    }

    [Fact]
    public void Hilo_horizontal_el_nombre_sube_o_baja()
    {
        var (center, a, b) = (new Vec2(400, 300), new Vec2(250, 300), new Vec2(550, 300));
        var at = PieceLabel.Place(center, a, b, 60, 18);
        Assert.True(DistanceToRect(a, b, at, 60, 18) >= PieceLabel.Clearance - 1e-6);
        Assert.InRange(at.X + 30, 390, 410);
    }

    [Fact]
    public void Hilo_inclinado_tampoco_lo_pisa()
    {
        var (center, a, b) = (new Vec2(400, 300), new Vec2(300, 400), new Vec2(500, 200));
        var at = PieceLabel.Place(center, a, b, 80, 32);
        Assert.True(DistanceToRect(a, b, at, 80, 32) >= PieceLabel.Clearance - 1e-6);
    }

    [Fact]
    public void Hilo_lejos_el_nombre_se_queda_en_el_centro()
    {
        var at = PieceLabel.Place(new Vec2(400, 300), new Vec2(100, 100), new Vec2(100, 200), 60, 18);
        Assert.Equal(new Vec2(370, 291), at);
    }

    [Fact]
    public void Sin_hilo_el_nombre_se_queda_en_el_centro() =>
        Assert.Equal(new Vec2(370, 291), PieceLabel.Place(new Vec2(400, 300), new Vec2(400, 300), new Vec2(400, 300), 60, 18));

    [Fact]
    public void El_nombre_se_aparta_de_las_lineas_de_dentro()
    {
        Vec2[] across = [new(-100, 10), new(200, 10)];
        var at = PieceLabel.Avoid(new Vec2(0, 0), 80, 30, [across]);
        Assert.Equal(0, at.X);
        // Hacia abajo se mueve menos que hacia arriba.
        Assert.InRange(at.Y, 13, 15);
        Assert.Equal(new Vec2(0, 0), PieceLabel.Avoid(new Vec2(0, 0), 80, 5, [across]));
        Assert.Equal(new Vec2(0, 0), PieceLabel.Avoid(new Vec2(0, 0), 80, 30, []));
    }
}
