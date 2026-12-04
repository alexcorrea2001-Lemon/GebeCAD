using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: pliegues y fruncidos viajan con la pieza.</summary>
public class PleatGatherTravelTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;

    /// <summary>Media falda 200 × 300 con un pliegue (solo marcado) y un fruncido en el bajo.</summary>
    public PleatGatherTravelTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 200, 300);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = create.CreatedId;
        stack.Execute(Pleats.Create(doc, piece, new Vec2(100, 0), new Vec2(100, 300), PleatKind.Knife, PleatReach.EdgeToEdge, 10, null, null, PleatSide.TowardFixed, markOnly: true));
        stack.Execute(Gathers.Create(doc, piece, new Vec2(0, 300), new Vec2(200, 300), 150, 100, null, null, false, false));
    }

    private PieceEntity Piece => doc.PieceOf(piece);

    [Fact]
    public void Mover_conserva_las_marcas()
    {
        var (pleats, gathers) = (Piece.Pleats, Piece.Gathers);
        stack.Execute(PieceMoves.Move(doc, piece, new Vec2(50, 0)));
        stack.Execute(PieceMoves.Flip(doc, piece, true, false));
        Assert.Equal(pleats, Piece.Pleats);
        Assert.Equal(gathers, Piece.Gathers);
    }

    [Fact]
    public void Desdoblar_duplica_pliegue_y_fruncido()
    {
        var left = doc.Lines.Single(l => Piece.UsesLine(l.Id) && doc.LinePolyline(l).All(p => Math.Abs(p.X) < 1e-9)).Id;
        stack.Execute(PieceEdits.Unfold(doc, piece, left));
        Assert.Equal(2, Piece.Pleats.Count);
        Assert.Equal(2, Piece.Gathers.Count);
        Assert.All(Piece.Gathers, g => Assert.True(doc.GatherFits(Piece, g)));
        Assert.All(Piece.Gathers, g => Assert.Equal(200, doc.GatherLength(Piece, g), 6));
    }

    [Fact]
    public void Pieza_espejo_lleva_pliegue_y_fruncido()
    {
        var axis = Construct.Line((null, new Vec2(400, -100)), (null, new Vec2(400, 500)));
        stack.Execute(axis);
        stack.Execute(PieceEdits.Mirror(doc, piece, axis.CreatedLineIds[0]));
        var copy = doc.Pieces.Single(p => p.Id != piece);
        Assert.Single(copy.Pleats);
        var gather = Assert.Single(copy.Gathers);
        Assert.True(doc.GatherFits(copy, gather));
        Assert.Equal(200, doc.GatherLength(copy, gather), 6);
    }

    [Fact]
    public void Cortar_deja_cada_marca_en_su_parte()
    {
        var cut = Construct.Line((null, new Vec2(-10, 150)), (null, new Vec2(210, 150)));
        stack.Execute(cut);
        stack.Execute(PieceEdits.Cut(doc, piece, cut.CreatedLineIds[0], 10));
        Assert.Single(doc.Pieces.SelectMany(p => p.Gathers.Where(g => doc.GatherFits(p, g))));
    }
}
