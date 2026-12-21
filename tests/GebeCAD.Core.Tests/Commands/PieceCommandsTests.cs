using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class PieceCommandsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int[] lines;
    private readonly int[] corners;

    public PieceCommandsTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200); // esquinas (0,0) (100,0) (100,200) (0,200)
        stack.Execute(rect);
        lines = rect.CreatedLineIds.ToArray();
        corners = rect.CreatedPointIds.ToArray();
    }

    private PieceEntity Create(params int[] ids)
    {
        var c = new CreatePieceCommand(ids);
        stack.Execute(c);
        return doc.FindPiece(c.CreatedId)!;
    }

    [Fact]
    public void Create_LinesInAnyOrder()
    {
        var piece = Create(lines[2], lines[0], lines[3], lines[1]);
        Assert.Equal(4, piece.Edges.Count);
        Assert.Equal(20000, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(piece))), 6);
    }

    [Fact]
    public void Create_OpenContour_Throws() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new CreatePieceCommand([lines[0], lines[1], lines[2]])));

    [Fact]
    public void Create_ExtraLine_Throws()
    {
        var extra = new AddGeometryCommand([new(50, 50)], [(LineKind.Straight, [VertexRef.Existing(corners[0]), VertexRef.New(0)])], "x");
        stack.Execute(extra);
        Assert.Throws<ArgumentException>(() => stack.Execute(new CreatePieceCommand([.. lines, extra.CreatedLineIds[0]])));
    }

    [Fact]
    public void Create_RepeatedLine_Throws() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new CreatePieceCommand([lines[0], lines[0], lines[1], lines[2], lines[3]])));

    [Fact]
    public void Create_DefaultSeamAndGrain()
    {
        var piece = Create(lines);
        Assert.All(piece.SeamMm, s => Assert.Equal(10, s, 9));
        Assert.Equal(120 * 220, Math.Abs(Polygon.SignedArea(doc.PieceCutLine(piece))), 6);
        // 0.27: el hilo sale horizontal por defecto, por el centro y del 60 % del ancho.
        var sew = doc.PieceSewLine(piece);
        var midY = (sew.Min(p => p.Y) + sew.Max(p => p.Y)) / 2;
        Assert.Equal(midY, piece.GrainStart.Y, 9);
        Assert.Equal(midY, piece.GrainEnd.Y, 9);
        Assert.Equal(60, piece.GrainEnd.X - piece.GrainStart.X, 9);
        Assert.Equal(50, (piece.GrainStart.X + piece.GrainEnd.X) / 2, 9);
        Assert.Equal("Pieza 1", piece.Name);
    }

    [Fact]
    public void SetSeam_OneEdge_And_All()
    {
        var piece = Create(lines);
        stack.Execute(new SetSeamCommand(piece.Id, 0, 20));
        Assert.Equal(20, doc.FindPiece(piece.Id)!.SeamMm[0], 9);
        Assert.Equal(10, doc.FindPiece(piece.Id)!.SeamMm[1], 9);
        stack.Execute(new SetSeamCommand(piece.Id, null, 0));
        Assert.Equal(20000, Math.Abs(Polygon.SignedArea(doc.PieceCutLine(doc.FindPiece(piece.Id)!))), 6);
        stack.Undo();
        stack.Undo();
        Assert.All(doc.FindPiece(piece.Id)!.SeamMm, s => Assert.Equal(10, s, 9));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(2000)]
    public void SetSeam_Invalid_Throws(double mm)
    {
        var piece = Create(lines);
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetSeamCommand(piece.Id, null, mm)));
    }

    [Fact]
    public void AddNotch_OnLine()
    {
        var piece = Create(lines);
        stack.Execute(new AddNotchCommand(piece.Id, lines[0], 30));
        var p = doc.FindPiece(piece.Id)!;
        var (outer, inner) = doc.NotchGeometry(p, Assert.Single(p.Notches));
        Assert.True(outer.NearlyEquals(new Vec2(30, -10)), outer.ToString());
        Assert.True(inner.NearlyEquals(new Vec2(30, -5)), inner.ToString());
    }

    [Fact]
    public void AddNotch_LineNotInPiece_Throws()
    {
        var piece = Create(lines);
        var other = new AddGeometryCommand([new(300, 0), new(400, 0)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], "x");
        stack.Execute(other);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddNotchCommand(piece.Id, other.CreatedLineIds[0], 10)));
    }

    [Fact]
    public void Notch_ClampedWhenLineShrinks()
    {
        var piece = Create(lines);
        stack.Execute(new AddNotchCommand(piece.Id, lines[0], 90));
        stack.Execute(new MovePointCommand(corners[1], new Vec2(-50, 0))); // la línea inferior pasa a medir 50
        var p = doc.FindPiece(piece.Id)!;
        var (outer, _) = doc.NotchGeometry(p, p.Notches[0]);
        Assert.True(outer.X <= 50 + 1e-6 && outer.IsFinite);
    }

    [Fact]
    public void MovePoint_PieceFollows()
    {
        var piece = Create(lines);
        stack.Execute(new MovePointCommand(corners[2], new Vec2(0, 100)));
        Assert.True(Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.FindPiece(piece.Id)!))) > 20000);
    }

    [Fact]
    public void DeleteLine_RemovesPiece_UndoRestores()
    {
        var piece = Create(lines);
        stack.Execute(new DeleteLineCommand(lines[1]));
        Assert.Empty(doc.Pieces);
        stack.Undo();
        Assert.Equal(piece, Assert.Single(doc.Pieces));
    }

    [Fact]
    public void DeletePoint_RemovesPiece_UndoRestores()
    {
        var piece = Create(lines);
        stack.Execute(new DeletePointCommand(corners[0]));
        Assert.Empty(doc.Pieces);
        stack.Undo();
        Assert.Equal(piece, Assert.Single(doc.Pieces));
        Assert.Equal(4, doc.Lines.Count);
    }

    [Fact]
    public void DeletePiece_KeepsLines()
    {
        var piece = Create(lines);
        stack.Execute(new DeletePieceCommand(piece.Id));
        Assert.Empty(doc.Pieces);
        Assert.Equal(4, doc.Lines.Count);
        stack.Undo();
        Assert.Single(doc.Pieces);
    }

    [Fact]
    public void Rename()
    {
        var piece = Create(lines);
        stack.Execute(new RenamePieceCommand(piece.Id, "  Delantero  "));
        Assert.Equal("Delantero", doc.FindPiece(piece.Id)!.Name);
        Assert.Throws<ArgumentException>(() => stack.Execute(new RenamePieceCommand(piece.Id, "   ")));
    }

    [Fact]
    public void SetGrain()
    {
        var piece = Create(lines);
        stack.Execute(new SetGrainCommand(piece.Id, new Vec2(10, 10), new Vec2(90, 10)));
        Assert.Equal(new Vec2(90, 10), doc.FindPiece(piece.Id)!.GrainEnd);
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetGrainCommand(piece.Id, new Vec2(1, 1), new Vec2(1, 1))));
    }

    [Fact]
    public void PieceAt_InsideCutLine()
    {
        var piece = Create(lines);
        Assert.Equal(piece.Id, doc.PieceAt(new Vec2(50, 100))?.Id);
        Assert.Equal(piece.Id, doc.PieceAt(new Vec2(-5, 100))?.Id);
        Assert.Null(doc.PieceAt(new Vec2(500, 100)));
    }
}
