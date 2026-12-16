using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.20 #52 «Casar bordes»: un borde de la pieza que se mueve se coloca sobre un borde de otra pieza (por fuera, sin
/// deformarla) y después se pueden unir.
/// </summary>
public class MatchEdgeTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public MatchEdgeTests() => stack = new UndoStack(doc);

    private int Piece(params Vec2[] corners)
    {
        var cmd = new AddGeometryCommand(corners,
            Enumerable.Range(0, corners.Length).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % corners.Length)])).ToArray(),
            "Pieza");
        stack.Execute(cmd);
        var create = new CreatePieceCommand(cmd.CreatedLineIds);
        stack.Execute(create);
        return create.CreatedId;
    }

    private int EdgeBetween(int pieceId, Vec2 a, Vec2 b) => doc.PieceOf(pieceId).Edges.Select(e => doc.LineOf(e.LineId))
        .Single(l => { var p = doc.LinePolyline(l); return (p[0].NearlyEquals(a, 1e-6) && p[^1].NearlyEquals(b, 1e-6)) || (p[0].NearlyEquals(b, 1e-6) && p[^1].NearlyEquals(a, 1e-6)); }).Id;

    [Fact]
    public void Borde_inclinado_queda_sobre_el_otro_por_fuera_y_se_pueden_unir()
    {
        // Fija: cuadrado 0..100. Móvil: un trapecio girado y lejos, con un lado de 100 (inclinado).
        var fixedPiece = Piece(new Vec2(0, 0), new Vec2(100, 0), new Vec2(100, 100), new Vec2(0, 100));
        var c = Math.Cos(0.5);
        var s = Math.Sin(0.5);
        Vec2 R(double x, double y) => new Vec2(400 + x * c - y * s, 300 + x * s + y * c);
        var moving = Piece(R(0, 0), R(0, 100), R(-60, 80), R(-60, 20));
        var movingEdge = EdgeBetween(moving, R(0, 0), R(0, 100));
        var fixedEdge = EdgeBetween(fixedPiece, new Vec2(100, 0), new Vec2(100, 100));
        var areaBefore = Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.PieceOf(moving))));

        stack.Execute(PieceMoves.MatchEdge(doc, moving, movingEdge, fixedEdge));

        var moved = doc.LinePolyline(doc.LineOf(movingEdge));
        Assert.True((moved[0].NearlyEquals(new Vec2(100, 0), 1e-6) && moved[^1].NearlyEquals(new Vec2(100, 100), 1e-6))
            || (moved[0].NearlyEquals(new Vec2(100, 100), 1e-6) && moved[^1].NearlyEquals(new Vec2(100, 0), 1e-6)));
        Assert.True(PieceMoves.Center(doc, moving).X > 100); // por fuera, no encima
        Assert.Equal(areaBefore, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.PieceOf(moving)))), 6); // sin deformar
        stack.Execute(PieceEdits.Join(doc, fixedPiece, moving));
        Assert.Single(doc.Pieces);
    }

    [Fact]
    public void Bordes_de_la_misma_pieza_no()
    {
        var p = Piece(new Vec2(0, 0), new Vec2(100, 0), new Vec2(100, 100), new Vec2(0, 100));
        var e = doc.PieceOf(p).Edges;
        Assert.Contains("otra pieza", Assert.Throws<ArgumentException>(() => PieceMoves.MatchEdge(doc, p, e[0].LineId, e[1].LineId)).Message);
    }
}
