using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class PieceEditsTraceTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PieceEditsTraceTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    /// <summary>Media falda: centro (lomo) en x = 0, de y = 0 a y = 600; costado con cadera curva.</summary>
    private (int Fold, int[] Others, int Hip) HalfSkirt()
    {
        var c = new AddGeometryCommand(
            [new(0, 0), new(250, 0), new(260, 400), new(230, 600), new(0, 600), new(0, 400), new(255, 400)],
            [
                (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
                (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]),
                (LineKind.Curve, [VertexRef.New(2), VertexRef.New(6), VertexRef.New(3)]),
                (LineKind.Straight, [VertexRef.New(3), VertexRef.New(4)]),
                (LineKind.Straight, [VertexRef.New(4), VertexRef.New(0)]),
            ], "falda");
        stack.Execute(c);
        var hip = Construct.Line((null, new Vec2(20, 300)), (null, new Vec2(200, 300)));
        stack.Execute(hip);
        var ids = c.CreatedLineIds;
        return (ids[4], ids.Take(4).ToArray(), hip.CreatedLineIds[0]);
    }

    [Fact]
    public void Trazo_normal_con_interna()
    {
        var (fold, others, hip) = HalfSkirt();
        stack.Execute(PieceEdits.CreateTrace(doc, [fold, .. others], [hip], null, 10, "Trasera"));
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal("Trasera", piece.Name);
        Assert.Equal(5, piece.Edges.Count);
        Assert.Equal([new InternalLine(hip, false)], piece.Internals);
    }

    [Fact]
    public void Trazo_en_lomo_sale_entero()
    {
        var (fold, others, hip) = HalfSkirt();
        stack.Execute(PieceEdits.CreateTrace(doc, [fold, .. others], [], null, 10));
        var halfArea = Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.Pieces[0])));
        stack.Undo();
        var before = State();
        var points = doc.Points.Count;
        stack.Execute(PieceEdits.CreateTrace(doc, [fold, .. others], [hip], fold, 10, "Delantera"));
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal(8, piece.Edges.Count);
        Assert.Equal(2 * halfArea, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(piece))), 3);
        Assert.Contains(new InternalLine(fold, true), piece.Internals);
        Assert.Equal(3, piece.Internals.Count);
        // Los dos puntos del lomo se reutilizan: 4 puntos nuevos del contorno y 2 de la cadera.
        Assert.Equal(points + 4 + 2, doc.Points.Count);
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Lomo_curvo_o_fuera_del_contorno_se_rechaza()
    {
        var (fold, others, hip) = HalfSkirt();
        var e = Assert.Throws<ArgumentException>(() => PieceEdits.CreateTrace(doc, [fold, .. others], [], others[2], 10));
        Assert.Contains("recta", e.Message);
        Assert.Throws<ArgumentException>(() => PieceEdits.CreateTrace(doc, [fold, .. others], [], hip, 10));
    }

    [Fact]
    public void Desdoblar_copia_costuras_y_piquetes()
    {
        var (fold, others, _) = HalfSkirt();
        var create = PieceEdits.CreateTrace(doc, [fold, .. others], [], null, 10);
        stack.Execute(create);
        var piece = doc.Pieces[0];
        var hemIndex = piece.EdgeIndexOf(others[0]);
        stack.Execute(new SetSeamCommand(piece.Id, hemIndex, 40));
        stack.Execute(new AddNotchCommand(piece.Id, others[0], 100));
        stack.Execute(PieceEdits.Unfold(doc, piece.Id, fold));
        piece = doc.Pieces[0];
        Assert.Equal(8, piece.Edges.Count);
        Assert.Equal(2, piece.SeamMm.Count(s => Math.Abs(s - 40) < 1e-9));
        Assert.Equal(2, piece.Notches.Count);
        var outers = piece.Notches.Select(n => doc.NotchGeometry(piece, n).Outer).ToArray();
        Assert.True(Math.Abs(outers[0].X + outers[1].X) < 1e-6);
    }

    [Fact]
    public void Desdoblar_por_un_tramo_curvo_se_rechaza()
    {
        var (fold, others, _) = HalfSkirt();
        stack.Execute(PieceEdits.CreateTrace(doc, [fold, .. others], [], null, 10));
        Assert.Throws<ArgumentException>(() => PieceEdits.Unfold(doc, doc.Pieces[0].Id, others[2]));
    }

    [Fact]
    public void Desdoblar_dos_veces_no_deja_tramos_sobre_el_eje()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var create = new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray(), "Pieza");
        stack.Execute(create);
        var id = create.CreatedId;
        var right = doc.Lines.First(l => doc.LineVertices(l).All(p => Math.Abs(p.X - 100) < 1e-9));
        stack.Execute(PieceEdits.Unfold(doc, id, right.Id));
        // Ahora el bajo son dos rectas seguidas sobre y = 0; se desdobla por una de ellas.
        var bottom = doc.Lines.First(l => doc.FindPiece(id)!.UsesLine(l.Id) && doc.LineVertices(l).All(p => Math.Abs(p.Y) < 1e-9));
        stack.Execute(PieceEdits.Unfold(doc, id, bottom.Id));
        var piece = doc.FindPiece(id)!;
        Assert.Equal(8, piece.Edges.Count);
        Assert.All(piece.Edges, e => Assert.False(doc.LineVertices(doc.LineOf(e.LineId)).All(p => Math.Abs(p.Y) < 1e-9)));
        Assert.Equal(4, piece.Internals.Count(i => i.Fold));
        Assert.Equal(200 * 100, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(piece))), 6);
    }
}
