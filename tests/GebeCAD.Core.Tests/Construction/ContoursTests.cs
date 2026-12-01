using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class ContoursTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly AddGeometryCommand rect;

    public ContoursTests()
    {
        stack = new UndoStack(doc);
        rect = Construct.Rectangle(Vec2.Zero, 100, 100);
        stack.Execute(rect);
    }

    [Fact]
    public void ClickInsideRectangle_FindsItsFourLines()
    {
        var ids = Contours.FindAt(doc, new Vec2(30, 60));
        Assert.Equal(rect.CreatedLineIds.OrderBy(i => i), ids!.OrderBy(i => i));
    }

    [Fact]
    public void ClickOutside_Null() => Assert.Null(Contours.FindAt(doc, new Vec2(300, 60)));

    [Fact]
    public void Diagonal_SplitsIntoTriangles()
    {
        var diag = Construct.Line((rect.CreatedPointIds[0], Vec2.Zero), (rect.CreatedPointIds[2], new Vec2(100, 100)));
        stack.Execute(diag);
        var ids = Contours.FindAt(doc, new Vec2(80, 20))!;
        Assert.Equal(3, ids.Count);
        Assert.Contains(diag.CreatedLineIds[0], ids);
        Assert.Contains(rect.CreatedLineIds[0], ids);
        Assert.Contains(rect.CreatedLineIds[1], ids);
    }

    [Fact]
    public void SpurInside_IsIgnored()
    {
        var spur = Construct.Line((rect.CreatedPointIds[0], Vec2.Zero), (null, new Vec2(50, 40)));
        stack.Execute(spur);
        var ids = Contours.FindAt(doc, new Vec2(80, 80))!;
        Assert.Equal(rect.CreatedLineIds.OrderBy(i => i), ids.OrderBy(i => i));
        stack.Execute(new CreatePieceCommand(ids));
    }

    [Fact]
    public void CurveAndStraight_HalfMoon()
    {
        var c = Construct.Curve([(null, new Vec2(300, 0)), (null, new Vec2(350, 60)), (null, new Vec2(400, 0))]);
        stack.Execute(c);
        var line = Construct.Line((c.CreatedPointIds[0], new Vec2(300, 0)), (c.CreatedPointIds[2], new Vec2(400, 0)));
        stack.Execute(line);
        var ids = Contours.FindAt(doc, new Vec2(350, 20))!;
        Assert.Equal(2, ids.Count);
        stack.Execute(new CreatePieceCommand(ids));
        Assert.Single(doc.Pieces);
    }
}
