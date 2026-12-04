using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.15.1: la misma regla de escalado en varios puntos a la vez.</summary>
public class GradeManyTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public GradeManyTests() => stack = new UndoStack(doc);

    private int Point(double x, double y)
    {
        var c = new AddPointCommand(new Vec2(x, y));
        stack.Execute(c);
        return c.CreatedId;
    }

    private static readonly Vec2[] Steps = [new(5, 0), new(5, 0), new(10, 2), new(10, 2)];

    [Fact]
    public void Pone_la_regla_en_todos_y_se_deshace_de_una_vez()
    {
        var a = Point(0, 0);
        var b = Point(100, 0);
        var c = Point(50, 80);
        stack.Execute(new SetGradeCommand(c, [new(1, 1), new(1, 1), new(1, 1), new(1, 1)]));

        stack.Execute(new SetGradesCommand([a, b, c], Steps));
        foreach (var id in new[] { a, b, c }) Assert.Equal(Steps, doc.FindPoint(id)!.Grade!.ToArray());
        Assert.Equal(new Vec2(110, 2), doc.GradedPosition(doc.FindPoint(b)!, 3));

        stack.Undo();
        Assert.Null(doc.FindPoint(a)!.Grade);
        Assert.Null(doc.FindPoint(b)!.Grade);
        Assert.Equal(new Vec2(1, 1), doc.FindPoint(c)!.Grade![0]);
    }

    [Fact]
    public void Quitar_la_regla_de_varios()
    {
        var a = Point(0, 0);
        var b = Point(100, 0);
        stack.Execute(new SetGradesCommand([a, b], Steps));
        stack.Execute(new SetGradesCommand([a, b], null));
        Assert.Null(doc.FindPoint(a)!.Grade);
        Assert.Null(doc.FindPoint(b)!.Grade);
    }

    [Fact]
    public void Regla_no_valida_no_toca_ningun_punto()
    {
        var a = Point(0, 0);
        var b = Point(100, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetGradesCommand([a, b], [new(1, 0)])));
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetGradesCommand([a, 9999], Steps)));
        Assert.Null(doc.FindPoint(a)!.Grade);
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetGradesCommand([], Steps)));
    }
}
