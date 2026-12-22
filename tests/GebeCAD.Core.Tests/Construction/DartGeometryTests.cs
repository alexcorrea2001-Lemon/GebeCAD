using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: medidas y validez de una pinza.</summary>
public class DartGeometryTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public DartGeometryTests() => stack = new UndoStack(doc);

    /// <summary>
    /// Pieza 200 × 200 con la cintura en y = 0 y una pinza con boca (−10,0)–(10,0) y ápice (0,−80).
    /// Devuelve la pieza (con la marca) y el id del ápice.
    /// </summary>
    internal static (PieceEntity Piece, int Apex) WaistDart(PatternDocument doc, UndoStack stack, bool curvedLeg = false)
    {
        Vec2[] pts = [new(-100, -200), new(100, -200), new(100, 0), new(10, 0), new(0, -80), new(-10, 0), new(-100, 0), new(5, -40)];
        (LineKind, IReadOnlyList<VertexRef>) S(int a, int b) => (LineKind.Straight, [VertexRef.New(a), VertexRef.New(b)]);
        var legA = curvedLeg
            ? (LineKind.Curve, (IReadOnlyList<VertexRef>)[VertexRef.New(3), VertexRef.New(7), VertexRef.New(4)])
            : S(3, 4);
        var add = new AddGeometryCommand(pts, [S(0, 1), S(1, 2), S(2, 3), legA, S(4, 5), S(5, 6), S(6, 0)], "x");
        stack.Execute(add);
        var create = new CreatePieceCommand(add.CreatedLineIds);
        stack.Execute(create);
        var piece = doc.PieceOf(create.CreatedId);
        var apex = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(0, -80))).Id;
        var legs = new[] { add.CreatedLineIds[3], add.CreatedLineIds[4] };
        int Index(int id) => piece.EdgeIndexOf(id);
        var n = piece.Edges.Count;
        var (a, b) = (Index(legs[0]) + 1) % n == Index(legs[1]) ? (legs[0], legs[1]) : (legs[1], legs[0]);
        piece = piece.WithDarts([new Dart(apex, a, b, DartPress.TowardA)]);
        stack.Execute(new ReplacePieceForTest(piece));
        return (doc.PieceOf(piece.Id), apex);
    }

    [Fact]
    public void Medidas_de_la_pinza()
    {
        var (piece, _) = WaistDart(doc, stack);
        var s = DartGeometry.Shape(doc, piece, piece.Darts[0]);
        Assert.Equal(20, s.MouthMm, 9);
        Assert.Equal(80, s.LengthMm, 9);
        Assert.True(s.MouthCenter.NearlyEquals(Vec2.Zero), s.MouthCenter.ToString());
        Assert.True(s.Apex.NearlyEquals(new Vec2(0, -80)));
        Assert.Equal(2 * Math.Atan(10.0 / 80), s.AngleRad, 9);
        Assert.Equal(piece.EdgeIndexOf(piece.Darts[0].LegALineId), s.LegAIndex);
        Assert.Equal(new[] { -10.0, 10.0 }, new[] { s.MouthA.X, s.MouthB.X }.OrderBy(x => x));
        Assert.Null(DartGeometry.Problem(doc, piece, piece.Darts[0]));
    }

    [Fact]
    public void Recorrida_al_reves_intercambia_A_y_B()
    {
        var (piece, apex) = WaistDart(doc, stack);
        var dart = piece.Darts[0];
        var s = DartGeometry.Shape(doc, piece, dart);
        var reversed = new PieceEntity(piece.Id, piece.Name, piece.Edges.Reverse().Select(e => e with { Reversed = !e.Reversed }).ToArray(),
            piece.SeamMm.Reverse().ToArray(), [], piece.GrainStart, piece.GrainEnd,
            darts: [new Dart(apex, dart.LegBLineId, dart.LegALineId, DartPress.TowardA)]);
        var r = DartGeometry.Shape(doc, reversed, reversed.Darts[0]);
        Assert.True(r.MouthA.NearlyEquals(s.MouthB));
        Assert.True(r.MouthB.NearlyEquals(s.MouthA));
        Assert.Equal(s.MouthMm, r.MouthMm, 9);
        Assert.Null(DartGeometry.Problem(doc, reversed, reversed.Darts[0]));
    }

    [Fact]
    public void Apice_fuera_no_abre_hacia_el_borde()
    {
        var (piece, apex) = WaistDart(doc, stack);
        stack.Execute(new MovePointCommand(apex, new Vec2(0, 110)));
        Assert.Equal("Pinza no válida: la pinza no abre hacia el borde.", DartGeometry.Problem(doc, doc.PieceOf(piece.Id), piece.Darts[0]));
    }

    [Fact]
    public void Apice_al_otro_lado_cruza_el_contorno()
    {
        var (piece, apex) = WaistDart(doc, stack);
        stack.Execute(new MovePointCommand(apex, new Vec2(0, -170)));
        Assert.Equal("Pinza no válida: una pata cruza el contorno.", DartGeometry.Problem(doc, doc.PieceOf(piece.Id), piece.Darts[0]));
    }

    [Fact]
    public void Pata_curva_no_vale()
    {
        var (piece, _) = WaistDart(doc, stack, curvedLeg: true);
        Assert.Equal("Pinza no válida: las patas tienen que ser rectas.", DartGeometry.Problem(doc, piece, piece.Darts[0]));
    }

    [Fact]
    public void Apice_equivocado_no_une_las_patas()
    {
        var (piece, _) = WaistDart(doc, stack);
        var other = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(-100, 0))).Id;
        var wrong = piece.Darts[0] with { ApexPointId = other };
        Assert.Equal("Pinza no válida: las patas no se juntan en la punta.", DartGeometry.Problem(doc, piece, wrong));
    }
}

/// <summary>Sustituye una pieza tal cual (solo para preparar pruebas).</summary>
internal sealed class ReplacePieceForTest(PieceEntity piece) : PieceEditCommand(piece.Id)
{
    public override string Description => "prueba";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity current) => piece;
}
