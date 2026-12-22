using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

public class GradingTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public GradingTests() => stack = new UndoStack(doc);

    private int Point(double x, double y)
    {
        var c = new AddPointCommand(new Vec2(x, y));
        stack.Execute(c);
        return c.CreatedId;
    }

    private static Vec2[] Steps(params (double X, double Y)[] s) => s.Select(v => new Vec2(v.X, v.Y)).ToArray();

    [Fact]
    public void DefaultSizes_36To44_Base40()
    {
        Assert.Equal(["36", "38", "40", "42", "44"], doc.Sizes.Names);
        Assert.Equal(2, doc.Sizes.BaseIndex);
    }

    [Fact]
    public void Cumulative_AboveAndBelowBase()
    {
        var p = Point(100, 100);
        stack.Execute(new SetGradeCommand(p, Steps((1, 0), (2, 0), (3, 10), (4, 0))));
        Assert.Equal(new Vec2(97, 100), doc.GradedPosition(doc.FindPoint(p)!, 0));
        Assert.Equal(new Vec2(98, 100), doc.GradedPosition(doc.FindPoint(p)!, 1));
        Assert.Equal(new Vec2(100, 100), doc.GradedPosition(doc.FindPoint(p)!, 2));
        Assert.Equal(new Vec2(103, 110), doc.GradedPosition(doc.FindPoint(p)!, 3));
        Assert.Equal(new Vec2(107, 110), doc.GradedPosition(doc.FindPoint(p)!, 4));
    }

    [Fact]
    public void NoRule_DoesNotMove()
    {
        var p = Point(5, 6);
        Assert.Equal(new Vec2(5, 6), doc.GradedPosition(doc.FindPoint(p)!, 4));
    }

    [Fact]
    public void ForSize_LineLengthChanges()
    {
        var a = Point(0, 0);
        var b = Point(100, 0);
        stack.Execute(new AddLineCommand(a, b));
        stack.Execute(new SetGradeCommand(b, Steps((5, 0), (5, 0), (5, 0), (5, 0))));
        var big = doc.ForSize(4);
        Assert.Equal(110, big.LineLength(big.Lines[0]), 9);
        Assert.Equal(90, doc.ForSize(0).LineLength(doc.ForSize(0).Lines[0]), 9);
        Assert.Equal(100, doc.LineLength(doc.Lines[0]), 9);
    }

    [Fact]
    public void ForSize_PieceStillBuilds()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 100);
        stack.Execute(rect);
        var piece = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(piece);
        stack.Execute(new SetGradeCommand(rect.CreatedPointIds[2], Steps((10, 10), (10, 10), (10, 10), (10, 10))));
        var big = doc.ForSize(4);
        var sew = big.PieceSewLine(big.FindPiece(piece.CreatedId)!);
        Assert.True(Math.Abs(Polygon.SignedArea(sew)) > 10000);
        Assert.NotEmpty(big.PieceCutLine(big.FindPiece(piece.CreatedId)!));
    }

    [Fact]
    public void SetSizes_ResizesRules()
    {
        var p = Point(0, 0);
        stack.Execute(new SetGradeCommand(p, Steps((1, 0), (2, 0), (3, 0), (4, 0))));
        stack.Execute(new SetSizeTableCommand(["34", "36", "38", "40", "42", "44", "46"], 3));
        var grade = doc.FindPoint(p)!.Grade!;
        Assert.Equal(6, grade.Count);
        // Cada salto sigue siendo el de sus tallas (0.36); los nuevos repiten el de al lado.
        Assert.Equal(Steps((1, 0), (1, 0), (2, 0), (3, 0), (4, 0), (4, 0)), grade);
        stack.Execute(new SetSizeTableCommand(["S", "M"], 0));
        Assert.Equal(Steps((1, 0)), doc.FindPoint(p)!.Grade);
        stack.Undo();
        stack.Undo();
        Assert.Equal(4, doc.FindPoint(p)!.Grade!.Count);
        Assert.Equal(2, doc.Sizes.BaseIndex);
    }

    [Theory]
    [InlineData(new[] { "36", "36" }, 0)]
    [InlineData(new[] { "36", " " }, 0)]
    [InlineData(new string[0], 0)]
    [InlineData(new[] { "36", "38" }, 2)]
    public void SetSizes_Invalid_Throws(string[] names, int baseIndex) =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetSizeTableCommand(names, baseIndex)));

    [Fact]
    public void SetGrade_WrongCount_Throws()
    {
        var p = Point(0, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetGradeCommand(p, Steps((1, 0)))));
    }

    [Fact]
    public void SetGrade_Null_RemovesRule_AndUndo()
    {
        var p = Point(0, 0);
        stack.Execute(new SetGradeCommand(p, Steps((1, 0), (1, 0), (1, 0), (1, 0))));
        stack.Execute(new SetGradeCommand(p, null));
        Assert.Null(doc.FindPoint(p)!.Grade);
        stack.Undo();
        Assert.NotNull(doc.FindPoint(p)!.Grade);
    }

    [Fact]
    public void CopyGrade_FlipX()
    {
        var a = Point(0, 0);
        var b = Point(10, 0);
        stack.Execute(new SetGradeCommand(a, Steps((1, 2), (3, 4), (5, 6), (7, 8))));
        stack.Execute(new CopyGradeCommand(a, b, flipX: true, flipY: false));
        Assert.Equal(Steps((-1, 2), (-3, 4), (-5, 6), (-7, 8)), doc.FindPoint(b)!.Grade);
    }

    [Fact]
    public void CopyGrade_ToItself_Throws()
    {
        var a = Point(0, 0);
        stack.Execute(new SetGradeCommand(a, Steps((1, 2), (3, 4), (5, 6), (7, 8))));
        Assert.Throws<ArgumentException>(() => stack.Execute(new CopyGradeCommand(a, a, false, false)));
    }

    [Fact]
    public void CopyGrade_FromPointWithoutRule_Throws()
    {
        var a = Point(0, 0);
        var b = Point(1, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(new CopyGradeCommand(a, b, false, false)));
    }
}
