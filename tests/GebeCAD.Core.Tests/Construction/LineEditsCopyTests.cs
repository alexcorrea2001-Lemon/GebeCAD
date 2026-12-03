using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class LineEditsCopyTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public LineEditsCopyTests() => stack = new UndoStack(doc);

    private LineEntity Line(Vec2[] v, params int[] corners)
    {
        var kind = v.Length == 2 ? LineKind.Straight : LineKind.Curve;
        var c = AddGeometryCommand.WithCorners(v, [(kind, v.Select((_, i) => VertexRef.New(i)).ToArray(), corners)], "x");
        stack.Execute(c);
        return doc.FindLine(c.CreatedLineIds[0])!;
    }

    [Fact]
    public void Copia_de_una_L()
    {
        var line = Line([new(0, 0), new(10, 0), new(10, 10)], 1);
        var points = doc.Points.Count;
        stack.Execute(LineEdits.Copy(doc, line.Id, new Vec2(10, 0)));
        var copy = doc.Lines[1];
        Assert.Equal(points + 3, doc.Points.Count);
        Assert.True(copy.IsCorner(1));
        Assert.True(doc.LineVertices(copy)[2].NearlyEquals(new(20, 10)));
        Assert.Throws<ArgumentException>(() => LineEdits.Copy(doc, line.Id, Vec2.Zero));
    }

    [Fact]
    public void Espejo_sobre_el_eje_X()
    {
        var axis = Line([new(-50, 0), new(50, 0)]);
        var line = Line([new(0, 10), new(10, 20)]);
        stack.Execute(LineEdits.Mirror(doc, line.Id, axis.Id));
        var v = doc.LineVertices(doc.Lines[^1]);
        Assert.True(v[0].NearlyEquals(new(0, -10)));
        Assert.True(v[1].NearlyEquals(new(10, -20)));
    }

    [Fact]
    public void Espejo_reutiliza_los_puntos_del_eje()
    {
        var axis = Line([new(0, 0), new(0, 100)]);
        var line = Line([new(0, 0), new(30, 40), new(0, 80)]);
        var points = doc.Points.Count;
        stack.Execute(LineEdits.Mirror(doc, line.Id, axis.Id));
        Assert.Equal(points + 1, doc.Points.Count);
        var mirrored = doc.Lines[^1];
        Assert.Equal(line.StartPointId, mirrored.StartPointId);
        Assert.Equal(line.EndPointId, mirrored.EndPointId);
    }

    [Fact]
    public void Reducir_una_curva_casi_recta()
    {
        var v = Enumerable.Range(0, 40).Select(i => new Vec2(i * 5, Math.Sin(i) * 0.05)).ToArray();
        var line = Line(v);
        var cmd = LineEdits.Reduce(doc, [line.Id]);
        stack.Execute(cmd);
        var after = doc.FindLine(line.Id)!;
        Assert.True(after.PointIds.Count <= 3);
        Assert.Contains("Se han quitado", cmd.Batch!.Note);
        Assert.InRange(LineParts.Deviation(doc.LinePolyline(after), LineGeometry.Sample(v, new HashSet<int>())), 0, 0.5);
        stack.Undo();
        Assert.Equal(40, doc.FindLine(line.Id)!.PointIds.Count);
    }

    [Fact]
    public void Reducir_no_quita_lo_que_cambia_la_forma_ni_esquinas()
    {
        var line = Line([new(0, 0), new(30, 40), new(60, 0), new(90, 40), new(120, 0)], 2);
        var e = Assert.Throws<ArgumentException>(() => LineEdits.Reduce(doc, [line.Id]));
        Assert.Contains("No había puntos", e.Message);
        Assert.Throws<ArgumentException>(() => LineEdits.Reduce(doc, [line.Id], 0));
    }
}
