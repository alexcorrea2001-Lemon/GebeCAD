using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.17 #20: curva de 2 puntos con la flecha (lo que se abomba en el centro) con ratón o con valor.</summary>
public class Curve2PointsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public Curve2PointsTests() => stack = new UndoStack(doc);

    [Theory]
    [InlineData(30)]
    [InlineData(-30)]
    public void La_flecha_es_lo_que_se_abomba_en_el_centro(double bulge)
    {
        var command = Construct.Curve2Points((null, new Vec2(0, 0)), (null, new Vec2(200, 0)), bulge);
        stack.Execute(command);
        var line = doc.LineOf(command.CreatedLineIds[0]);
        Assert.Equal(LineKind.Curve, line.Kind);
        var poly = doc.LinePolyline(line);
        // Positiva a la izquierda del sentido de inicio a fin (aquí, hacia arriba).
        var peak = bulge > 0 ? poly.Max(p => p.Y) : poly.Min(p => p.Y);
        Assert.Equal(bulge, peak, 0);
        Assert.Contains(poly, p => p.NearlyEquals(new Vec2(100, bulge), 1e-6));
    }

    [Fact]
    public void Sin_flecha_es_una_recta()
    {
        var command = Construct.Curve2Points((null, new Vec2(0, 0)), (null, new Vec2(200, 0)), 0);
        stack.Execute(command);
        Assert.Equal(LineKind.Straight, doc.LineOf(command.CreatedLineIds[0]).Kind);
    }

    [Fact]
    public void Con_el_raton_la_flecha_es_la_distancia_a_la_cuerda()
    {
        Assert.Equal(25, Construct.BulgeOf(new Vec2(0, 0), new Vec2(200, 0), new Vec2(40, 25)), 9);
        Assert.Equal(-25, Construct.BulgeOf(new Vec2(0, 0), new Vec2(200, 0), new Vec2(40, -25)), 9);
        Assert.True(Construct.BulgePoint(new Vec2(0, 0), new Vec2(0, 100), 10).NearlyEquals(new Vec2(-10, 50)));
    }

    [Fact]
    public void Desde_un_punto_existente_lo_usa()
    {
        var p = new AddPointCommand(new Vec2(0, 0));
        stack.Execute(p);
        var command = Construct.Curve2Points((p.CreatedId, new Vec2(0, 0)), (null, new Vec2(100, 0)), 10);
        stack.Execute(command);
        Assert.Equal(p.CreatedId, doc.LineOf(command.CreatedLineIds[0]).StartPointId);
    }

    [Fact]
    public void Mismo_sitio_no_vale()
    {
        var e = Assert.Throws<ArgumentException>(() => Construct.Curve2Points((null, new Vec2(5, 5)), (null, new Vec2(5, 5)), 10));
        Assert.Contains("dos sitios distintos", e.Message);
    }

    // ---------- Libre: pasa por donde esté el ratón (0.53) ----------

    [Theory]
    [InlineData(40, 60)]    // descentrada
    [InlineData(150, -30)]  // al otro lado
    [InlineData(-30, 50)]   // más allá del inicio
    [InlineData(260, 10)]   // más allá del final
    public void Libre_pasa_por_el_sitio(double x, double y)
    {
        var command = Construct.CurveThrough((null, new Vec2(0, 0)), (null, new Vec2(200, 0)), new Vec2(x, y));
        stack.Execute(command);
        var line = doc.LineOf(command.CreatedLineIds[0]);
        Assert.Equal(LineKind.Curve, line.Kind);
        Assert.Equal(3, line.PointIds.Count);
        Assert.True(Polyline.Closest(doc.LinePolyline(line), new Vec2(x, y)).Distance < 1e-6);
        Assert.Equal([new Vec2(0, 0), new Vec2(x, y), new Vec2(200, 0)], doc.LineVertices(line));
    }

    [Fact]
    public void Libre_sobre_la_recta_es_una_recta()
    {
        var command = Construct.CurveThrough((null, new Vec2(0, 0)), (null, new Vec2(200, 0)), new Vec2(60, 0));
        stack.Execute(command);
        Assert.Equal(LineKind.Straight, doc.LineOf(command.CreatedLineIds[0]).Kind);
    }

    [Fact]
    public void Libre_en_una_punta_no_vale() =>
        Assert.Contains("punta", Assert.Throws<ArgumentException>(() => Construct.CurveThrough((null, new Vec2(0, 0)), (null, new Vec2(200, 0)), new Vec2(200, 0))).Message);
}
