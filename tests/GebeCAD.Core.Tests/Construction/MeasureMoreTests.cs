using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.36: medir un ángulo, entre dos líneas en una dirección, y líneas en todas las tallas.</summary>
public class MeasureMoreTests : LinesFixture
{
    [Fact]
    public void Angulo_entre_dos_lineas()
    {
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 0), new(50, 50)]);
        Assert.Equal(45, Measurements.Angle(Doc, a, new(80, 0), b, new(40, 40)), 6);
        // Sin tocarse: el del cruce de las dos alargadas, por el lado de los clics.
        var c = Line([new(200, 20), new(200, 90)]);
        Assert.Equal(90, Measurements.Angle(Doc, a, new(80, 0), c, new(200, 60)), 6);
        var d = Line([new(0, 80), new(100, 80)]);
        Assert.Equal(0, Measurements.Angle(Doc, a, new(80, 0), d, new(20, 80)), 6);
        // La misma esquina por fuera del clic: mide lo mismo se pulse donde se pulse en líneas que comparten punta.
        Assert.Equal(45, Measurements.Angle(Doc, b, new(1, 1), a, new(99, 0)), 6);
        Assert.Throws<ArgumentException>(() => Measurements.Angle(Doc, a, new(0, 0), a, new(1, 0)));
    }

    [Fact]
    public void Entre_dos_lineas_en_una_direccion()
    {
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 50), new(100, 90)]);
        Near(new Vec2(50, 70), Measurements.Across(Doc, a, new(50, 3), b, new Vec2(0, 1)).To);
        Near(new Vec2(50, 0), Measurements.Across(Doc, a, new(50, 3), b, new Vec2(0, 1)).From);
        Near(new Vec2(50, 70), Measurements.Across(Doc, a, new(50, 3), b, new Vec2(0, -1)).To);
        Assert.Throws<ArgumentException>(() => Measurements.Across(Doc, a, new(50, 0), b, new Vec2(1, 0)));
    }

    [Fact]
    public void Lineas_en_todas_las_tallas_y_su_diferencia()
    {
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 50), new(30, 50)]);
        var c = Line([new(0, 90), new(120, 90)]);
        Stack.Execute(new SetGradeCommand(Doc.LineOf(a).EndPointId, Enumerable.Repeat(new Vec2(10, 0), Doc.Sizes.StepCount).ToArray()));
        var rows = PieceMeasures.LinesBySize(Doc, [a, b], [c]);
        Assert.Equal(Doc.Sizes.Count, rows.Count);
        Assert.Equal([110, 30], rows[3].First.Select(x => Math.Round(x, 6)));
        Assert.Equal(140, rows[3].FirstTotal, 6);
        Assert.Equal(120, rows[3].SecondTotal, 6);
        Assert.Equal(20, rows[3].Difference, 6);
        Assert.Equal(0, PieceMeasures.LinesBySize(Doc, [a], []).Max(r => r.SecondTotal));
        var csv = PieceMeasures.ToCsv(rows);
        Assert.Contains("42;11;3;14;12;12;2", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void Distancia_que_corresponde_a_un_angulo_al_colocar()
    {
        Assert.Equal(50, PiecePlacing.GapForAngle(100, 30), 6);
        Assert.Equal(30, PiecePlacing.AngleForGap(100, PiecePlacing.GapForAngle(100, 30)), 6);
    }
}
