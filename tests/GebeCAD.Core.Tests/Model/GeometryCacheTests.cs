using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>
/// La geometría derivada (curvas muestreadas, contornos con margen, tallas) se guarda para no
/// recalcularla en cada repintado, y se renueva en cuanto cambia el documento.
/// </summary>
public class GeometryCacheTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly AddGeometryCommand rect;
    private readonly int pieceId;

    public GeometryCacheTests()
    {
        stack = new UndoStack(doc);
        rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var piece = new CreatePieceCommand(Contours.FindAt(doc, new Vec2(50, 50))!);
        stack.Execute(piece);
        pieceId = piece.CreatedId;
    }

    private LineEntity Line(int i) => doc.FindLine(rect.CreatedLineIds[i])!;
    private PieceEntity Piece => doc.FindPiece(pieceId)!;

    [Fact]
    public void RepeatedReads_ReuseTheSameResult()
    {
        Assert.Same(doc.LinePolyline(Line(0)), doc.LinePolyline(Line(0)));
        Assert.Same(doc.PieceCutLine(Piece), doc.PieceCutLine(Piece));
        Assert.Same(doc.PieceSewLine(Piece), doc.PieceSewLine(Piece));
        Assert.Same(doc.ForSize(0), doc.ForSize(0));
    }

    [Fact]
    public void MovingAPoint_RenewsLinesAndPieces_AndUndoRestores()
    {
        var corner = rect.CreatedPointIds[2];
        var before = doc.PieceCutLine(Piece);
        var lengthBefore = doc.LineLength(Line(1));

        stack.Execute(new MovePointCommand(corner, new Vec2(0, 50)));
        Assert.NotSame(before, doc.PieceCutLine(Piece));
        Assert.Equal(lengthBefore + 50, doc.LineLength(Line(1)), 9);

        stack.Undo();
        Assert.Equal(lengthBefore, doc.LineLength(Line(1)), 9);
        Assert.Equal(Polygon.Perimeter(before), Polygon.Perimeter(doc.PieceCutLine(Piece)), 9);
    }

    [Fact]
    public void ChangingTheSeam_RenewsTheCutLine()
    {
        var perimeter = Polygon.Perimeter(doc.PieceCutLine(Piece));
        stack.Execute(new SetSeamCommand(pieceId, 0, 30));
        Assert.NotEqual(perimeter, Polygon.Perimeter(doc.PieceCutLine(Piece)));
        stack.Undo();
        Assert.Equal(perimeter, Polygon.Perimeter(doc.PieceCutLine(Piece)), 9);
    }

    [Fact]
    public void GradeRule_RenewsTheSizes_AndUndoRestores()
    {
        var corner = rect.CreatedPointIds[2];
        var last = doc.Sizes.Count - 1;
        var basePos = doc.FindPoint(corner)!.Position;
        Assert.Equal(basePos, doc.ForSize(last).FindPoint(corner)!.Position);

        var steps = Enumerable.Repeat(new Vec2(10, 0), doc.Sizes.StepCount).ToArray();
        stack.Execute(new SetGradeCommand(corner, steps));
        var expected = doc.GradedPosition(doc.FindPoint(corner)!, last);
        Assert.NotEqual(basePos, expected);
        Assert.Equal(expected, doc.ForSize(last).FindPoint(corner)!.Position);

        stack.Undo();
        Assert.Equal(basePos, doc.ForSize(last).FindPoint(corner)!.Position);
    }

    [Fact]
    public void ChangingTheSizeTable_RenewsTheSizes()
    {
        stack.Execute(new SetSizeTableCommand(["S", "M", "L"], 1));
        Assert.Equal(["S", "M", "L"], doc.ForSize(2).Sizes.Names);
    }

    [Fact]
    public void DragPreview_DoesNotTouchTheCachedSizes()
    {
        var corner = rect.CreatedPointIds[2];
        var cached = doc.ForSize(doc.Sizes.BaseIndex);
        var preview = doc.WithPointAt(corner, new Vec2(500, 500));
        Assert.NotSame(cached, preview);
        Assert.Equal(new Vec2(100, 200), doc.ForSize(doc.Sizes.BaseIndex).FindPoint(corner)!.Position);
        Assert.Equal(new Vec2(100, 200), doc.FindPoint(corner)!.Position);
    }

    [Fact]
    public void DeletingALine_ForgetsIt()
    {
        stack.Execute(new DeletePieceCommand(pieceId));
        var id = rect.CreatedLineIds[0];
        stack.Execute(new DeleteLineCommand(id));
        Assert.Null(doc.FindLine(id));
        stack.Undo();
        Assert.Equal(100, doc.LineLength(doc.FindLine(id)!), 9);
    }

    [Fact]
    public void Bounds_IncludeTheSeamAllowance()
    {
        stack.Execute(new SetSeamCommand(pieceId, 0, 30));
        var (min, max) = doc.Bounds()!.Value;
        var cut = doc.PieceCutLine(Piece);
        Assert.Equal(cut.Min(p => p.X), min.X, 9);
        Assert.Equal(cut.Min(p => p.Y), min.Y, 9);
        Assert.Equal(cut.Max(p => p.X), max.X, 9);
        Assert.Equal(cut.Max(p => p.Y), max.Y, 9);
        Assert.True(min.X < 0 || min.Y < 0 || max.X > 100 || max.Y > 200, "El margen debe ampliar los límites.");
    }

    [Fact]
    public void Bounds_OfAnEmptyDocument_IsNull() => Assert.Null(new PatternDocument().Bounds());
}
