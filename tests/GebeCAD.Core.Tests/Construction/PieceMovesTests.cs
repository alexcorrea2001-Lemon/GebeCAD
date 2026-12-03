using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class PieceMovesTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PieceMovesTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    private PieceEntity Rect(double x, double y, double w, double h)
    {
        var before = doc.Lines.Select(l => l.Id).ToHashSet();
        stack.Execute(Construct.Rectangle(new Vec2(x, y), w, h));
        var create = new CreatePieceCommand(doc.Lines.Where(l => !before.Contains(l.Id)).Select(l => l.Id).ToArray(), "Pieza");
        stack.Execute(create);
        return doc.FindPiece(create.CreatedId)!;
    }

    private IReadOnlyList<Vec2> Sew(int id) => doc.PieceSewLine(doc.FindPiece(id)!);

    [Fact]
    public void Mover_una_pieza_sola_no_copia_nada()
    {
        var piece = Rect(0, 0, 100, 50);
        var points = doc.Points.Count;
        var before = State();
        stack.Execute(PieceMoves.Move(doc, piece.Id, new Vec2(10, 20)));
        Assert.Equal(points, doc.Points.Count);
        Assert.Contains(Sew(piece.Id), p => p.NearlyEquals(new Vec2(10, 20)));
        Assert.True(doc.FindPiece(piece.Id)!.GrainStart.NearlyEquals(piece.GrainStart + new Vec2(10, 20)));
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Mover_una_pieza_que_comparte_trazo_la_separa()
    {
        var piece = Rect(0, 0, 100, 50);
        var corner = doc.Lines[0].StartPointId;
        stack.Execute(Construct.Line((corner, default), (null, new Vec2(-50, -50))));
        var draftLines = doc.Lines.Select(l => l.Id).ToHashSet();
        stack.Execute(PieceMoves.Move(doc, piece.Id, new Vec2(300, 0)));
        var moved = doc.FindPiece(piece.Id)!;
        Assert.All(moved.Edges, e => Assert.DoesNotContain(e.LineId, draftLines));
        Assert.True(doc.FindPoint(corner)!.Position.NearlyEquals(new Vec2(0, 0)));
        Assert.All(Sew(piece.Id), p => Assert.True(p.X >= 300 - 1e-9));
        Assert.Equal(draftLines.Count + 4, doc.Lines.Count);
    }

    [Fact]
    public void Girar_90_alrededor_del_centro()
    {
        var piece = Rect(0, 0, 100, 50);
        stack.Execute(PieceMoves.Rotate(doc, piece.Id, 90, new Vec2(50, 25)));
        var sew = Sew(piece.Id);
        Assert.Equal(25, sew.Min(p => p.X), 6);
        Assert.Equal(75, sew.Max(p => p.X), 6);
        Assert.Equal(-25, sew.Min(p => p.Y), 6);
    }

    [Fact]
    public void Invertir_izquierda_derecha_y_gira_las_reglas()
    {
        var piece = Rect(0, 0, 100, 50);
        var p = doc.Lines[0].EndPointId;
        var steps = Enumerable.Repeat(new Vec2(3, 2), doc.Sizes.StepCount).ToArray();
        stack.Execute(new SetGradeCommand(p, steps));
        var x = doc.FindPoint(p)!.Position.X;
        stack.Execute(PieceMoves.Flip(doc, piece.Id, horizontal: true, vertical: false));
        var moved = doc.FindPoint(p)!;
        Assert.Equal(100 - x, moved.Position.X, 6);
        Assert.All(moved.Grade!, g => Assert.True(g.NearlyEquals(new Vec2(-3, 2))));
        Assert.Throws<ArgumentException>(() => PieceMoves.Flip(doc, piece.Id, false, false));
    }

    [Fact]
    public void Realinear_hilo_lo_deja_vertical()
    {
        var piece = Rect(0, 0, 100, 50);
        stack.Execute(new SetGrainCommand(piece.Id, new Vec2(20, 10), new Vec2(80, 40)));
        stack.Execute(PieceMoves.AlignGrain(doc, piece.Id, horizontal: false));
        var g = doc.FindPiece(piece.Id)!;
        Assert.Equal(g.GrainStart.X, g.GrainEnd.X, 6);
        Assert.Throws<ArgumentException>(() => PieceMoves.AlignGrain(doc, piece.Id, false));
    }

    [Fact]
    public void Colocar_y_girar_lleva_punto_y_linea_a_su_sitio()
    {
        var a = Rect(0, 0, 100, 50);
        var b = Rect(300, 100, 80, 40);
        // En «a»: el punto (0,0) y su línea hacia (100,0). En «b»: el punto (300,100) y su línea hacia (300,140).
        int PointAt(Vec2 p) => doc.Points.First(x => x.Position.NearlyEquals(p)).Id;
        int LineBetween(Vec2 p, Vec2 q) => doc.Lines.First(l =>
        {
            var v = doc.LineVertices(l);
            return (v[0].NearlyEquals(p) && v[^1].NearlyEquals(q)) || (v[0].NearlyEquals(q) && v[^1].NearlyEquals(p));
        }).Id;
        stack.Execute(PieceMoves.PlaceOnto(doc, a.Id,
            PointAt(new Vec2(0, 0)), LineBetween(new Vec2(0, 0), new Vec2(100, 0)),
            PointAt(new Vec2(300, 100)), LineBetween(new Vec2(300, 100), new Vec2(300, 140))));
        var sew = Sew(a.Id);
        Assert.Contains(sew, p => p.NearlyEquals(new Vec2(300, 100), 1e-6));
        Assert.Contains(sew, p => p.NearlyEquals(new Vec2(300, 200), 1e-6));
    }
}
