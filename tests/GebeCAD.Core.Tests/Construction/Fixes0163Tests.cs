using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16.3: arreglos de la lista de fallos (#49, #60).</summary>
public class Fixes0163Tests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public Fixes0163Tests() => stack = new UndoStack(doc);

    private int RectPiece()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "Pieza 1");
        stack.Execute(create);
        return create.CreatedId;
    }

    private (Vec2[][] Internals, Vec2[] Notes, Vec2[] Drills, Vec2 Grain, Vec2[] Sew) Snapshot(int pieceId)
    {
        var p = doc.PieceOf(pieceId);
        return (p.Internals.Select(i => doc.LinePolyline(doc.LineOf(i.LineId)).ToArray()).ToArray(),
            p.Annotations.Select(a => a.Position).ToArray(), p.Drills.Select(d => d.Position).ToArray(),
            p.GrainStart, doc.PieceSewLine(p).ToArray());
    }

    [Fact]
    public void Mover_la_pieza_espejo_lleva_todo_alineado()
    {
        // #49: al mover la pieza espejo, sus líneas internas, textos, taladros y el hilo van con ella, a la vez.
        var piece = RectPiece();
        var hip = Construct.Line((null, new Vec2(20, 120)), (null, new Vec2(80, 120)));
        stack.Execute(hip);
        var p0 = doc.PieceOf(piece);
        stack.Execute(new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(p0.WithInternals([new InternalLine(hip.CreatedLineIds[0], false)]));
            return b;
        }));
        stack.Execute(new AddAnnotationCommand(piece, new Vec2(50, 60), "{pieza}", 10));
        stack.Execute(new AddDrillCommand(piece, new Vec2(50, 160), 3));
        var right = doc.PieceOf(piece).Edges.Select(e => e.LineId)
            .Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X - 100) < 1e-9));
        stack.Execute(PieceEdits.Mirror(doc, piece, right));
        var mirror = doc.Pieces.Single(p => p.Id != piece).Id;
        var original = Snapshot(piece);
        var before = Snapshot(mirror);
        var delta = new Vec2(500, 30);

        stack.Execute(PieceMoves.Move(doc, mirror, delta));

        var after = Snapshot(mirror);
        Assert.Single(after.Internals);
        for (var i = 0; i < before.Internals.Length; i++)
            Assert.Equal(before.Internals[i].Select(p => p + delta), after.Internals[i]);
        Assert.Equal(before.Notes.Select(p => p + delta), after.Notes);
        Assert.Equal(before.Drills.Select(p => p + delta), after.Drills);
        Assert.Equal(before.Grain + delta, after.Grain);
        Assert.Equal(before.Sew.Select(p => p + delta), after.Sew);
        var still = Snapshot(piece);
        Assert.Equal(original.Sew, still.Sew);
        Assert.Equal(original.Internals[0], still.Internals[0]);
        Assert.Equal(original.Notes, still.Notes);
    }

    [Fact]
    public void Crear_trazo_dice_los_extremos_sueltos_mientras_eliges()
    {
        // #60: mientras se eligen las líneas del contorno se ven los extremos que aún no se unen.
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var ids = rect.CreatedLineIds;
        Assert.Empty(CreatePieceCommand.LooseEnds(doc, []));
        Assert.Equal(2, CreatePieceCommand.LooseEnds(doc, [ids[0]]).Count);
        var three = CreatePieceCommand.LooseEnds(doc, [ids[0], ids[1], ids[2]]);
        Assert.Equal(2, three.Count);
        var fourth = doc.LineOf(ids[3]);
        Assert.Equal(new[] { fourth.StartPointId, fourth.EndPointId }.Order(), three.Order());
        Assert.Empty(CreatePieceCommand.LooseEnds(doc, ids));
    }

    [Fact]
    public void Esquina_curva_sabe_que_puntos_valen()
    {
        // #60: Esquina / curva solo vale en puntos de en medio de una línea; se pueden marcar antes del clic.
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        Assert.Empty(LineEdits.MiddlePoints(doc));
        var curve = Construct.Curve([(null, new Vec2(300, 0)), (null, new Vec2(320, 50)), (null, new Vec2(300, 100))]);
        stack.Execute(curve);
        var line = doc.LineOf(curve.CreatedLineIds[0]);
        var middle = Assert.Single(LineEdits.MiddlePoints(doc));
        Assert.Equal((line.Id, line.PointIds[1]), middle);
    }
}
