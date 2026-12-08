using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.17 #18: el escalado se mantiene al cortar una línea y el punto de intersección lleva su regla.</summary>
public class IntersectionGradeTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public IntersectionGradeTests() => stack = new UndoStack(doc);

    private LineEntity Line(Vec2 a, Vec2 b)
    {
        var c = Construct.Line((null, a), (null, b));
        stack.Execute(c);
        return doc.LineOf(c.CreatedLineIds[0]);
    }

    private Vec2[] Steps(Vec2 each) => Enumerable.Repeat(each, doc.Sizes.StepCount).ToArray();

    [Fact]
    public void El_cruce_sigue_siendo_el_cruce_en_todas_las_tallas()
    {
        Assert.True(doc.Sizes.StepCount >= 2);
        var horizontal = Line(new Vec2(0, 0), new Vec2(100, 0));
        var vertical = Line(new Vec2(50, -50), new Vec2(50, 50));
        // La vertical se mueve 10 mm a la derecha por talla; la horizontal sube 5 mm por talla.
        stack.Execute(new SetGradesCommand([vertical.StartPointId, vertical.EndPointId], Steps(new Vec2(10, 0))));
        stack.Execute(new SetGradesCommand([horizontal.StartPointId, horizontal.EndPointId], Steps(new Vec2(0, 5))));

        var cross = Construct.Intersection(doc, doc.LineOf(horizontal.Id), doc.LineOf(vertical.Id), new Vec2(50, 0));
        stack.Execute(cross);

        var point = doc.PointOf(cross.CreatedPointIds[0]);
        Assert.NotNull(point.Grade);
        Assert.All(point.Grade!, s => Assert.True(s.NearlyEquals(new Vec2(10, 5), 1e-6), $"Paso {s}"));
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var sized = doc.ForSize(k);
            var hit = Polyline.Intersections(sized.LinePolyline(sized.LineOf(horizontal.Id)), sized.LinePolyline(sized.LineOf(vertical.Id))).Single();
            Assert.True(doc.GradedPosition(point, k).NearlyEquals(hit, 1e-6), $"Talla {k}");
        }
    }

    [Fact]
    public void Sin_escalado_en_las_lineas_el_cruce_no_escala()
    {
        var a = Line(new Vec2(0, 0), new Vec2(100, 0));
        var b = Line(new Vec2(50, -50), new Vec2(50, 50));
        var cross = Construct.Intersection(doc, a, b, new Vec2(50, 0));
        stack.Execute(cross);
        Assert.Null(doc.PointOf(cross.CreatedPointIds[0]).Grade);
    }

    [Fact]
    public void Al_cortar_una_linea_el_punto_nuevo_mantiene_el_escalado()
    {
        var line = Line(new Vec2(0, 0), new Vec2(100, 0));
        stack.Execute(new SetGradeCommand(line.EndPointId, Steps(new Vec2(20, 0))));
        stack.Execute(LineEdits.Split(doc, line.Id, true, 25));
        var cut = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(25, 0), 1e-9));
        Assert.NotNull(cut.Grade);
        Assert.All(cut.Grade!, s => Assert.True(s.NearlyEquals(new Vec2(5, 0), 1e-6), $"Paso {s}"));
    }
}
