using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.47: cambiar una curva que pasa por varias piezas, y la sisa con la copa de la manga a la vez.</summary>
public class CurveReshapeTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public CurveReshapeTests() => stack = new UndoStack(doc);

    /// <summary>Pieza con una curva arriba (la primera línea), de x0 a x1 a la altura y; el resto, un rectángulo por debajo.</summary>
    private (int Piece, int Curve, IReadOnlyList<int> Points) Panel(double x0, double x1, double y, double sag, double dy = 0)
    {
        // Se dibuja lejos y se lleva a su sitio, como al juntar dos piezas en la mesa.
        var away = new Vec2(0, 5000 * (doc.Pieces.Count + 1));
        Vec2[] top = [.. Enumerable.Range(0, 5).Select(i => new Vec2(x0 + (x1 - x0) * i / 4, y + dy + sag * 4 * (i / 4.0) * (1 - i / 4.0)))];
        var g = new AddGeometryCommand([.. top.Append(new Vec2(x1, dy)).Append(new Vec2(x0, dy)).Select(p => p + away)],
        [
            (LineKind.Curve, [.. Enumerable.Range(0, 5).Select(VertexRef.New)]), (LineKind.Straight, [VertexRef.New(4), VertexRef.New(5)]),
            (LineKind.Straight, [VertexRef.New(5), VertexRef.New(6)]), (LineKind.Straight, [VertexRef.New(6), VertexRef.New(0)]),
        ], "C");
        stack.Execute(g);
        var create = new CreatePieceCommand(g.CreatedLineIds, $"P{doc.Pieces.Count}", 10);
        stack.Execute(create);
        stack.Execute(PieceMoves.Move(doc, create.CreatedId, away * -1));
        return (create.CreatedId, g.CreatedLineIds[0], g.CreatedPointIds);
    }

    private Vec2 At(int point) => doc.PointOf(point).Position;

    [Fact]
    public void Dos_piezas_juntas_se_mueven_como_una_sola_curva()
    {
        var a = Panel(0, 200, 300, 0);
        var b = Panel(200, 400, 300, 0);
        // Se baja la unión: las dos puntas van juntas y lo demás, cada vez menos.
        stack.Execute(CurveReshape.Make(doc, [a.Curve, b.Curve], a.Points[4], new Vec2(0, -20), null, null));
        Assert.Equal(new Vec2(200, 280), At(a.Points[4]));
        Assert.Equal(new Vec2(200, 280), At(b.Points[0]));
        Assert.Equal(290, At(a.Points[2]).Y, 6);
        Assert.Equal(290, At(b.Points[2]).Y, 6);
        Assert.Equal(300, At(a.Points[0]).Y, 6);
        Assert.Equal(300, At(b.Points[4]).Y, 6);
        stack.Undo();
        Assert.Equal(300, At(b.Points[0]).Y, 6);
    }

    [Fact]
    public void Solo_entre_los_limites()
    {
        var a = Panel(0, 200, 300, 0);
        var b = Panel(200, 400, 300, 0);
        stack.Execute(CurveReshape.Make(doc, [a.Curve, b.Curve], a.Points[4], new Vec2(0, -20), 100, 100));
        Assert.Equal(300, At(a.Points[2]).Y, 6);
        Assert.Equal(290, At(a.Points[3]).Y, 6);
        Assert.Equal(290, At(b.Points[1]).Y, 6);
        Assert.Equal(300, At(b.Points[2]).Y, 6);
    }

    [Fact]
    public void Un_punto_de_en_medio_y_piezas_dibujadas_en_cualquier_sentido()
    {
        var a = Panel(0, 200, 300, 30);
        var b = Panel(400, 200, 300, 30); // dibujada al revés
        stack.Execute(CurveReshape.Make(doc, [a.Curve, b.Curve], a.Points[2], new Vec2(0, 12), null, null));
        Assert.Equal(342, At(a.Points[2]).Y, 6);
        // La unión sigue unida.
        Assert.True(At(a.Points[4]).NearlyEquals(At(b.Points[4]), 1e-9));
        Assert.InRange(At(a.Points[4]).Y, 305, 311);
        Assert.Equal(300, At(b.Points[0]).Y, 6);
    }

    [Fact]
    public void Las_piezas_separadas_se_mueven_igual_y_la_reflejada_al_contrario()
    {
        var a = Panel(0, 200, 300, 0);
        var b = Panel(260, 460, 300, 0);
        stack.Execute(CurveReshape.Make(doc, [a.Curve, b.Curve], a.Points[4], new Vec2(5, -20), null, null));
        Assert.Equal(new Vec2(265, 280), At(b.Points[0]));
        stack.Undo();
        // La segunda, puesta en espejo: se unen por sus puntas de la izquierda y de la izquierda.
        var c = Panel(-60, -260, 300, 0);
        stack.Execute(CurveReshape.Make(doc, [a.Curve, c.Curve], a.Points[0], new Vec2(5, -20), null, null));
        Assert.Equal(new Vec2(5, 280), At(a.Points[0]));
        Assert.True(At(c.Points[0]).NearlyEquals(new Vec2(-55, 280), 1e-9), At(c.Points[0]).ToString());
    }

    [Fact]
    public void La_costura_de_al_lado_acompana_a_la_punta()
    {
        var a = Panel(0, 200, 300, 0);
        var b = Panel(200, 400, 300, 0);
        stack.Execute(CurveReshape.Make(doc, [a.Curve, b.Curve], a.Points[4], new Vec2(0, -20), null, null));
        var side = doc.PieceOf(a.Piece).Edges[1].LineId;
        Assert.Equal(280, doc.LineLength(doc.LineOf(side)), 6);
        Assert.Equal(280, doc.LineLength(doc.LineOf(doc.PieceOf(b.Piece).Edges[3].LineId)), 6);
    }

    [Fact]
    public void Lo_que_no_vale_lo_dice()
    {
        var a = Panel(0, 200, 300, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(CurveReshape.Make(doc, [], a.Points[4], new Vec2(0, -20), null, null)));
        Assert.Contains("punto", Assert.Throws<ArgumentException>(() => stack.Execute(CurveReshape.Make(doc, [a.Curve], a.Points[5], new Vec2(0, -20), null, null))).Message);
        Assert.Throws<ArgumentException>(() => stack.Execute(CurveReshape.Make(doc, [a.Curve], a.Points[2], Vec2.Zero, null, null)));
    }

    // ── Sisa y manga ─────────────────────────────────────────────────────

    private (int[] Armhole, int Move, int Cap, int CapPoint) Shirt()
    {
        // Sisa: dos curvas que bajan a la axila. Copa: una curva que sube desde sus dos axilas.
        var front = Panel(0, 150, 400, -60);
        var back = Panel(150, 300, 400, -60);
        var sleeve = Panel(800, 1130, 300, 90);
        return ([front.Curve, back.Curve], front.Points[4], sleeve.Curve, sleeve.Points[2]);
    }

    private double Length(params int[] lines) => lines.Sum(l => doc.LineLength(doc.LineOf(l)));

    [Fact]
    public void La_copa_se_mueve_la_parte_que_se_dice()
    {
        var s = Shirt();
        var (arm, cap) = (At(s.Move), At(s.CapPoint));
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([s.Cap], [new CurveMove(s.CapPoint, CurveWay.Same, 200)]), new Vec2(6, 10)));
        Assert.True((At(s.Move) - arm).NearlyEquals(new Vec2(6, 10), 1e-9));
        Assert.True((At(s.CapPoint) - cap).NearlyEquals(new Vec2(12, 20), 1e-9));
        stack.Undo();
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([s.Cap], [new CurveMove(s.CapPoint, CurveWay.Vertical, -50)]), new Vec2(6, 10)));
        Assert.True((At(s.CapPoint) - cap).NearlyEquals(new Vec2(0, -5), 1e-9));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-15)]
    public void Sin_decir_cuanto_la_copa_crece_lo_mismo_que_la_sisa(double up)
    {
        var s = Shirt();
        var (arm, cap) = (Length(s.Armhole), Length(s.Cap));
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([s.Cap], [new CurveMove(s.CapPoint, CurveWay.Vertical)]), new Vec2(0, up)));
        var grown = Length(s.Armhole) - arm;
        Assert.True(Math.Abs(grown) > 0.5);
        Assert.Equal(cap + grown, Length(s.Cap), 2);
    }

    [Fact]
    public void Al_bajar_la_axila_bajan_las_dos_puntas_de_la_copa()
    {
        var s = Shirt();
        var left = doc.LineOf(s.Cap).StartPointId;
        var right = doc.LineOf(s.Cap).EndPointId;
        var (l, r, top) = (At(left), At(right), At(s.CapPoint));
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([s.Cap], [new CurveMove(left, CurveWay.Same, 100)], BothEnds: true), new Vec2(3, -10)));
        Assert.True((At(left) - l).NearlyEquals(new Vec2(3, -10), 1e-9));
        Assert.True((At(right) - r).NearlyEquals(new Vec2(-3, -10), 1e-9));
        Assert.True((At(s.CapPoint) - top).Length < 0.5);
    }

    [Fact]
    public void Si_no_puede_crecer_lo_mismo_lo_dice()
    {
        var s = Shirt();
        // Una copa recta mide lo mismo por mucho que su punto se mueva a lo largo de ella.
        var flat = Panel(2000, 2330, 300, 0);
        Assert.Contains("no puede", Assert.Throws<ArgumentException>(() => stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([flat.Curve], [new CurveMove(flat.Points[2], CurveWay.Horizontal)]),
            new Vec2(0, -25)))).Message);
        Assert.Contains("distintas", Assert.Throws<ArgumentException>(() => stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup(s.Armhole, [new CurveMove(s.Move)]),
            new Vec2(0, 60)))).Message);
    }

    // ── La forma de la copa (la del libro de patronaje: plana en las axilas y arriba, recta en medio) ──

    /// <summary>Copa como la del libro: 8 axila del delantero, 13–14 recta, 1 lo más alto, 17–16 recta y 7 axila de la espalda.</summary>
    private (int Cap, IReadOnlyList<int> Points) BookCap()
    {
        Vec2[] p = [new(0, 0), new(30, 1), new(57, 9.5), new(78, 29), new(92, 48), new(106, 67), new(130, 91), new(170, 102), new(212, 96), new(239, 75), new(269.5, 47), new(300, 19), new(320, 4), new(340, 0), new(300, -400), new(40, -400)];
        var g = new AddGeometryCommand([.. p.Select(q => q + new Vec2(3000, 0))],
            [(LineKind.Curve, [.. Enumerable.Range(0, 14).Select(VertexRef.New)]), (LineKind.Straight, [VertexRef.New(13), VertexRef.New(14)]), (LineKind.Straight, [VertexRef.New(14), VertexRef.New(15)]), (LineKind.Straight, [VertexRef.New(15), VertexRef.New(0)])], "Manga");
        stack.Execute(g);
        stack.Execute(new CreatePieceCommand(g.CreatedLineIds, "Manga", 10));
        return (g.CreatedLineIds[0], g.CreatedPointIds);
    }

    private double Slope(int line, double part)
    {
        var poly = doc.LinePolyline(doc.LineOf(line));
        var t = Polyline.AtDistance(poly, Polyline.Length(poly) * part).Tangent;
        return Math.Atan2(t.Y, t.X) * 180 / Math.PI;
    }

    /// <summary>Lo que se separa el punto de en medio de la recta de sus dos vecinos.</summary>
    private double Bend(IReadOnlyList<int> p, int middle) => Polyline.Closest([At(p[middle - 1]), At(p[middle + 1])], At(p[middle])).Distance;

    [Theory]
    [InlineData(0, -20)]
    [InlineData(12, -15)]
    [InlineData(-8, 12)]
    public void Al_mover_las_axilas_la_copa_sigue_plana_en_las_puntas_y_arriba_y_recta_en_medio(double x, double y)
    {
        var s = Shirt();
        var (cap, p) = BookCap();
        var before = (Start: Slope(cap, 0), End: Slope(cap, 1), Top: At(p[7]));
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([cap], [new CurveMove(p[0], CurveWay.Same, 100)], BothEnds: true), new Vec2(x, y)));
        Assert.InRange(Slope(cap, 0) - before.Start, -2, 2);
        Assert.InRange(Slope(cap, 1) - before.End, -2, 2);
        Assert.Equal(before.Top, At(p[7]));
        // Arriba no sale un pico: sus vecinos siguen casi a la misma altura.
        Assert.InRange(At(p[7]).Y - At(p[8]).Y, 4, 9);
        Assert.InRange(Bend(p, 4), 0, 0.05);
        Assert.InRange(Bend(p, 10), 0, 0.05);
    }

    [Fact]
    public void Al_subir_lo_alto_de_la_copa_tambien()
    {
        var s = Shirt();
        var (cap, p) = BookCap();
        var (start, end) = (Slope(cap, 0), Slope(cap, 1));
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]), new CurveGroup([cap], [new CurveMove(p[7], CurveWay.Vertical, 100)]), new Vec2(0, 15)));
        Assert.Equal(117, At(p[7]).Y, 6);
        Assert.InRange(Slope(cap, 0) - start, -2, 2);
        Assert.InRange(Slope(cap, 1) - end, -2, 2);
        Assert.InRange(Bend(p, 4), 0, 0.05);
        Assert.InRange(At(p[7]).Y - At(p[8]).Y, 5, 8);
    }

    // ── Varios puntos a la vez ───────────────────────────────────────────

    [Fact]
    public void Varios_puntos_de_la_sisa_y_de_la_copa_cada_uno_con_lo_suyo()
    {
        var s = Shirt();
        var (cap, p) = BookCap();
        var front = doc.LineOf(s.Armhole[0]);
        var back = doc.LineOf(s.Armhole[1]);
        // Los dos hombros salen hacia fuera (uno al contrario que el otro), la axila se queda y la copa sube el doble.
        var (f, b, under, top) = (At(front.StartPointId), At(back.EndPointId), At(s.Move), At(p[7]));
        stack.Execute(CurveReshape.ArmholeSleeve(doc,
            new CurveGroup(s.Armhole, [new CurveMove(front.StartPointId, CurveWay.Horizontal), new CurveMove(back.EndPointId, CurveWay.Horizontal, -100), new CurveMove(s.Move, Percent: 0)]),
            new CurveGroup([cap], [new CurveMove(p[7], CurveWay.Vertical, 200), new CurveMove(p[0], CurveWay.Vertical, -50), new CurveMove(p[13], CurveWay.Vertical, -50)]), new Vec2(5, 0)));
        Assert.True((At(front.StartPointId) - f).NearlyEquals(new Vec2(5, 0), 1e-9));
        Assert.True((At(back.EndPointId) - b).NearlyEquals(new Vec2(-5, 0), 1e-9));
        Assert.Equal(under, At(s.Move));
        Assert.True((At(p[7]) - top).NearlyEquals(new Vec2(0, 10), 1e-9));
        Assert.Equal(-2.5, At(p[0]).Y, 6);
        Assert.Equal(-2.5, At(p[13]).Y, 6);
        stack.Undo();
        Assert.Equal(top, At(p[7]));
    }

    [Fact]
    public void Los_que_no_dicen_cuanto_se_reparten_lo_que_falta_para_que_case()
    {
        var s = Shirt();
        var (cap, p) = BookCap();
        var ease = Length(cap) - Length(s.Armhole);
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move)]),
            new CurveGroup([cap], [new CurveMove(p[0], CurveWay.Vertical, -50), new CurveMove(p[13], CurveWay.Vertical, -50), new CurveMove(p[7], CurveWay.Vertical)]), new Vec2(0, 14)));
        Assert.Equal(-7, At(p[0]).Y, 6);
        Assert.Equal(ease, Length(cap) - Length(s.Armhole), 2);
    }

    [Fact]
    public void Si_solo_se_mueven_las_puntas_de_la_sisa_la_axila_se_queda()
    {
        var s = Shirt();
        var front = doc.LineOf(s.Armhole[0]);
        var under = At(s.Move);
        var left = doc.LineOf(s.Cap).StartPointId;
        // En esta sisa inventada lo más lejos de la recta entre los hombros está en medio de cada curva, no en la unión: se dice que se quede.
        stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(front.StartPointId), new CurveMove(s.Move, Percent: 0)]), new CurveGroup([s.Cap], [new CurveMove(left, Percent: 100)]), new Vec2(4, 4)));
        Assert.Equal(under, At(s.Move));
        Assert.Throws<ArgumentException>(() => stack.Execute(CurveReshape.ArmholeSleeve(doc, new CurveGroup(s.Armhole, [new CurveMove(s.Move, Percent: 0)]), new CurveGroup([s.Cap], [new CurveMove(left)]), new Vec2(4, 4))));
    }

    [Fact]
    public void Se_sabe_que_otra_axila_va_incluida()
    {
        var (cap, p) = BookCap();
        int? Other(bool both, params CurveMove[] moves) => CurveReshape.OtherEnd(doc, new CurveGroup([cap], moves, both));
        Assert.Equal(p[13], Other(true, new CurveMove(p[0])));
        Assert.Equal(p[0], Other(true, new CurveMove(p[13]), new CurveMove(p[7])));
        Assert.Null(Other(false, new CurveMove(p[0])));
        Assert.Null(Other(true, new CurveMove(p[7])));
        Assert.Null(Other(true, new CurveMove(p[0], Percent: 0)));
        Assert.Null(Other(true, new CurveMove(p[0]), new CurveMove(p[13], Percent: 0)));
    }
}
