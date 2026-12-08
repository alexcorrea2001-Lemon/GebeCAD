using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.17 #8 y #9: medir pieza a pieza, pieza a borde (marcada) y entre dos líneas.</summary>
public class MeasurementsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public MeasurementsTests() => stack = new UndoStack(doc);

    /// <summary>Pieza cuadrada de 100 con margen de 10 (corte de 120 × 120).</summary>
    private int Square(double x, double y)
    {
        var rect = Construct.Rectangle(new Vec2(x, y), 100, 100);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, null, 10);
        stack.Execute(create);
        return create.CreatedId;
    }

    private int Line(Vec2 a, Vec2 b)
    {
        var c = Construct.Line((null, a), (null, b));
        stack.Execute(c);
        return c.CreatedLineIds[0];
    }

    [Fact]
    public void Pieza_a_pieza_entre_lineas_de_corte()
    {
        var a = Square(0, 0);
        var b = Square(250, 30);
        var (distance, onA, onB) = Measurements.PieceToPiece(doc, a, b);
        // Costura de 0 a 100 y de 250 a 350; corte 10 más fuera: de 110 a 240.
        Assert.Equal(130, distance, 6);
        Assert.Equal(110, onA.X, 6);
        Assert.Equal(240, onB.X, 6);
    }

    [Fact]
    public void Piezas_que_se_tocan_o_se_montan_estan_a_0()
    {
        var a = Square(0, 0);
        var b = Square(50, 50);
        Assert.Equal(0, Measurements.PieceToPiece(doc, a, b).Distance, 9);
    }

    [Fact]
    public void Misma_pieza_no_vale()
    {
        var a = Square(0, 0);
        Assert.Throws<ArgumentException>(() => Measurements.PieceToPiece(doc, a, a));
    }

    [Fact]
    public void Entre_dos_lineas_paralelas()
    {
        var a = Line(new Vec2(0, 0), new Vec2(100, 0));
        var b = Line(new Vec2(20, 40), new Vec2(80, 40));
        var (distance, onA, onB) = Measurements.LineToLine(doc, a, b);
        Assert.Equal(40, distance, 9);
        Assert.Equal(0, onA.Y, 9);
        Assert.Equal(40, onB.Y, 9);
    }

    [Fact]
    public void Entre_dos_lineas_que_se_cruzan_es_0()
    {
        var a = Line(new Vec2(0, 0), new Vec2(100, 0));
        var b = Line(new Vec2(50, -20), new Vec2(50, 20));
        Assert.Equal(0, Measurements.LineToLine(doc, a, b).Distance, 9);
    }

    [Fact]
    public void Pieza_a_borde_en_la_marcada()
    {
        var a = Square(0, 0);
        var b = Square(500, 0);
        var size = doc.Sizes.BaseIndex;
        var marker = new GebeCAD.Core.Markers.Marker(1500, [], new Dictionary<int, int>(),
        [
            new Placement(new MarkerInstance(a, size, 0), new Vec2(300, 200), false, false),
            new Placement(new MarkerInstance(b, size, 0), new Vec2(600, 0), false, false),
        ]);
        var edges = MarkerGeometry.EdgeDistances(doc, marker, 0);
        // Corte de 120: la primera va de x 300 a 420 y de y 200 a 320; la marcada acaba en 720.
        Assert.Equal(200, edges.Bottom, 6);
        Assert.Equal(1180, edges.Top, 6);
        Assert.Equal(300, edges.Start, 6);
        Assert.Equal(300, edges.End, 6);
        var nearest = MarkerGeometry.NearestPiece(doc, marker, 0);
        Assert.Equal(1, nearest!.Value.Index);
        // Esquina con esquina: 180 en horizontal y 80 en vertical.
        Assert.Equal(Math.Sqrt(180 * 180 + 80 * 80), nearest.Value.Distance, 6);
    }
}
