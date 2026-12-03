using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class PieceEditsMirrorTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PieceEditsMirrorTests() => stack = new UndoStack(doc);

    [Fact]
    public void Pieza_espejo_reflejada_con_todo()
    {
        stack.Execute(Construct.Rectangle(new Vec2(10, 0), 100, 200));
        var create = new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray(), "Manga");
        stack.Execute(create);
        var piece = doc.Pieces[0];
        stack.Execute(new SetSeamCommand(piece.Id, 0, 25));
        stack.Execute(new AddNotchCommand(piece.Id, piece.Edges[1].LineId, 30));
        var axis = Construct.Line((null, new Vec2(0, -50)), (null, new Vec2(0, 300)));
        stack.Execute(axis);
        piece = doc.Pieces[0];
        var area = Polygon.SignedArea(doc.PieceSewLine(piece));
        var notch = doc.NotchGeometry(piece, piece.Notches[0]).Outer;
        stack.Execute(PieceEdits.Mirror(doc, piece.Id, axis.CreatedLineIds[0]));
        Assert.Equal(2, doc.Pieces.Count);
        var copy = doc.Pieces[1];
        Assert.Equal("Manga espejo", copy.Name);
        Assert.Equal(piece.SeamMm, copy.SeamMm);
        Assert.Equal(-area, Polygon.SignedArea(doc.PieceSewLine(copy)), 6);
        Assert.True(doc.NotchGeometry(copy, copy.Notches[0]).Outer.NearlyEquals(new Vec2(-notch.X, notch.Y), 1e-6));
        Assert.True(copy.GrainStart.NearlyEquals(new Vec2(-piece.GrainStart.X, piece.GrainStart.Y)));
        Assert.All(doc.PieceSewLine(copy), p => Assert.True(p.X < 0));
        stack.Undo();
        Assert.Single(doc.Pieces);
    }

    [Fact]
    public void Eje_no_recto_se_rechaza()
    {
        stack.Execute(Construct.Rectangle(new Vec2(10, 0), 100, 200));
        stack.Execute(new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray()));
        var curve = Construct.Curve([(null, new Vec2(0, 0)), (null, new Vec2(-5, 50)), (null, new Vec2(0, 100))]);
        stack.Execute(curve);
        Assert.Throws<ArgumentException>(() => PieceEdits.Mirror(doc, doc.Pieces[0].Id, curve.CreatedLineIds[0]));
    }
}
