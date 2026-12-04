using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;
using GebeCAD.Core.Tests.IO;

namespace GebeCAD.Core.Tests.Geometry;

/// <summary>0.16: el margen se corta con la pinza plegada (tejado).</summary>
public class SeamDartTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly PieceEntity piece;

    public SeamDartTests()
    {
        stack = new UndoStack(doc);
        (piece, _) = DartGeometryTests.WaistDart(doc, stack); // margen de 1 cm en todo el contorno
    }

    private IReadOnlyList<Vec2> Cut => doc.PieceCutLine(doc.PieceOf(piece.Id));

    private static bool Has(IReadOnlyList<Vec2> pts, Vec2 p) => pts.Any(q => q.DistanceTo(p) < 1e-6);

    [Fact]
    public void Tejado_tiene_la_punta_en_la_linea_central()
    {
        var cut = Cut;
        Assert.True(Has(cut, new Vec2(0, 90.0 / 7)), string.Join(" ", cut));
        var top = cut.Where(p => Math.Abs(p.X) < 12).MaxBy(p => p.Y);
        Assert.Equal(0, top.X, 6);
        Assert.True(top.Y > 10);
    }

    [Fact]
    public void Tejado_acaba_en_las_prolongaciones_de_las_patas_a_la_misma_distancia_del_apice()
    {
        var cut = Cut;
        Assert.True(Has(cut, new Vec2(11.25, 10)), string.Join(" ", cut));
        Assert.True(Has(cut, new Vec2(-11.25, 10)), string.Join(" ", cut));
        // Sin tejado el margen tendría las esquinas de las patas: no deben estar.
        Assert.DoesNotContain(cut, p => p.Y < 9.999 && Math.Abs(p.X) < 50);
    }

    [Fact]
    public void Tejado_hacia_A_y_hacia_B_son_simetricos()
    {
        var a = Cut.Select(p => new Vec2(Math.Round(p.X, 6), Math.Round(p.Y, 6))).ToHashSet();
        stack.Execute(new SetDartPressCommandForTest(piece.Id, DartPress.TowardB));
        var b = Cut.Select(p => new Vec2(Math.Round(-p.X, 6) + 0, Math.Round(p.Y, 6))).ToHashSet();
        Assert.True(a.SetEquals(b), string.Join(" ", a) + " | " + string.Join(" ", b));
    }

    [Fact]
    public void Pinza_asimetrica_tiene_la_punta_sobre_la_bisectriz()
    {
        var apex = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(0, -80))).Id;
        stack.Execute(new MovePointCommand(apex, new Vec2(5, 0)));
        var p = doc.PieceOf(piece.Id);
        Assert.Null(DartGeometry.Problem(doc, p, p.Darts[0]));
        var s = DartGeometry.Shape(doc, p, p.Darts[0]);
        var bis = (s.MouthA - s.Apex) * (1 / (s.MouthA - s.Apex).Length) + (s.MouthB - s.Apex) * (1 / (s.MouthB - s.Apex).Length);
        var cut = Cut;
        var top = cut.Where(q => Math.Abs(q.X) < 14).MaxBy(q => q.Y);
        var rel = top - s.Apex;
        Assert.Equal(0, rel.X * bis.Y - rel.Y * bis.X, 6);
    }

    [Fact]
    public void Sin_margen_no_hay_tejado()
    {
        var p = doc.PieceOf(piece.Id);
        var n = p.Edges.Count;
        var a = p.EdgeIndexOf(p.Darts[0].LegALineId);
        stack.Execute(new SetSeamCommand(p.Id, (a - 1 + n) % n, 0));
        stack.Execute(new SetSeamCommand(p.Id, (a + 2) % n, 0));
        p = doc.PieceOf(piece.Id);
        Assert.Equal(SeamOutline.Build(doc.PieceEdgePolylines(p), p.SeamMm), Cut);
    }

    [Fact]
    public void Pinza_no_valida_usa_la_esquina_normal()
    {
        var apex = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(0, -80))).Id;
        stack.Execute(new MovePointCommand(apex, new Vec2(0, 110)));
        var p = doc.PieceOf(piece.Id);
        Assert.NotNull(DartGeometry.Problem(doc, p, p.Darts[0]));
        Assert.Equal(SeamOutline.Build(doc.PieceEdgePolylines(p), p.SeamMm), Cut);
    }
}
