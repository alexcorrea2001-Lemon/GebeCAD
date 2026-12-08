using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16.2: arreglos de dibujo y uso.</summary>
public class Fixes0162Tests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public Fixes0162Tests() => stack = new UndoStack(doc);

    private int RectPiece()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "Pieza 1");
        stack.Execute(create);
        return create.CreatedId;
    }

    private int[] Orphans() => doc.Lines.Where(l => !doc.Pieces.Any(p => p.UsesLine(l.Id) || p.UsesInternal(l.Id))).Select(l => l.Id).ToArray();

    [Fact]
    public void Mover_la_pieza_espejo_no_deja_su_dibujo_atras()
    {
        var piece = RectPiece();
        var right = doc.PieceOf(piece).Edges.Select(e => e.LineId)
            .Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X - 100) < 1e-9));
        var original = doc.PieceSewLine(doc.PieceOf(piece)).ToArray();
        stack.Execute(PieceEdits.Mirror(doc, piece, right));
        var mirror = doc.Pieces.Single(p => p.Id != piece).Id;
        stack.Execute(PieceMoves.Move(doc, mirror, new Vec2(500, 0)));
        Assert.Empty(Orphans());
        Assert.Equal(original, doc.PieceSewLine(doc.PieceOf(piece)));
        Assert.All(doc.PieceSewLine(doc.PieceOf(mirror)), p => Assert.True(p.X >= 600 - 1e-6));
    }

    [Fact]
    public void Mover_la_pieza_espejo_se_deshace()
    {
        var piece = RectPiece();
        var right = doc.PieceOf(piece).Edges.Select(e => e.LineId)
            .Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X - 100) < 1e-9));
        stack.Execute(PieceEdits.Mirror(doc, piece, right));
        var mirror = doc.Pieces.Single(p => p.Id != piece).Id;
        var before = doc.PieceSewLine(doc.PieceOf(mirror)).ToArray();
        stack.Execute(PieceMoves.Move(doc, mirror, new Vec2(500, 0)));
        stack.Undo();
        Assert.Equal(before, doc.PieceSewLine(doc.PieceOf(mirror)));
    }
}
