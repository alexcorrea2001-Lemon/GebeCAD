using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class PointEditsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PointEditsTests() => stack = new UndoStack(doc);

    private int P(double x, double y)
    {
        var c = new AddPointCommand(new Vec2(x, y));
        stack.Execute(c);
        return c.CreatedId;
    }

    [Fact]
    public void MovePoints_mueve_todos()
    {
        int[] ids = [P(0, 0), P(10, 0), P(0, 10)];
        stack.Execute(PointEdits.MovePoints(doc, ids, new Vec2(1, 2)));
        Assert.True(doc.FindPoint(ids[2])!.Position.NearlyEquals(new(1, 12)));
        stack.Undo();
        Assert.True(doc.FindPoint(ids[2])!.Position.NearlyEquals(new(0, 10)));
        Assert.Throws<ArgumentException>(() => PointEdits.MovePoints(doc, [], new Vec2(1, 2)));
    }

    [Fact]
    public void Align_sobre_horizontal()
    {
        var a = P(0, 5);
        var b = P(100, 5);
        int[] ids = [P(20, 9), P(50, -3), P(80, 5.5)];
        stack.Execute(PointEdits.Align(doc, a, b, [.. ids, a]));
        Assert.All(ids, id => Assert.Equal(5, doc.FindPoint(id)!.Position.Y, 9));
        Assert.Equal(20, doc.FindPoint(ids[0])!.Position.X, 9);
        Assert.True(doc.FindPoint(a)!.Position.NearlyEquals(new(0, 5)));
    }

    [Fact]
    public void Align_con_referencias_coincidentes_se_rechaza()
    {
        var a = P(0, 5);
        var b = P(0, 5);
        Assert.Throws<ArgumentException>(() => PointEdits.Align(doc, a, b, [P(1, 1)]));
    }
}
