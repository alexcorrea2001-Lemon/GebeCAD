using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: las pinzas viajan con la pieza al moverla, girarla, invertirla, desdoblarla, copiarla o cortarla.</summary>
public class DartTravelTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;

    public DartTravelTests()
    {
        stack = new UndoStack(doc);
        piece = DartGeometryTests.WaistDart(doc, stack).Piece.Id;
    }

    private PieceEntity Piece => doc.PieceOf(piece);

    private void AssertValid(PieceEntity p)
    {
        Assert.NotEmpty(p.Darts);
        foreach (var d in p.Darts) Assert.Null(DartGeometry.Problem(doc, p, d));
    }

    private int LineWhere(Func<IReadOnlyList<Vec2>, bool> test) => doc.Lines.Single(l => test(doc.LinePolyline(l))).Id;

    [Fact]
    public void Mover_girar_e_invertir_conservan_la_pinza()
    {
        var dart = Piece.Darts[0];
        stack.Execute(PieceMoves.Move(doc, piece, new Vec2(30, 0)));
        stack.Execute(PieceMoves.Rotate(doc, piece, 90, PieceMoves.Center(doc, piece)));
        stack.Execute(PieceMoves.Flip(doc, piece, true, false));
        Assert.Equal(dart, Assert.Single(Piece.Darts));
        AssertValid(Piece);
    }

    [Fact]
    public void Desdoblar_duplica_la_pinza_reflejada()
    {
        var left = LineWhere(poly => poly.All(p => Math.Abs(p.X + 100) < 1e-9));
        stack.Execute(PieceEdits.Unfold(doc, piece, left));
        var p = Piece;
        Assert.Equal(2, p.Darts.Count);
        AssertValid(p);
        var apexes = p.Darts.Select(d => doc.PointOf(d.ApexPointId).Position).ToArray();
        Assert.Contains(apexes, a => a.NearlyEquals(new Vec2(0, -80)));
        Assert.Contains(apexes, a => a.NearlyEquals(new Vec2(-200, -80)));
        Assert.Equal(DartPress.TowardB, p.Darts.Single(d => doc.PointOf(d.ApexPointId).Position.X < -100).Press);
    }

    [Fact]
    public void Pieza_espejo_lleva_la_pinza()
    {
        var axis = new AddGeometryCommand([new(300, -300), new(300, 300)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], "eje");
        stack.Execute(axis);
        stack.Execute(PieceEdits.Mirror(doc, piece, axis.CreatedLineIds[0]));
        var copy = doc.Pieces.Single(p => p.Id != piece);
        var dart = Assert.Single(copy.Darts);
        AssertValid(copy);
        Assert.True(doc.PointOf(dart.ApexPointId).Position.NearlyEquals(new Vec2(600, -80)));
        Assert.Equal(Piece.Darts[0].Press, dart.Press);
    }

    [Fact]
    public void Cortar_la_pieza_deja_la_pinza_en_su_mitad()
    {
        var cut = new AddGeometryCommand([new(-150, -150), new(150, -150)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], "corte");
        stack.Execute(cut);
        stack.Execute(PieceEdits.Cut(doc, piece, cut.CreatedLineIds[0], 10));
        var withDart = doc.Pieces.Where(p => p.Darts.Count > 0).ToArray();
        var top = Assert.Single(withDart);
        AssertValid(top);
        Assert.Equal(2, doc.Pieces.Count);
    }

    [Fact]
    public void Borrar_una_pata_quita_la_marca_y_deshacer_la_devuelve()
    {
        var dart = Piece.Darts[0];
        stack.Execute(Deletion.Of(doc, [dart.LegALineId], []));
        Assert.DoesNotContain(doc.Pieces, p => p.Darts.Any(d => d.LegALineId == dart.LegALineId));
        stack.Undo();
        Assert.Equal(dart, Assert.Single(Piece.Darts));
    }
}
