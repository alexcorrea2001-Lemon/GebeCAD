using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.17 #17: línea con desplazamiento X/Y desde un punto sobre otra línea.</summary>
public class OffsetLineTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int reference;

    /// <summary>Línea de referencia de (0, 0) a (400, 0).</summary>
    public OffsetLineTests()
    {
        stack = new UndoStack(doc);
        var line = Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(400, 0)));
        stack.Execute(line);
        reference = line.CreatedLineIds[0];
    }

    [Theory]
    [InlineData(false, false, 130, 80)]
    [InlineData(true, false, 70, 80)]
    [InlineData(false, true, 130, -40)]
    [InlineData(true, true, 70, -40)]
    public void Los_valores_escritos_con_inversion_de_signo(bool invertX, bool invertY, double x, double y) =>
        Assert.Equal(new Vec2(x, y), Construct.OffsetEnd(new Vec2(100, 20), 30, 60, new Vec2(999, 999), invertX, invertY));

    [Fact]
    public void Campo_vacio_lo_decide_el_raton()
    {
        var mouse = new Vec2(250, -70);
        Assert.Equal(mouse, Construct.OffsetEnd(new Vec2(100, 0), null, null, mouse, true, true));
        Assert.Equal(new Vec2(130, -70), Construct.OffsetEnd(new Vec2(100, 0), 30, null, mouse, false, false));
        Assert.Equal(new Vec2(250, -60), Construct.OffsetEnd(new Vec2(100, 0), null, 60, mouse, false, true));
    }

    [Fact]
    public void Crea_la_linea_desde_el_clic_y_parte_la_referencia()
    {
        var before = doc.Lines.Count;
        stack.Execute(Construct.OffsetLine((null, new Vec2(150, 0), reference), new Vec2(150, 0) + new Vec2(-30, 120)));
        // La referencia se parte en el clic (2 líneas) y sale la línea nueva.
        Assert.Equal(before + 2, doc.Lines.Count);
        var created = doc.Lines.Single(l => doc.LineVertices(l).Any(p => p.NearlyEquals(new Vec2(120, 120), 1e-9)));
        var ends = doc.LineVertices(created);
        Assert.Contains(ends, p => p.NearlyEquals(new Vec2(150, 0), 1e-9));
        var shared = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(150, 0), 1e-9));
        Assert.Equal(3, doc.Lines.Count(l => l.Uses(shared.Id)));
        stack.Undo();
        Assert.Equal(before, doc.Lines.Count);
    }

    [Fact]
    public void Desde_un_punto_existente_no_parte_nada()
    {
        var start = doc.LineOf(reference).EndPointId;
        stack.Execute(Construct.OffsetLine((start, new Vec2(400, 0), null), new Vec2(400, 50)));
        Assert.Equal(2, doc.Lines.Count);
        Assert.Equal(2, doc.Lines.Count(l => l.Uses(start)));
    }

    [Fact]
    public void Sin_desplazamiento_no_vale()
    {
        var e = Assert.Throws<ArgumentException>(() => Construct.OffsetLine((null, new Vec2(150, 0), reference), new Vec2(150, 0)));
        Assert.Contains("desplazamiento", e.Message);
    }

    [Fact]
    public void Distancia_y_angulo_del_desplazamiento()
    {
        var (distance, angle) = Construct.OffsetMeasure(new Vec2(0, 0), new Vec2(30, -40));
        Assert.Equal(50, distance, 9);
        Assert.Equal(-53.130102, angle, 5);
    }
}
