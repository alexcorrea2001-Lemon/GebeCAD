using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class LineEditsLengthTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public LineEditsLengthTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    private LineEntity Line(params Vec2[] v)
    {
        var kind = v.Length == 2 ? LineKind.Straight : LineKind.Curve;
        var c = new AddGeometryCommand(v, [(kind, v.Select((_, i) => VertexRef.New(i)).ToArray())], "x");
        stack.Execute(c);
        return doc.FindLine(c.CreatedLineIds[0])!;
    }

    private static readonly Vec2[] S = [new(0, 0), new(30, 40), new(80, 10), new(130, 50), new(180, 0)];

    [Fact]
    public void Recta_alargada_por_el_fin()
    {
        var line = Line(new(0, 0), new(100, 0));
        var before = State();
        stack.Execute(LineEdits.ChangeLength(doc, line.Id, false, LengthMode.Add, 25));
        Assert.Equal(125, doc.LineLength(doc.FindLine(line.Id)!), 9);
        Assert.True(doc.FindPoint(line.StartPointId)!.Position.NearlyEquals(new(0, 0)));
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Recta_a_largo_total_por_el_inicio()
    {
        var line = Line(new(0, 0), new(100, 0));
        stack.Execute(LineEdits.ChangeLength(doc, line.Id, true, LengthMode.Total, 40));
        Assert.True(doc.FindPoint(line.StartPointId)!.Position.NearlyEquals(new(60, 0)));
        Assert.True(doc.FindPoint(line.EndPointId)!.Position.NearlyEquals(new(100, 0)));
    }

    [Fact]
    public void Curva_acortada_conserva_la_forma()
    {
        var line = Line(S);
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        stack.Execute(LineEdits.ChangeLength(doc, line.Id, false, LengthMode.Add, -30));
        var after = doc.FindLine(line.Id)!;
        Assert.Equal(length - 30, doc.LineLength(after), 1);
        Assert.InRange(LineParts.Deviation(doc.LinePolyline(after), Polyline.Split(poly, length - 30).First), 0, 0.1);
        Assert.Equal(line.EndPointId, after.EndPointId);
    }

    [Fact]
    public void Curva_acortada_por_el_inicio_mas_alla_de_un_punto()
    {
        var line = Line(S);
        var length = doc.LineLength(line);
        stack.Execute(LineEdits.ChangeLength(doc, line.Id, true, LengthMode.Total, length * 0.4));
        var after = doc.FindLine(line.Id)!;
        Assert.Equal(length * 0.4, doc.LineLength(after), 1);
        Assert.Equal(line.StartPointId, after.StartPointId);
        Assert.Null(doc.FindPoint(line.PointIds[1]));
    }

    [Fact]
    public void Curva_alargada()
    {
        var line = Line(S);
        var length = doc.LineLength(line);
        stack.Execute(LineEdits.ChangeLength(doc, line.Id, false, LengthMode.Add, 20));
        Assert.Equal(length + 20, doc.LineLength(doc.FindLine(line.Id)!), 2);
    }

    [Fact]
    public void Sin_largo_se_rechaza()
    {
        var line = Line(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.ChangeLength(doc, line.Id, false, LengthMode.Add, -100)));
        Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.ChangeLength(doc, line.Id, false, LengthMode.Total, 0)));
    }

    [Fact]
    public void La_linea_vecina_sigue_al_extremo()
    {
        var line = Line(new(0, 0), new(100, 0));
        var c = new AddGeometryCommand([new(100, 50)], [(LineKind.Straight, [VertexRef.Existing(line.EndPointId), VertexRef.New(0)])], "x");
        stack.Execute(c);
        stack.Execute(LineEdits.ChangeLength(doc, line.Id, false, LengthMode.Add, 10));
        var neighbour = doc.FindLine(c.CreatedLineIds[0])!;
        Assert.True(doc.LineVertices(neighbour)[0].NearlyEquals(new(110, 0)));
    }
}
