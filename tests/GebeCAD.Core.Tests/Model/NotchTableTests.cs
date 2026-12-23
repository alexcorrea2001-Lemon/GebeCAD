using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.29: tabla de piquetes con las formas y el orden de AccuMark, piquete con ángulo y piquete en cruce.</summary>
public class NotchTableTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;
    private readonly int bottom; // de (0,0) a (200,0); el interior queda por encima

    public NotchTableTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 200, 100);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, seamMm: 0);
        stack.Execute(c);
        piece = c.CreatedId;
        bottom = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y) < 1e-9)).Id;
    }

    private IReadOnlyList<IReadOnlyList<Vec2>> Shape(int type, double at = 100, double angle = 0)
    {
        stack.Execute(new AddNotchCommand(piece, bottom, at, false, type, angle));
        return doc.NotchLines(doc.PieceOf(piece), doc.PieceOf(piece).Notches[^1]);
    }

    private static void Same(Vec2 expected, Vec2 actual) => Assert.True(actual.NearlyEquals(expected, 1e-6), $"{actual} ≠ {expected}");

    [Fact]
    public void La_tabla_de_serie_tiene_las_formas_en_el_orden_de_AccuMark() =>
        Assert.Equal([NotchShape.Slit, NotchShape.T, NotchShape.V, NotchShape.Castle, NotchShape.LeftCheck, NotchShape.RightCheck, NotchShape.U],
            doc.NotchTypes.Select(t => t.Shape));

    [Theory]
    [InlineData(NotchShape.Slit, false, false)]
    [InlineData(NotchShape.T, false, true)]
    [InlineData(NotchShape.V, true, false)]
    [InlineData(NotchShape.Castle, true, true)]
    [InlineData(NotchShape.LeftCheck, true, false)]
    [InlineData(NotchShape.RightCheck, true, false)]
    [InlineData(NotchShape.U, true, true)]
    public void Cada_forma_pide_sus_medidas(NotchShape shape, bool edge, bool inside)
    {
        Assert.Equal(edge, NotchType.UsesEdge(shape));
        Assert.Equal(inside, NotchType.UsesInside(shape));
    }

    [Fact]
    public void Recto_es_un_corte_de_5_mm_hacia_dentro()
    {
        var line = Assert.Single(Shape(1));
        Assert.Equal(2, line.Count);
        Same(new Vec2(100, 0), line[0]);
        Same(new Vec2(100, 5), line[1]);
    }

    [Fact]
    public void V_con_su_ancho_y_su_profundidad()
    {
        stack.Execute(new SetNotchTypesCommand([new NotchType(NotchShape.V, 8, 0, 6)]));
        var line = Assert.Single(Shape(1));
        var xs = line.Select(p => p.X).Order().ToArray();
        Assert.Equal(3, line.Count);
        Assert.Equal(96, xs[0], 6);
        Assert.Equal(104, xs[2], 6);
        Same(new Vec2(100, 6), line[1]);
    }

    [Fact]
    public void Profundidad_negativa_sale_hacia_fuera()
    {
        stack.Execute(new SetNotchTypesCommand([new NotchType(NotchShape.Castle, 6, 4, -5)]));
        var line = Assert.Single(Shape(1));
        Assert.Equal(4, line.Count);
        Assert.Equal(-5, line.Min(p => p.Y), 6);
        Assert.Equal(4, Math.Abs(line[1].X - line[2].X), 6);
        Assert.Equal(6, Math.Abs(line[0].X - line[3].X), 6);
    }

    [Fact]
    public void La_T_son_dos_trazos()
    {
        var lines = Shape(2);
        Assert.Equal(2, lines.Count);
        Assert.Equal(doc.NotchTypes[1].InsideMm, lines[1][0].DistanceTo(lines[1][1]), 6);
        Assert.All(lines[1], p => Assert.Equal(5, p.Y, 6));
    }

    [Fact]
    public void Las_V_inclinadas_van_cada_una_a_su_lado()
    {
        var left = Assert.Single(Shape(5, 60))[1];
        var right = Assert.Single(Shape(6, 140))[1];
        Assert.NotEqual(Math.Sign(left.X - 60), Math.Sign(right.X - 140));
    }

    [Fact]
    public void Con_angulo_se_inclina_y_mide_lo_mismo()
    {
        var line = Assert.Single(Shape(1, 100, 45));
        Assert.Equal(5, line[0].DistanceTo(line[1]), 6);
        Assert.Equal(5 * Math.Sqrt(0.5), line[1].Y, 6);
    }

    [Fact]
    public void Numero_que_no_esta_en_la_tabla_da_error() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddNotchCommand(piece, bottom, 100, false, 8)));

    [Theory]
    [InlineData(0)]
    [InlineData(80)]
    public void Medidas_imposibles_no_entran(double depth) =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetNotchTypesCommand([new NotchType(NotchShape.Slit, 0, 0, depth)])));

    [Fact]
    public void No_se_puede_quitar_de_la_tabla_un_numero_en_uso()
    {
        Shape(3);
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetNotchTypesCommand([.. NotchType.Default.Take(2)])));
    }

    [Fact]
    public void Cambiar_y_quitar_un_piquete()
    {
        Shape(1);
        stack.Execute(new ChangeNotchCommand(piece, 0, 3, 10));
        Assert.Equal((3, 10.0), (doc.PieceOf(piece).Notches[0].Type, doc.PieceOf(piece).Notches[0].AngleDeg));
        stack.Execute(new RemoveNotchCommand(piece, 0));
        Assert.Empty(doc.PieceOf(piece).Notches);
        stack.Undo();
        Assert.Single(doc.PieceOf(piece).Notches);
    }

    private int Inner(double x1, double x2)
    {
        var l = Construct.Line((null, new Vec2(x1, 30)), (null, new Vec2(x2, 80)));
        stack.Execute(l);
        return l.CreatedLineIds[0];
    }

    [Fact]
    public void En_cruce_se_pone_donde_llega_la_linea_alargada_y_la_sigue()
    {
        var inner = Inner(60, 60);
        stack.Execute(new AddCrossNotchCommand(piece, bottom, inner, 1));
        var notch = doc.PieceOf(piece).Notches[0];
        Same(new Vec2(60, 0), doc.NotchGeometry(doc.PieceOf(piece), notch).Outer);
        stack.Execute(PointEdits.MovePoints(doc, doc.LineOf(inner).PointIds, new Vec2(25, 0)));
        Same(new Vec2(85, 0), doc.NotchGeometry(doc.PieceOf(piece), doc.PieceOf(piece).Notches[0]).Outer);
    }

    [Fact]
    public void Si_la_linea_del_cruce_se_borra_el_piquete_se_queda()
    {
        var inner = Inner(60, 60);
        stack.Execute(new AddCrossNotchCommand(piece, bottom, inner, 1));
        stack.Execute(new DeleteLineCommand(inner));
        Same(new Vec2(60, 0), doc.NotchGeometry(doc.PieceOf(piece), doc.PieceOf(piece).Notches[0]).Outer);
    }

    [Fact]
    public void Lineas_que_no_se_cruzan_dan_error()
    {
        var l = Construct.Line((null, new Vec2(20, 50)), (null, new Vec2(120, 50)));
        stack.Execute(l);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddCrossNotchCommand(piece, bottom, l.CreatedLineIds[0], 1)));
    }

    [Fact]
    public void Se_guarda_y_se_abre_igual()
    {
        stack.Execute(new SetNotchTypesCommand([.. NotchType.Default, new NotchType(NotchShape.V, 3, 0, 4)]));
        Shape(8, 40, -20);
        var inner = Inner(60, 60);
        stack.Execute(new AddCrossNotchCommand(piece, bottom, inner, 2));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.NotchTypes, read.NotchTypes);
        Assert.Equal(doc.PieceOf(piece).Notches, read.PieceOf(piece).Notches);
    }

    [Fact]
    public void Un_archivo_de_antes_abre_con_la_tabla_de_serie_y_piquetes_rectos()
    {
        Shape(1);
        var json = System.Text.RegularExpressions.Regex.Replace(GbcSerializer.Serialize(doc), "\"formatVersion\": \\d+", "\"formatVersion\": 13");
        var read = GbcSerializer.Deserialize(json);
        Assert.Equal(NotchType.Default, read.NotchTypes);
        Assert.Equal(1, read.PieceOf(piece).Notches[0].Type);
    }

    [Fact]
    public void El_plotter_dibuja_la_forma()
    {
        Shape(4);
        Assert.Contains(PiecePlotting.Build(doc, PiecePlot.Default, DateTime.UnixEpoch).Sheet.Paths, p => p.Kind == PlotKind.Notch && p.Points.Count == 4);
    }

    [Fact]
    public void Al_partir_la_linea_el_piquete_conserva_su_numero()
    {
        Shape(3, 150, 15);
        stack.Execute(LineEdits.Split(doc, bottom, true, 80));
        var n = Assert.Single(doc.PieceOf(piece).Notches);
        Assert.Equal((3, 15.0), (n.Type, n.AngleDeg));
    }
}
