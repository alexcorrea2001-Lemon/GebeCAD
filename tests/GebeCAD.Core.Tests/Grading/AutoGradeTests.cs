using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.36: reglas que se calculan solas para que algo se cumpla en todas las tallas.</summary>
public class AutoGradeTests : LinesFixture
{
    private int Steps => Doc.Sizes.StepCount;
    private int Base => Doc.Sizes.BaseIndex;

    private double[] Each(double mm) => [.. Enumerable.Repeat(mm, Steps)];

    private void Grade(int point, double x, double y) => Stack.Execute(new SetGradeCommand(point, Enumerable.Repeat(new Vec2(x, y), Steps).ToArray()));

    private int At(double x, double y) => Doc.Points.First(p => p.Position.NearlyEquals(new Vec2(x, y), 0.01)).Id;

    private Vec2 In(int point, int size) => Doc.GradedPosition(Doc.PointOf(point), size);

    /// <summary>Línea de dentro de la pieza, con sus dos puntos.</summary>
    private (int Line, int A, int B) Inside(int piece, Vec2 a, Vec2 b)
    {
        var line = Line([a, b]);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([.. d.PieceOf(piece).Internals, new InternalLine(line, false)]));
            return batch;
        }));
        return (line, Doc.LineOf(line).StartPointId, Doc.LineOf(line).EndPointId);
    }

    [Fact]
    public void Igualar_largo_en_horizontal_crece_lo_mismo_que_la_otra()
    {
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 50), new(80, 50)]);
        var c = Line([new(0, 90), new(0, 120)]);
        Grade(Doc.LineOf(b).EndPointId, 6, 0);
        Grade(Doc.LineOf(c).EndPointId, 0, 1);
        var end = Doc.LineOf(a).EndPointId;
        Stack.Execute(AutoGrade.MatchLine(Doc, a, end, [b, c], horizontal: true));
        for (var k = 0; k < Doc.Sizes.Count; k++) Near(new Vec2(100 + 7 * (k - Base), 0), In(end, k), 0.001);
        // En vertical, una línea horizontal no puede encoger: se dice.
        Assert.Throws<ArgumentException>(() => AutoGrade.MatchLine(Doc, a, end, [b], horizontal: false));
    }

    [Fact]
    public void Igualar_largo_en_una_linea_inclinada_y_en_vertical()
    {
        var a = Line([new(0, 0), new(30, 40)]);
        var b = Line([new(0, 100), new(50, 100)]);
        Grade(Doc.LineOf(b).EndPointId, 5, 0);
        var end = Doc.LineOf(a).EndPointId;
        Stack.Execute(AutoGrade.MatchLine(Doc, a, end, [b], horizontal: false));
        for (var k = 0; k < Doc.Sizes.Count; k++)
        {
            Assert.Equal(30, In(end, k).X, 6);
            Assert.Equal(50 + 5 * (k - Base), Doc.ForSize(k).LineLength(Doc.LineOf(a)), 3);
        }
    }

    [Fact]
    public void Mantener_el_angulo_del_punto()
    {
        Box();
        Grade(At(160, 0), 10, 0);
        Grade(At(0, 100), 0, 4);
        var corner = At(0, 0);
        Stack.Execute(new SetGradeCommand(corner, null));
        Grade(At(160, 0), 10, 6);
        Stack.Execute(AutoGrade.KeepAngle(Doc, corner));
        for (var k = 0; k < Doc.Sizes.Count; k++)
        {
            var (u, v) = (In(At(160, 0), k) - In(corner, k), In(At(0, 100), k) - In(corner, k));
            Assert.Equal(0, u.Dot(v) / u.Length / v.Length, 6);
        }
    }

    [Fact]
    public void Mantener_el_angulo_en_la_esquina_de_al_lado()
    {
        // Esquina de 45° en el origen: el punto se gradúa para que siga a 45° aunque el otro lado gire.
        Line([new(0, 0), new(100, 0)]);
        Line([new(0, 0), new(50, 50)]);
        var (apex, other, moved) = (At(0, 0), At(100, 0), At(50, 50));
        Grade(other, 0, 5);
        double Angle(int k)
        {
            var (u, v) = (In(other, k) - Doc.PointOf(apex).Position, In(moved, k) - Doc.PointOf(apex).Position);
            return (Math.Atan2(v.Y, v.X) - Math.Atan2(u.Y, u.X)) * 180 / Math.PI;
        }
        Stack.Execute(AutoGrade.KeepAngleEdge(Doc, moved, apex, other, GradeWay.X, null));
        for (var k = 0; k < Doc.Sizes.Count; k++)
        {
            Assert.Equal(45, Angle(k), 6);
            Assert.Equal(50, In(moved, k).Y, 6);
        }
        Stack.Execute(AutoGrade.KeepAngleEdge(Doc, moved, apex, other, GradeWay.Length, Each(3)));
        for (var k = 0; k < Doc.Sizes.Count; k++)
        {
            Assert.Equal(45, Angle(k), 6);
            Assert.Equal(50 * Math.Sqrt(2) + 3 * (k - Base), In(moved, k).Length, 6);
        }
    }

    [Fact]
    public void Paralela_en_todas_las_tallas()
    {
        Line([new(0, 0), new(30, 40)]);
        var (still, moved) = (At(0, 0), At(30, 40));
        Grade(still, 4, 0);
        Stack.Execute(AutoGrade.Parallel(Doc, moved, still, GradeWay.X, null));
        Near(new Vec2(34, 40), In(moved, Base + 1), 1e-6);
        Stack.Execute(AutoGrade.Parallel(Doc, moved, still, GradeWay.Y, null));
        // Sin moverse en horizontal (salvo lo que ya crecía), sube o baja hasta quedar paralela.
        var v = In(moved, Base + 1) - In(still, Base + 1);
        Assert.Equal(4.0 / 3, v.Y / v.X, 6);
        Stack.Execute(AutoGrade.Parallel(Doc, moved, still, GradeWay.Length, Each(5)));
        Near(new Vec2(34 + 3, 44), In(moved, Base + 1), 1e-6);
        Stack.Execute(AutoGrade.Parallel(Doc, moved, still, GradeWay.Length, null));
        Near(new Vec2(34, 40), In(moved, Base + 1), 1e-6);
    }

    [Fact]
    public void A_distancia_fija_por_la_linea()
    {
        var line = Line([new(0, 0), new(100, 0)]);
        Grade(Doc.LineOf(line).EndPointId, 10, 0);
        Stack.Execute(LineEdits.InsertPoint(Doc, line, 30));
        var middle = At(30, 0);
        Assert.Equal(3, Doc.PointOf(middle).Grade![0].X, 6);
        Stack.Execute(AutoGrade.AlongLine(Doc, middle, line, Doc.LineOf(line).StartPointId, null));
        Near(new Vec2(30, 0), In(middle, Base + 2), 1e-6);
        Stack.Execute(AutoGrade.AlongLine(Doc, middle, line, Doc.LineOf(line).EndPointId, Each(1)));
        // A 70 del final, y 1 más por talla.
        Near(new Vec2(110 - 71, 0), In(middle, Base + 1), 1e-6);
    }

    [Fact]
    public void Un_piquete_tambien_se_gradua_por_su_linea()
    {
        var (piece, lines) = Box();
        Grade(At(160, 0), 10, 0);
        Stack.Execute(new AddNotchCommand(piece, lines[0], 40));
        Notch In(int k) => Doc.ForSize(k).PieceOf(piece).Notches[0];
        // Sin regla crece con la línea: a la misma parte del camino (0.37.2).
        Assert.Equal(42.5, In(Base + 1).AlongMm, 6);
        Stack.Execute(AutoGrade.NotchAlong(Doc, piece, 0, fromEnd: true, Each(0)));
        Assert.Equal(40, Doc.PieceOf(piece).Notches[0].AlongMm, 6);
        Assert.Equal(50, In(Base + 1).AlongMm, 6);
        Stack.Execute(AutoGrade.NotchAlong(Doc, piece, 0, fromEnd: false, Each(2)));
        Assert.Equal(44, In(Base + 2).AlongMm, 6);
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(44, back.ForSize(Base + 2).PieceOf(piece).Notches[0].AlongMm, 6);
        Assert.Equal(Doc.PieceOf(piece).Notches, back.PieceOf(piece).Notches);
        // Una talla más: el salto nuevo repite el último.
        Stack.Execute(new SetSizeTableCommand([.. Doc.Sizes.Names, "46"], Base));
        Assert.Equal(46, In(Base + 3).AlongMm, 6);
    }

    [Fact]
    public void La_punta_de_dentro_llega_al_contorno_en_todas_las_tallas()
    {
        var (piece, _) = Box();
        Grade(At(160, 0), 10, 0);
        Grade(At(160, 100), 20, 0);
        var (_, a, b) = Inside(piece, new(60, 50), new(160, 50));
        Stack.Execute(AutoGrade.ToContour(Doc, b, horizontal: true));
        Near(new Vec2(175, 50), In(b, Base + 1), 1e-6);
        // Paralela a la de la base, con el otro extremo graduado.
        Grade(a, 0, 10);
        Stack.Execute(AutoGrade.ToContourParallel(Doc, b, a));
        Near(new Vec2(176, 60), In(b, Base + 1), 1e-6);
        Assert.Throws<ArgumentException>(() => AutoGrade.ToContour(Doc, At(160, 0), horizontal: true));
    }

    [Fact]
    public void La_linea_de_dentro_se_desplaza_en_paralelo_y_llega_al_contorno()
    {
        var (piece, _) = Box();
        Grade(At(160, 0), 10, 0);
        Grade(At(160, 100), 10, 0);
        var (line, a, b) = Inside(piece, new(0, 50), new(160, 50));
        Stack.Execute(AutoGrade.ToContourOffset(Doc, line, Each(3), a, b));
        Near(new Vec2(0, 53), In(a, Base + 1), 1e-6);
        Near(new Vec2(170, 53), In(b, Base + 1), 1e-6);
        Near(new Vec2(150, 47), In(b, Base - 1), 1e-6);
    }

    [Fact]
    public void Por_desplazamiento_de_los_bordes()
    {
        var (piece, _) = Box();
        var corner = At(160, 0);
        // El bajo baja 2 y el costado sale 5 por talla: la esquina va a (165, -2).
        Stack.Execute(AutoGrade.Offset(Doc, piece, corner, Each(2), Each(5)));
        Near(new Vec2(165, -2), In(corner, Base + 1), 1e-6);
        Near(new Vec2(155, 2), In(corner, Base - 1), 1e-6);
        Stack.Undo();
        // Con los dos valores distintos por talla.
        Stack.Execute(AutoGrade.Offset(Doc, piece, corner, Each(0), [1, 2, 3, 4]));
        Near(new Vec2(163, 0), In(corner, Base + 1), 1e-6);
        Near(new Vec2(158, 0), In(corner, Base - 1), 1e-6);
        Assert.Throws<ArgumentException>(() => AutoGrade.Offset(Doc, piece, corner, [1, 2], Each(0)));
    }

    [Fact]
    public void Un_crecimiento_para_todos_los_saltos_o_uno_por_salto()
    {
        Assert.Equal([5, 5, 5, 5], AutoGrade.Growth([5], 4));
        Assert.Equal([1, 2, 3, 4], AutoGrade.Growth([1, 2, 3, 4], 4));
        Assert.Throws<ArgumentException>(() => AutoGrade.Growth([1, 2], 4));
    }

    /// <summary>
    /// 0.37.2: un piquete sin regla propia cae en el mismo sitio de la costura en todas las tallas, da igual en qué sentido se dibujó la línea: así las
    /// dos piezas de una costura siguen casando.
    /// </summary>
    [Fact]
    public void Un_piquete_sin_regla_crece_con_su_linea()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var places = new List<double>();
        foreach (var (x, up) in new[] { (0.0, true), (500.0, false) })
        {
            Vec2[] p = [new(x, 0), new(x + 200, 0), new(x + 200, 100), new(x, 100)];
            int[][] lines = [[0, 1], up ? [1, 2] : [2, 1], [2, 3], [3, 0]];
            var draw = new AddGeometryCommand(p, [.. lines.Select(l => (LineKind.Straight, l.Select(VertexRef.New).ToArray()))], "Pieza");
            stack.Execute(draw);
            var create = new CreatePieceCommand(draw.CreatedLineIds);
            stack.Execute(create);
            foreach (var i in new[] { 2, 3 }) stack.Execute(new SetGradeCommand(draw.CreatedPointIds[i], [.. Enumerable.Repeat(new Vec2(0, 10), doc.Sizes.StepCount)]));
            // A 40 desde abajo en las dos.
            stack.Execute(new AddNotchCommand(create.CreatedId, draw.CreatedLineIds[1], up ? 40 : 60));
            var sized = doc.ForSize(doc.Sizes.BaseIndex + 1);
            var piece = sized.PieceOf(create.CreatedId);
            var (outer, _) = sized.NotchGeometry(piece, piece.Notches[0]);
            places.Add(outer.Y);
        }
        Assert.Equal(44, places[0], 1e-6);
        Assert.Equal(44, places[1], 1e-6);
    }
}
