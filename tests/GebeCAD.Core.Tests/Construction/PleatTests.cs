using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: pliegues (plano, hueco, encontrado; de borde a borde, hasta un punto, cosido, flotante; solo marcar).</summary>
public class PleatTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;

    /// <summary>Falda 200 × 300 (el pliegue entra por el bajo, y = 0).</summary>
    public PleatTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 200, 300);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = create.CreatedId;
    }

    private PieceEntity Piece => doc.PieceOf(piece);

    private double Area => Math.Abs(Polygon.SignedArea(doc.PieceSewLine(Piece)));

    private ICommand Make(PleatKind kind, PleatReach reach, double depth, double? depthEnd = null, double? sewn = null, bool markOnly = false,
        Vec2? to = null, Vec2? from = null) =>
        Pleats.Create(doc, piece, from ?? new Vec2(100, 0), to ?? new Vec2(100, 300), kind, reach, depth, depthEnd, sewn, PleatSide.TowardFixed, markOnly);

    [Fact]
    public void Pliegue_plano_de_borde_a_borde()
    {
        stack.Execute(Make(PleatKind.Knife, PleatReach.EdgeToEdge, 10));
        Assert.Equal(60000 + 20 * 300, Area, 6);
        var pleat = Assert.Single(Piece.Pleats);
        // #32: doblez y colocación, nada más.
        Assert.Equal(2, pleat.LineIds.Count);
        Assert.All(pleat.LineIds, id => Assert.True(Piece.UsesInternal(id)));
        Assert.Equal(2, Piece.Notches.Count);
    }

    [Fact]
    public void Pliegue_hueco_y_encontrado_llevan_el_doble_de_tela()
    {
        stack.Execute(Make(PleatKind.Box, PleatReach.EdgeToEdge, 10));
        Assert.Equal(60000 + 40 * 300, Area, 6);
        // #32: dos dobleces y el centro.
        Assert.Equal(3, Piece.Pleats[0].LineIds.Count);
    }

    [Fact]
    public void Pliegue_conico()
    {
        OpenWidths(PleatKind.Knife, 10, 5, out var start, out var end);
        Assert.Equal(20, start, 6);
        Assert.Equal(10, end, 6);
    }

    private void OpenWidths(PleatKind kind, double depth, double depthEnd, out double start, out double end)
    {
        stack.Execute(Make(kind, PleatReach.EdgeToEdge, depth, depthEnd));
        var lines = Piece.Pleats[0].LineIds.Select(id => doc.LinePolyline(doc.LineOf(id))).ToArray();
        start = lines[0][0].DistanceTo(lines[^1][0]);
        end = lines[0][^1].DistanceTo(lines[^1][^1]);
    }

    [Fact]
    public void Pliegue_hasta_un_punto_interior()
    {
        stack.Execute(Make(PleatKind.Knife, PleatReach.ToPoint, 10, to: new Vec2(100, 150)));
        var ends = Piece.Pleats[0].LineIds.Select(id => doc.LinePolyline(doc.LineOf(id))[^1]).ToArray();
        Assert.All(ends, e => Assert.True(e.NearlyEquals(new Vec2(100, 150), 1e-6), e.ToString()));
        Assert.Contains(Piece.Drills, d => d.Position.NearlyEquals(new Vec2(100, 150), 1e-6));
    }

    [Fact]
    public void Pliegue_cosido_hasta_una_altura()
    {
        stack.Execute(Make(PleatKind.Knife, PleatReach.Sewn, 10, sewn: 100));
        var first = doc.LinePolyline(doc.LineOf(Piece.Pleats[0].LineIds[0]));
        Assert.Contains(Piece.Drills, d => d.Position.NearlyEquals(Polyline.AtDistance(first, 100).Point, 1e-6));
        Assert.Equal(100, Piece.Pleats[0].SewnMm);
    }

    [Fact]
    public void Solo_marcar_no_cambia_el_contorno()
    {
        var edges = Piece.Edges.ToArray();
        stack.Execute(Make(PleatKind.Knife, PleatReach.EdgeToEdge, 10, markOnly: true));
        Assert.Equal(edges, Piece.Edges);
        Assert.Equal(2, Piece.Pleats[0].LineIds.Count);
    }

    [Fact]
    public void Flotante_solo_marca_y_lleva_taladros_en_los_extremos()
    {
        var edges = Piece.Edges.ToArray();
        stack.Execute(Make(PleatKind.Knife, PleatReach.Floating, 10, from: new Vec2(100, 100), to: new Vec2(100, 200)));
        Assert.Equal(edges, Piece.Edges);
        Assert.Equal(2, Piece.Drills.Count);
    }

    [Fact]
    public void Pliegue_plano_en_un_borde_inclinado_tiene_tejado()
    {
        var p = doc.Points.Single(q => q.Position.NearlyEquals(new Vec2(0, 0))).Id;
        stack.Execute(new MovePointCommand(p, new Vec2(0, -35)));
        stack.Execute(Make(PleatKind.Knife, PleatReach.EdgeToEdge, 10, from: new Vec2(100, -17.5)));
        var piece2 = Piece;
        var plain = SeamOutline.Build(doc.PieceEdgePolylines(piece2), piece2.SeamMm);
        Assert.NotEqual(plain, doc.PieceCutLine(piece2));
    }

    [Theory]
    [InlineData(0, null, "Escribe la profundidad del pliegue")]
    [InlineData(10, 400.0, "Escribe cuánto va cosido")]
    public void Errores(double depth, double? sewn, string message)
    {
        var reach = sewn is null ? PleatReach.EdgeToEdge : PleatReach.Sewn;
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Make(PleatKind.Knife, reach, depth, sewn: sewn)));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void Se_deshace_de_una_vez()
    {
        var before = (doc.Lines.ToArray(), Piece);
        stack.Execute(Make(PleatKind.Box, PleatReach.EdgeToEdge, 10));
        stack.Undo();
        Assert.Equal(before.Item1, doc.Lines.ToArray());
        Assert.Equal(before.Item2, Piece);
    }

    [Fact]
    public void Los_puntos_del_pliegue_no_llevan_rotulo()
    {
        // #32: los puntos que solo usan las líneas del pliegue no se rotulan (P13, P42…); los del contorno sí.
        stack.Execute(Make(PleatKind.Knife, PleatReach.ToPoint, 10, to: new Vec2(100, 150)));
        var quiet = doc.QuietPointIds();
        var end = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(100, 150), 1e-6));
        Assert.Contains(end.Id, quiet);
        Assert.DoesNotContain(doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(0, 0), 1e-6)).Id, quiet);
        // Los de la boca del pliegue están en el contorno: se rotulan.
        Assert.All(Piece.Edges.SelectMany(e => doc.LineOf(e.LineId).PointIds), id => Assert.DoesNotContain(id, quiet));
    }
}
