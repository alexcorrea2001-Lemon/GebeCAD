using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.29: varios puntos, X, piquetes o taladros a la vez, repartidos o cada cierta distancia.</summary>
public class SpreadTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;
    private readonly int bottom;

    public SpreadTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 200, 100);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, seamMm: 0);
        stack.Execute(c);
        piece = c.CreatedId;
        bottom = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y) < 1e-9)).Id;
    }

    [Theory]
    [InlineData(SpreadEnds.None, new[] { 25.0, 50, 75 })]
    [InlineData(SpreadEnds.Both, new[] { 0, 25.0, 50, 75, 100 })]
    [InlineData(SpreadEnds.First, new[] { 0, 25.0, 50, 75 })]
    [InlineData(SpreadEnds.Last, new[] { 25.0, 50, 75, 100 })]
    public void Repartidos_por_igual(SpreadEnds ends, double[] expected) =>
        Assert.Equal(expected, Spread.Positions(0, 100, ends, 3, null));

    [Fact]
    public void Cada_cierta_distancia_desde_el_principio()
    {
        Assert.Equal([40.0, 70], Spread.Positions(10, 90, SpreadEnds.None, null, 30));
        Assert.Equal([10.0, 40, 70, 90], Spread.Positions(10, 90, SpreadEnds.Both, null, 30));
    }

    [Fact]
    public void Si_la_distancia_cae_justo_en_el_final_no_se_repite() =>
        Assert.Equal([0.0, 50, 100], Spread.Positions(0, 100, SpreadEnds.Both, null, 50));

    [Fact]
    public void Valores_que_no_valen()
    {
        Assert.Throws<ArgumentException>(() => Spread.Positions(0, 100, SpreadEnds.None, null, null));
        Assert.Throws<ArgumentException>(() => Spread.Positions(0, 100, SpreadEnds.None, 0, null));
        Assert.Throws<ArgumentException>(() => Spread.Positions(0, 100, SpreadEnds.None, null, 0));
        Assert.Throws<ArgumentException>(() => Spread.Positions(60, 50, SpreadEnds.None, 3, null));
        Assert.Throws<ArgumentException>(() => Spread.Positions(0, 100, SpreadEnds.None, null, 0.01));
    }

    [Fact]
    public void Piquetes_en_un_tramo_de_la_linea_y_se_deshacen_juntos()
    {
        stack.Execute(Spread.OnLine(doc, bottom, SpreadKind.Notch, [50, 100, 150], 3));
        Assert.Equal([3, 3, 3], doc.PieceOf(piece).Notches.Select(n => n.Type));
        stack.Undo();
        Assert.Empty(doc.PieceOf(piece).Notches);
    }

    [Fact]
    public void Piquetes_solo_en_el_contorno_de_una_pieza()
    {
        var l = Construct.Line((null, new Vec2(20, 50)), (null, new Vec2(120, 50)));
        stack.Execute(l);
        Assert.Throws<ArgumentException>(() => stack.Execute(Spread.OnLine(doc, l.CreatedLineIds[0], SpreadKind.Notch, [50], 1)));
    }

    [Fact]
    public void Marcas_X_y_puntos_en_la_linea()
    {
        stack.Execute(Spread.OnLine(doc, bottom, SpreadKind.Mark, [50, 100], 1));
        Assert.Equal(2, doc.MarkedPoints.Count);
        Assert.All(doc.MarkedPoints, id => Assert.Equal(0, doc.PointOf(id).Position.Y, 6));
        stack.Undo();
        Assert.Empty(doc.MarkedPoints);
    }

    [Fact]
    public void Fila_de_taladros_entre_dos_puntos_y_los_de_fuera_no_entran()
    {
        stack.Execute(Spread.Drills(doc, new Vec2(50, 50), new Vec2(290, 50), SpreadEnds.Both, 3, null, 3));
        Assert.Equal([50.0, 110, 170], doc.PieceOf(piece).Drills.Select(d => Math.Round(d.Position.X, 6)));
    }

    [Fact]
    public void Fila_de_taladros_fuera_de_las_piezas_da_error() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(Spread.Drills(doc, new Vec2(500, 50), new Vec2(700, 50), SpreadEnds.Both, 3, null, 3)));

    [Fact]
    public void La_X_se_guarda_se_mueve_con_la_pieza_y_sale_al_borrarla()
    {
        var x = new AddMarkCommand(new Vec2(60, 40));
        stack.Execute(x);
        stack.Execute(PieceMoves.Move(doc, piece, new Vec2(10, 5)));
        Assert.True(doc.PointOf(x.CreatedId).Position.NearlyEquals(new Vec2(70, 45), 1e-6));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Contains(x.CreatedId, read.MarkedPoints);
        stack.Execute(new DeletePointCommand(x.CreatedId));
        Assert.DoesNotContain(x.CreatedId, doc.MarkedPoints);
        stack.Undo();
        Assert.Contains(x.CreatedId, doc.MarkedPoints);
    }
}
