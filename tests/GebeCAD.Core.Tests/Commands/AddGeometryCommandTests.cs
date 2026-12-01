using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class AddGeometryCommandTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public AddGeometryCommandTests() => stack = new UndoStack(doc);

    private int Point(double x, double y)
    {
        var c = new AddPointCommand(new Vec2(x, y));
        stack.Execute(c);
        return c.CreatedId;
    }

    private string Content() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Name}:{p.Position}")) + "|" + string.Join(";", doc.Lines);

    private static (LineKind, IReadOnlyList<VertexRef>) L(LineKind k, params VertexRef[] v) => (k, v);

    [Fact]
    public void Rectangle_Creates4Points4Lines_UndoRestoresExactly()
    {
        Point(500, 500);
        var before = Content();
        var cmd = new AddGeometryCommand(
            [new(0, 0), new(100, 0), new(100, 200), new(0, 200)],
            [
                L(LineKind.Straight, VertexRef.New(0), VertexRef.New(1)),
                L(LineKind.Straight, VertexRef.New(1), VertexRef.New(2)),
                L(LineKind.Straight, VertexRef.New(2), VertexRef.New(3)),
                L(LineKind.Straight, VertexRef.New(3), VertexRef.New(0)),
            ], "Rectángulo");
        stack.Execute(cmd);
        Assert.Equal(5, doc.Points.Count);
        Assert.Equal(4, doc.Lines.Count);
        Assert.Equal(4, cmd.CreatedPointIds.Count);
        Assert.Equal(600, doc.Lines.Sum(doc.LineLength), 9);
        stack.Undo();
        Assert.Equal(before, Content()); // el contador de ids no retrocede a propósito
        stack.Redo();
        Assert.Equal(4, doc.Lines.Count);
    }

    [Fact]
    public void Curve_UsesExistingPoints()
    {
        var a = Point(0, 0);
        var b = Point(50, 30);
        var c = Point(100, 0);
        stack.Execute(new AddGeometryCommand([], [L(LineKind.Curve, VertexRef.Existing(a), VertexRef.Existing(b), VertexRef.Existing(c))], "Curva"));
        var line = Assert.Single(doc.Lines);
        Assert.Equal(LineKind.Curve, line.Kind);
        Assert.Equal([a, b, c], line.PointIds);
        Assert.True(doc.LineLength(line) > 2 * Math.Sqrt(50 * 50 + 30 * 30));
    }

    [Fact]
    public void InvalidVertex_NothingChanges()
    {
        var a = Point(0, 0);
        var before = GbcSerializer.Serialize(doc);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddGeometryCommand(
            [new(10, 10)], [L(LineKind.Straight, VertexRef.Existing(a), VertexRef.Existing(999))], "x")));
        Assert.Equal(before, GbcSerializer.Serialize(doc));
        Assert.False(stack.CanUndo && doc.Points.Count != 1);
    }

    [Fact]
    public void CurveWithTwoPoints_Throws() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddGeometryCommand(
            [new(0, 0), new(1, 1)], [L(LineKind.Curve, VertexRef.New(0), VertexRef.New(1))], "x")));

    [Fact]
    public void StraightWithThreePoints_Throws() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddGeometryCommand(
            [new(0, 0), new(1, 1), new(2, 0)], [L(LineKind.Straight, VertexRef.New(0), VertexRef.New(1), VertexRef.New(2))], "x")));

    [Fact]
    public void StraightDuplicate_Throws()
    {
        var a = Point(0, 0);
        var b = Point(10, 0);
        stack.Execute(new AddLineCommand(a, b));
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddGeometryCommand(
            [], [L(LineKind.Straight, VertexRef.Existing(b), VertexRef.Existing(a))], "x")));
    }

    [Fact]
    public void RepeatedConsecutiveVertex_Throws()
    {
        var a = Point(0, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddGeometryCommand(
            [new(5, 5), new(9, 0)], [L(LineKind.Curve, VertexRef.Existing(a), VertexRef.Existing(a), VertexRef.New(1))], "x")));
    }

    [Fact]
    public void NewPointOutOfLimits_Throws() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddGeometryCommand([new(2e9, 0)], [], "x")));

    [Fact]
    public void MovePoint_CurveLengthChanges()
    {
        var a = Point(0, 0);
        var b = Point(50, 10);
        var c = Point(100, 0);
        stack.Execute(new AddGeometryCommand([], [L(LineKind.Curve, VertexRef.Existing(a), VertexRef.Existing(b), VertexRef.Existing(c))], "Curva"));
        var before = doc.LineLength(doc.Lines[0]);
        stack.Execute(new MovePointCommand(b, new Vec2(0, 40)));
        Assert.True(doc.LineLength(doc.Lines[0]) > before + 10);
    }

    [Fact]
    public void DeletePoint_RemovesCurve()
    {
        var a = Point(0, 0);
        var b = Point(50, 10);
        var c = Point(100, 0);
        stack.Execute(new AddGeometryCommand([], [L(LineKind.Curve, VertexRef.Existing(a), VertexRef.Existing(b), VertexRef.Existing(c))], "Curva"));
        stack.Execute(new DeletePointCommand(b));
        Assert.Empty(doc.Lines);
        stack.Undo();
        Assert.Equal([a, b, c], Assert.Single(doc.Lines).PointIds);
    }

    [Fact]
    public void NewPoints_AvailableBeforeExecuting_ForPreview()
    {
        var c = new AddGeometryCommand([new(1, 2), new(3, 4)], [], "x");
        Assert.Equal([new Vec2(1, 2), new Vec2(3, 4)], c.NewPoints);
        Assert.Empty(doc.Points);
    }

    [Fact]
    public void LinePolyline_StraightIsTwoPoints()
    {
        var a = Point(0, 0);
        var b = Point(10, 0);
        stack.Execute(new AddLineCommand(a, b));
        Assert.Equal(2, doc.LinePolyline(doc.Lines[0]).Count);
    }
}
