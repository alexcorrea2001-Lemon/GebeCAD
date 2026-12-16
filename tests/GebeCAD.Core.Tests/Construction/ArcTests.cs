using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.20 Arco y circunferencia: por tres puntos, o por centro, radio y ángulos.</summary>
public class ArcTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public ArcTests() => stack = new UndoStack(doc);

    private IReadOnlyList<Vec2> Drawn() => doc.Lines.SelectMany(l => doc.LinePolyline(l)).ToArray();

    private static double WorstError(IEnumerable<Vec2> pts, Vec2 center, double r) => pts.Max(p => Math.Abs(p.DistanceTo(center) - r));

    [Fact]
    public void Arco_por_tres_puntos_pasa_por_ellos_y_es_redondo()
    {
        var (a, b, c) = (new Vec2(100, 0), new Vec2(0, 100), new Vec2(-100, 0));
        stack.Execute(Construct.ArcThrough((null, a), (null, b), (null, c)));
        var pts = Drawn();
        Assert.Contains(pts, p => p.NearlyEquals(a, 1e-6));
        Assert.Contains(pts, p => p.NearlyEquals(c, 1e-6));
        Assert.True(pts.Min(p => p.DistanceTo(b)) < 0.2);
        Assert.True(WorstError(pts, Vec2.Zero, 100) < 0.2);
        Assert.True(pts.All(p => p.Y >= -1e-6)); // va por arriba (por el punto de paso), no por abajo
        stack.Undo();
        Assert.Empty(doc.Lines);
    }

    [Fact]
    public void Tres_puntos_en_linea_no_hacen_arco()
    {
        var e = Assert.Throws<ArgumentException>(() => Construct.ArcThrough((null, Vec2.Zero), (null, new Vec2(50, 0)), (null, new Vec2(100, 0))));
        Assert.Contains("en línea", e.Message);
    }

    [Fact]
    public void Arco_por_centro_radio_y_angulos()
    {
        var center = new Vec2(50, 50);
        stack.Execute(Construct.ArcCenter(center, 80, 0, 90));
        var pts = Drawn();
        Assert.Contains(pts, p => p.NearlyEquals(new Vec2(130, 50), 1e-6));
        Assert.Contains(pts, p => p.NearlyEquals(new Vec2(50, 130), 1e-6));
        Assert.True(WorstError(pts, center, 80) < 0.2);
        Assert.True(pts.All(p => p.X >= 50 - 1e-6 && p.Y >= 50 - 1e-6)); // de 0° a 90° en sentido antihorario
    }

    [Fact]
    public void Arco_que_pasa_por_cero_grados()
    {
        stack.Execute(Construct.ArcCenter(Vec2.Zero, 100, 270, 90)); // de abajo a arriba por la derecha
        Assert.True(Drawn().All(p => p.X >= -1e-6));
    }

    [Fact]
    public void Circunferencia_completa_cerrada()
    {
        stack.Execute(Construct.Circle(Vec2.Zero, 100));
        Assert.Equal(2, doc.Lines.Count);
        var pts = Drawn();
        Assert.True(WorstError(pts, Vec2.Zero, 100) < 0.2);
        // Cerrada: las dos mitades comparten sus dos extremos.
        var ends = doc.Lines.SelectMany(l => new[] { l.StartPointId, l.EndPointId }).ToArray();
        Assert.Equal(2, ends.Distinct().Count());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Radio_no_valido(double r) =>
        Assert.Contains("radio", Assert.Throws<ArgumentException>(() => Construct.Circle(Vec2.Zero, r)).Message);

    [Fact]
    public void Los_puntos_de_dentro_del_arco_no_llevan_rotulo()
    {
        stack.Execute(Construct.ArcCenter(Vec2.Zero, 100, 0, 180));
        var line = Assert.Single(doc.Lines);
        var quiet = doc.QuietPointIds();
        Assert.DoesNotContain(line.StartPointId, quiet);
        Assert.DoesNotContain(line.EndPointId, quiet);
        Assert.All(line.PointIds.Skip(1).SkipLast(1), id => Assert.Contains(id, quiet));
        // Una curva normal de tres puntos sigue con sus rótulos.
        stack.Execute(Construct.Curve([(null, new Vec2(0, 300)), (null, new Vec2(50, 350)), (null, new Vec2(100, 300))]));
        Assert.DoesNotContain(doc.Lines[^1].PointIds[1], doc.QuietPointIds());
    }
}
