using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.16: la marca de pinza en la pieza.</summary>
public class DartModelTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly PieceEntity piece;

    public DartModelTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = doc.PieceOf(create.CreatedId);
    }

    private int Edge(int i) => piece.Edges[i].LineId;

    private int Apex => doc.LineOf(Edge(0)).PointIds.Intersect(doc.LineOf(Edge(1)).PointIds).Single();

    [Fact]
    public void Pinza_con_patas_seguidas_se_conserva()
    {
        var withDart = piece.WithDarts([new Dart(Apex, Edge(0), Edge(1), DartPress.TowardA)]);
        Assert.Single(withDart.Darts);
        Assert.Single(withDart.WithName("x").Darts);
        Assert.Single(withDart.WithSeams([5, 5, 5, 5]).Darts);
        Assert.Single(withDart.WithNotches([]).Darts);
    }

    [Fact]
    public void Pinza_entre_el_ultimo_y_el_primer_tramo_se_conserva()
    {
        Assert.Single(piece.WithDarts([new Dart(Apex, Edge(3), Edge(0), DartPress.TowardB)]).Darts);
    }

    [Fact]
    public void Pinza_con_patas_no_seguidas_se_descarta()
    {
        Assert.Empty(piece.WithDarts([new Dart(Apex, Edge(0), Edge(2), DartPress.TowardA)]).Darts);
        Assert.Empty(piece.WithDarts([new Dart(Apex, Edge(1), Edge(0), DartPress.TowardA)]).Darts);
    }

    [Fact]
    public void Pinza_cuya_pata_no_esta_en_el_contorno_se_descarta()
    {
        Assert.Empty(piece.WithDarts([new Dart(Apex, 99999, Edge(1), DartPress.TowardA)]).Darts);
    }

    [Fact]
    public void Igualdad_tiene_en_cuenta_las_pinzas()
    {
        Assert.NotEqual(piece, piece.WithDarts([new Dart(Apex, Edge(0), Edge(1), DartPress.TowardA)]));
        Assert.NotEqual(
            piece.WithDarts([new Dart(Apex, Edge(0), Edge(1), DartPress.TowardA)]),
            piece.WithDarts([new Dart(Apex, Edge(0), Edge(1), DartPress.TowardB)]));
    }
}
