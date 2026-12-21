using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.27: arco por inicio, centro y fin. El segundo punto que se señala es el centro (confirmado el 21 dic).</summary>
public class ArcStartCenterTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public ArcStartCenterTests() => stack = new UndoStack(doc);

    [Fact]
    public void El_segundo_punto_es_el_centro()
    {
        // Empieza en (100, 0), centro en el origen, un cuarto de vuelta antihorario: acaba en (0, 100).
        var cmd = Construct.ArcStartCenter((null, new Vec2(100, 0)), new Vec2(0, 0), 90);
        stack.Execute(cmd);
        var poly = doc.LinePolyline(doc.LineOf(cmd.CreatedLineIds[0]));
        Assert.True(poly[0].NearlyEquals(new Vec2(100, 0), 1e-6));
        Assert.True(poly[^1].NearlyEquals(new Vec2(0, 100), 1e-6));
        Assert.All(poly, p => Assert.Equal(100, p.Length, 1));
    }

    [Fact]
    public void Horario_con_giro_negativo()
    {
        var cmd = Construct.ArcStartCenter((null, new Vec2(0, 50)), new Vec2(0, 0), -90);
        stack.Execute(cmd);
        var poly = doc.LinePolyline(doc.LineOf(cmd.CreatedLineIds[0]));
        Assert.True(poly[^1].NearlyEquals(new Vec2(50, 0), 1e-6));
    }

    [Fact]
    public void Empieza_en_el_punto_que_ya_existe()
    {
        var add = new AddGeometryCommand([new Vec2(100, 0), new Vec2(200, 0)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], "x");
        stack.Execute(add);
        var startId = add.CreatedPointIds[0];
        var before = doc.Points.Count;
        var cmd = Construct.ArcStartCenter((startId, new Vec2(100, 0)), new Vec2(0, 0), 45);
        stack.Execute(cmd);
        Assert.Equal(startId, doc.LineOf(cmd.CreatedLineIds[0]).StartPointId);
        Assert.DoesNotContain(doc.Points.Skip(before), p => p.Position.NearlyEquals(new Vec2(100, 0), 1e-6));
    }

    [Fact]
    public void Centro_en_el_inicio_da_error() =>
        Assert.Throws<ArgumentException>(() => Construct.ArcStartCenter((null, new Vec2(5, 5)), new Vec2(5, 5), 90));
}
