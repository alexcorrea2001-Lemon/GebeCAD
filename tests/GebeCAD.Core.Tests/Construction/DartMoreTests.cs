using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.32: trasladar con punto de giro, repartir, juntar, pinza con holgura, cambiar la boca, cerrar y abrir, e igualar patas.
/// La pieza mide 300 × 400 y lleva arriba una pinza de 40 de boca y 150 de largo en el centro: bocas en (170, 400) y (130, 400).
/// </summary>
public class DartMoreTests : LinesFixture
{
    private readonly int piece;
    private readonly int[] lines;

    public DartMoreTests()
    {
        var rect = Construct.Rectangle(new Vec2(0, 0), 300, 400);
        Stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        Stack.Execute(create);
        (piece, lines) = (create.CreatedId, [.. rect.CreatedLineIds]);
        Stack.Execute(new SetGrainCommand(piece, new Vec2(150, 80), new Vec2(150, 320)));
    }

    private PieceEntity P => Doc.PieceOf(piece);
    private DartShape Shape(int i) => DartGeometry.Shape(Doc, P, P.Darts[i]);

    private void TopDart() => Stack.Execute(Darts.Create(Doc, piece, lines[2], new Vec2(150, 400), new Vec2(150, 200), 40, 150, 0, DartPress.TowardA, true, DartAxis.Square));

    private void SideDart() => Stack.Execute(Darts.Create(Doc, piece, lines[1], new Vec2(300, 200), new Vec2(200, 200), 20, 100, 0, DartPress.TowardA, true, DartAxis.Square));

    private int EdgeAt(double x, double y) => P.Edges.Select(e => e.LineId).MinBy(id => Polyline.Closest(Doc.LinePolyline(Doc.LineOf(id)), new Vec2(x, y)).Distance);

    private bool HasPoint(double x, double y) => P.Edges.SelectMany(e => Doc.LineOf(e.LineId).PointIds).Any(id => Doc.PointOf(id).Position.NearlyEquals(new Vec2(x, y), 0.01));

    private void AllValid() => Assert.All(P.Darts, d => Assert.Null(DartGeometry.Problem(Doc, P, d)));

    [Fact]
    public void Cuanto_se_lleva_en_porcentaje_o_en_medida()
    {
        TopDart();
        Assert.Equal(0.5, Darts.Fraction(Doc, piece, 0, 50, null), 9);
        Assert.Equal(0.5, Darts.Fraction(Doc, piece, 0, null, 20), 2);
        Assert.Equal(1, Darts.Fraction(Doc, piece, 0, null, 40), 9);
        Assert.Equal(1, Darts.Fraction(Doc, piece, 0, null, null), 9);
        Assert.Throws<ArgumentException>(() => Darts.Fraction(Doc, piece, 0, null, 41));
        Assert.Throws<ArgumentException>(() => Darts.Fraction(Doc, piece, 0, 0, null));
    }

    [Fact]
    public void Trasladar_con_otro_punto_de_giro_y_otra_punta()
    {
        TopDart();
        Stack.Execute(Darts.Transfer(Doc, piece, 0, lines[1], new Vec2(300, 150), 100, pivot: new Vec2(150, 200), newLengthMm: 100));
        Assert.Single(P.Darts);
        AllValid();
        Assert.Equal(100, Shape(0).LengthMm, 3);
        Assert.True(Shape(0).MouthA.NearlyEquals(new Vec2(300, 150), 0.01) || Shape(0).MouthB.NearlyEquals(new Vec2(300, 150), 0.01));
        // El taladro va con la punta.
        Near(Shape(0).Apex, Assert.Single(P.Drills).Position);
        Stack.Undo();
        Near(new(150, 250), Shape(0).Apex);
    }

    [Fact]
    public void Trasladar_una_parte_deja_la_punta_de_la_vieja_donde_estaba()
    {
        TopDart();
        Stack.Execute(Darts.Transfer(Doc, piece, 0, lines[1], new Vec2(300, 150), 50, pivot: new Vec2(150, 200), newLengthMm: 90));
        Assert.Equal(2, P.Darts.Count);
        AllValid();
        Assert.Equal(150, Shape(0).LengthMm, 1);
        Assert.Equal(90, Shape(1).LengthMm, 3);
        Assert.InRange(Shape(0).MouthMm, 19, 21);
    }

    [Fact]
    public void Se_puede_elegir_el_lado_que_no_se_mueve()
    {
        TopDart();
        var right = EdgeAt(250, 400);
        var before = (Start(right), End(right));
        Stack.Execute(Darts.Transfer(Doc, piece, 0, lines[1], new Vec2(300, 150), 100));
        Assert.NotEqual(before, (Start(right), End(right)));
        Stack.Undo();
        Stack.Execute(Darts.Transfer(Doc, piece, 0, lines[1], new Vec2(300, 150), 100, holdLineId: right));
        Assert.Equal(before, (Start(right), End(right)));
        AllValid();
    }

    [Fact]
    public void Lo_de_dentro_va_con_la_parte_que_gira()
    {
        TopDart();
        var inner = Line([new(220, 300), new(260, 330)]);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new InternalLine(inner, false)]));
            return b;
        }));
        Stack.Execute(new AddDrillCommand(piece, new Vec2(230, 280), 3));
        Stack.Execute(Darts.Transfer(Doc, piece, 0, lines[1], new Vec2(300, 150), 100));
        Assert.False(Start(inner).NearlyEquals(new Vec2(220, 300), 1));
        Assert.Equal(50, Length(inner), 6);
        Assert.DoesNotContain(P.Drills, x => x.Position.NearlyEquals(new Vec2(230, 280), 1));
        Assert.Equal(new Vec2(150, 250).DistanceTo(new Vec2(230, 280)), P.Drills.Max(x => x.Position.DistanceTo(new Vec2(150, 250))), 6);
    }

    [Fact]
    public void Las_dos_mitades_con_la_punta_en_el_mismo_sitio_no_dependen_una_de_otra()
    {
        TopDart();
        var area = Area(piece);
        Stack.Execute(Darts.Transfer(Doc, piece, 0, lines[1], new Vec2(300, 150), 50));
        Assert.NotEqual(P.Darts[0].ApexPointId, P.Darts[1].ApexPointId);
        Assert.Single(P.Drills);
        Stack.Execute(Darts.Adjust(Doc, piece, 1, null, 90));
        AllValid();
        Assert.Equal(90, Shape(1).LengthMm, 6);
        Near(new(150, 250), Shape(0).Apex);
        // Cada una con su taladro en su punta.
        Assert.Equal(2, P.Drills.Count);
        Assert.All(new[] { 0, 1 }, i => Assert.Contains(P.Drills, x => x.Position.NearlyEquals(Shape(i).Apex, 0.01)));
        Stack.Undo();
        Stack.Execute(Darts.Combine(Doc, piece, 1, 0, rotate: true, newLengthMm: 150));
        Assert.Equal(40, Shape(0).MouthMm, 3);
        Assert.Equal(area, Area(piece), 1);
        Near(Shape(0).Apex, Assert.Single(P.Drills).Position);
    }

    [Fact]
    public void Al_cambiar_el_largo_van_con_la_pinza_su_taladro_y_sus_piquetes()
    {
        TopDart();
        Stack.Execute(Darts.Adjust(Doc, piece, 0, null, 120));
        Near(new(150, 280), Assert.Single(P.Drills).Position);
        var legB = P.Darts[0].LegBLineId;
        Assert.Equal(Length(legB), P.Notches.Single(n => n.LineId == legB).AlongMm, 6);
    }

    [Fact]
    public void En_un_borde_curvo_tambien_se_reparte_se_juntan_y_se_cierra()
    {
        Vec2[] arc = [.. Enumerable.Range(0, 9).Select(i => new Vec2(1300 - i * 37.5, 400 + 30 * Math.Sin(Math.PI * i / 8)))];
        var add = new AddGeometryCommand([.. arc, new(1000, 0), new(1300, 0)],
        [
            (LineKind.Curve, [.. Enumerable.Range(0, 9).Select(VertexRef.New)]),
            (LineKind.Straight, [VertexRef.New(8), VertexRef.New(9)]),
            (LineKind.Straight, [VertexRef.New(9), VertexRef.New(10)]),
            (LineKind.Straight, [VertexRef.New(10), VertexRef.New(0)]),
        ], "x");
        Stack.Execute(add);
        var top = add.CreatedLineIds[0];
        var create = new CreatePieceCommand(add.CreatedLineIds);
        Stack.Execute(create);
        var id = create.CreatedId;
        PieceEntity Q() => Doc.PieceOf(id);
        Stack.Execute(Darts.Create(Doc, id, top, new Vec2(1150, 430), new Vec2(1150, 250), 40, 150, 0, DartPress.TowardA, true, DartAxis.Square));
        // En una curva la boca no mide 40 clavados (el corte de la curva se aproxima): se compara con la de partida.
        var mouth = DartGeometry.Shape(Doc, Q(), Q().Darts[0]).MouthMm;
        Assert.Equal(40, mouth, 1);
        var area = Area(id);
        var edge = Q().Edges.Select(e => Polyline.Closest(Doc.LinePolyline(Doc.LineOf(e.LineId)), new Vec2(1060, 420))).MinBy(x => x.Distance).Point;
        Stack.Execute(Darts.Spread(Doc, id, 0, [edge], 20));
        Assert.Equal(2, Q().Darts.Count);
        Assert.All(Q().Darts, d => Assert.Null(DartGeometry.Problem(Doc, Q(), d)));
        Stack.Execute(Darts.Combine(Doc, id, 1, 0, rotate: false));
        Assert.Equal(mouth, DartGeometry.Shape(Doc, Q(), Q().Darts[0]).MouthMm, 6);
        Assert.InRange(Area(id), area - 5, area + 5);
        Stack.Execute(Darts.Fold(Doc, id, 0, DartPress.TowardA, true, true, true, 1));
        Stack.Execute(Darts.Unfold(Doc, id, new Vec2(1150, 300)));
        Assert.Single(Q().Darts);
        Assert.InRange(Area(id), area - 5, area + 5);
    }

    [Fact]
    public void Repartir_en_la_misma_linea_mueve_el_trozo_de_en_medio()
    {
        TopDart();
        var area = Area(piece);
        Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(60, 400)], 20));
        Assert.Equal(2, P.Darts.Count);
        AllValid();
        Assert.Equal(20, Shape(0).MouthMm, 6);
        Assert.Equal(20, Shape(1).MouthMm, 6);
        Near(new(70, 400), Shape(1).MouthCenter);
        Near(new(70, 250), Shape(1).Apex);
        Assert.True(HasPoint(150, 400) && HasPoint(170, 400) && HasPoint(0, 400) && HasPoint(300, 400));
        Assert.Equal(area, Area(piece), 3);
        Assert.Equal(4, P.Notches.Count);
        Assert.Equal(2, P.Drills.Count);
    }

    [Fact]
    public void Repartir_a_los_dos_lados()
    {
        TopDart();
        Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(60, 400), new Vec2(240, 400)], 20));
        Assert.Equal([10, 10, 20], P.Darts.Select((_, i) => Math.Round(Shape(i).MouthMm, 6)).Order());
        AllValid();
        Assert.True(HasPoint(0, 400) && HasPoint(300, 400));
    }

    [Fact]
    public void Repartir_todo_quita_la_vieja()
    {
        TopDart();
        Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(60, 400)], 40));
        Assert.Equal(40, Shape(0).MouthMm, 6);
        Assert.Single(P.Darts);
        Near(new(80, 400), Shape(0).MouthCenter);
        Assert.Single(P.Drills);
        AllValid();
    }

    [Fact]
    public void Repartir_fuera_de_la_linea_avisa()
    {
        TopDart();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(300, 200)], 20)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(60, 400)], 50)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(150, 400)], 20)));
        Assert.Single(P.Darts);
    }

    [Fact]
    public void Juntar_en_la_misma_linea_deshace_el_reparto()
    {
        TopDart();
        var area = Area(piece);
        Stack.Execute(Darts.Spread(Doc, piece, 0, [new Vec2(60, 400)], 20));
        Stack.Execute(Darts.Combine(Doc, piece, 1, 0, rotate: false));
        Assert.Single(P.Darts);
        Assert.Equal(40, Shape(0).MouthMm, 6);
        Assert.Equal(area, Area(piece), 3);
        AllValid();
        Assert.Single(P.Drills);
    }

    [Fact]
    public void Juntar_la_del_costado_con_la_de_arriba_girando()
    {
        TopDart();
        SideDart();
        Stack.Execute(Darts.Combine(Doc, piece, 1, 0, rotate: true, newLengthMm: 160));
        Assert.Single(P.Darts);
        AllValid();
        Assert.True(Shape(0).MouthMm > 60, $"{Shape(0).MouthMm}");
        Assert.Equal(160, Shape(0).LengthMm, 3);
        Assert.True(HasPoint(0, 0) && HasPoint(0, 400));
        Stack.Undo();
        Assert.Equal(2, P.Darts.Count);
    }

    [Fact]
    public void No_se_junta_consigo_misma_ni_deslizando_por_una_esquina()
    {
        TopDart();
        SideDart();
        Assert.Throws<ArgumentException>(() => Darts.Combine(Doc, piece, 0, 0, true));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Darts.Combine(Doc, piece, 1, 0, rotate: false)));
    }

    [Fact]
    public void Pinza_con_holgura_abre_la_pieza_hasta_el_otro_borde()
    {
        Stack.Execute(Darts.WithFullness(Doc, piece, new Vec2(150, 400), new Vec2(150, 250), new Vec2(150, 0), 40, null, moveOther: false));
        Assert.Single(P.Darts);
        AllValid();
        Assert.Equal(40, Shape(0).MouthMm, 3);
        Assert.Equal(150, Shape(0).LengthMm, 3);
        Assert.InRange(Area(piece), 124900, 125100);
        // Un lado se queda quieto.
        Assert.True((HasPoint(0, 0) && HasPoint(0, 400)) || (HasPoint(300, 0) && HasPoint(300, 400)));
        Stack.Undo();
        Stack.Execute(Darts.WithFullness(Doc, piece, new Vec2(150, 400), new Vec2(150, 250), new Vec2(150, 0), null, 10, moveOther: true));
        Assert.Equal(2 * 400 * Math.Sin(5 * Math.PI / 180), Shape(0).MouthMm, 3);
        AllValid();
    }

    [Fact]
    public void Cambiar_la_boca_por_una_pata_o_por_las_dos()
    {
        TopDart();
        Stack.Execute(Darts.Resize(Doc, piece, 0, 60, DartSide.Both, null));
        Assert.Equal(60, Shape(0).MouthMm, 6);
        Near(new(150, 400), Shape(0).MouthCenter);
        Stack.Undo();
        Stack.Execute(Darts.Resize(Doc, piece, 0, 60, DartSide.B, null));
        Near(new(170, 400), Shape(0).MouthA);
        Near(new(110, 400), Shape(0).MouthB);
        Near(new(150, 250), Shape(0).Apex);
    }

    [Fact]
    public void Cambiar_la_boca_con_holgura_abre_hasta_el_punto_elegido()
    {
        TopDart();
        var area = Area(piece);
        Stack.Execute(Darts.Resize(Doc, piece, 0, 60, DartSide.Both, new Vec2(150, 0)));
        Assert.Equal(60, Shape(0).MouthMm, 3);
        Assert.Equal(150, Shape(0).LengthMm, 3);
        Assert.Equal(150, Shape(0).MouthCenter.X, 3);
        Assert.True(Area(piece) > area + 2000);
        AllValid();
        Stack.Undo();
        Stack.Execute(Darts.Resize(Doc, piece, 0, 20, DartSide.A, new Vec2(150, 0)));
        Assert.Equal(20, Shape(0).MouthMm, 3);
        Near(new(130, 400), Shape(0).MouthB);
        Assert.True(HasPoint(0, 0) && HasPoint(0, 400));
        Assert.False(HasPoint(300, 400));
        AllValid();
    }

    [Fact]
    public void Cerrar_y_volver_a_abrir()
    {
        TopDart();
        var (area, edges) = (Area(piece), P.Edges.Count);
        Stack.Execute(Darts.Fold(Doc, piece, 0, DartPress.TowardB, foldLine: true, drill: true, notches: true, notchType: 2));
        Assert.Empty(P.Darts);
        Assert.Equal(edges, P.Edges.Count);
        Assert.Equal(3, P.Internals.Count);
        Assert.Equal(2, P.Notches.Count(n => n.Type == 2));
        Near(new(150, 250), Assert.Single(P.Drills).Position);
        Assert.True(Area(piece) > area + 40 * 150 / 2.0 - 1);
        Stack.Execute(Darts.Unfold(Doc, piece, new Vec2(150, 380)));
        Assert.Single(P.Darts);
        Assert.Equal(DartPress.TowardB, P.Darts[0].Press);
        Assert.Empty(P.Internals);
        Assert.Equal(area, Area(piece), 3);
        Assert.Equal(2, P.Notches.Count);
        AllValid();
    }

    [Fact]
    public void Cerrar_sin_nada_de_mas_y_abrir_donde_no_hay()
    {
        TopDart();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Darts.Unfold(Doc, piece, new Vec2(150, 380))));
        Stack.Execute(Darts.Fold(Doc, piece, 0, DartPress.TowardA, false, false, false, 1));
        Assert.Equal(2, P.Internals.Count);
        Assert.Empty(P.Notches);
        Assert.Empty(P.Drills);
    }

    [Theory]
    [InlineData(DartEqualize.KeepA)]
    [InlineData(DartEqualize.KeepB)]
    [InlineData(DartEqualize.Average)]
    public void Igualar_patas(DartEqualize mode)
    {
        Stack.Execute(Darts.Create(Doc, piece, lines[2], new Vec2(150, 400), new Vec2(190, 250), 40, null, 0, DartPress.TowardA, true));
        double A() => Shape(0).Apex.DistanceTo(Shape(0).MouthA);
        double B() => Shape(0).Apex.DistanceTo(Shape(0).MouthB);
        var (a, b) = (A(), B());
        Stack.Execute(Darts.Equalize(Doc, piece, 0, mode));
        var expected = mode == DartEqualize.KeepA ? a : mode == DartEqualize.KeepB ? b : (a + b) / 2;
        Assert.Equal(expected, A(), 6);
        Assert.Equal(expected, B(), 6);
    }
}
