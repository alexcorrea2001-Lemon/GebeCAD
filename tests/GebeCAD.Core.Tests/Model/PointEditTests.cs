using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

public class PointEditTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PointEditTests() => stack = new UndoStack(doc);

    [Fact]
    public void WithPointAt_MovesOnlyInTheCopy()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 100);
        stack.Execute(rect);
        var corner = rect.CreatedPointIds[2];
        var preview = doc.WithPointAt(corner, new Vec2(200, 100));
        Assert.Equal(new Vec2(200, 100), preview.FindPoint(corner)!.Position);
        Assert.Equal(new Vec2(100, 100), doc.FindPoint(corner)!.Position);
        Assert.Equal(200, preview.LineLength(preview.FindLine(rect.CreatedLineIds[2])!), 9);
    }

    [Fact]
    public void RenamePoint_TrimsAndUndoes()
    {
        var add = new AddPointCommand(Vec2.Zero);
        stack.Execute(add);
        stack.Execute(new RenamePointCommand(add.CreatedId, "  Cintura  "));
        Assert.Equal("Cintura", doc.FindPoint(add.CreatedId)!.Name);
        stack.Undo();
        Assert.Equal($"P{add.CreatedId}", doc.FindPoint(add.CreatedId)!.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RenamePoint_Empty_Throws(string name)
    {
        var add = new AddPointCommand(Vec2.Zero);
        stack.Execute(add);
        Assert.Throws<ArgumentException>(() => stack.Execute(new RenamePointCommand(add.CreatedId, name)));
    }

    [Fact]
    public void RenamePoint_TooLong_Throws()
    {
        var add = new AddPointCommand(Vec2.Zero);
        stack.Execute(add);
        Assert.Throws<ArgumentException>(() => stack.Execute(new RenamePointCommand(add.CreatedId, new string('a', 201))));
    }
}
