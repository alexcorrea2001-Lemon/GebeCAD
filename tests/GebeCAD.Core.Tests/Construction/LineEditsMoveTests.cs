using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class LineEditsMoveTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public LineEditsMoveTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines);

    private LineEntity Line(params Vec2[] v)
    {
        var kind = v.Length == 2 ? LineKind.Straight : LineKind.Curve;
        var c = new AddGeometryCommand(v, [(kind, v.Select((_, i) => VertexRef.New(i)).ToArray())], "x");
        stack.Execute(c);
        return doc.FindLine(c.CreatedLineIds[0])!;
    }

    private LineEntity Where(Func<IReadOnlyList<Vec2>, bool> test) => doc.Lines.First(l => test(doc.LineVertices(l)));

    [Fact]
    public void Subir_el_bajo_acorta_los_costados_rectos()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 500, 700));
        var bottom = Where(v => v.All(p => Math.Abs(p.Y) < 1e-9));
        var before = State();
        stack.Execute(LineEdits.MoveParallel(doc, bottom.Id, 30, new Vec2(250, 100)));
        var left = Where(v => v.All(p => Math.Abs(p.X) < 1e-9));
        var right = Where(v => v.All(p => Math.Abs(p.X - 500) < 1e-9));
        Assert.Equal(670, doc.LineLength(left), 9);
        Assert.Equal(670, doc.LineLength(right), 9);
        Assert.Equal(500, doc.LineLength(doc.FindLine(bottom.Id)!), 9);
        Assert.All(doc.LineVertices(doc.FindLine(bottom.Id)!), p => Assert.Equal(30, p.Y, 9));
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Con_costado_inclinado_lo_prolonga_por_su_direccion()
    {
        var bottom = Line(new(0, 0), new(100, 0));
        var c = new AddGeometryCommand([new(-50, 100)], [(LineKind.Straight, [VertexRef.Existing(bottom.StartPointId), VertexRef.New(0)])], "x");
        stack.Execute(c);
        stack.Execute(LineEdits.MoveParallel(doc, bottom.Id, 10, new Vec2(50, -5)));
        Assert.True(doc.FindPoint(bottom.StartPointId)!.Position.NearlyEquals(new(5, -10)));
        Assert.True(doc.FindPoint(bottom.EndPointId)!.Position.NearlyEquals(new(100, -10)));
    }

    [Fact]
    public void Con_vecino_curvo_solo_se_desplaza()
    {
        var bottom = Line(new(0, 0), new(100, 0));
        var c = new AddGeometryCommand([new(-20, 50), new(0, 100)],
            [(LineKind.Curve, [VertexRef.Existing(bottom.StartPointId), VertexRef.New(0), VertexRef.New(1)])], "x");
        stack.Execute(c);
        stack.Execute(LineEdits.MoveParallel(doc, bottom.Id, 10, new Vec2(50, 5)));
        Assert.True(doc.FindPoint(bottom.StartPointId)!.Position.NearlyEquals(new(0, 10)));
    }

    [Fact]
    public void Con_dos_vecinos_solo_se_desplaza()
    {
        var bottom = Line(new(0, 0), new(100, 0));
        stack.Execute(new AddGeometryCommand([new(0, 100), new(-100, 0)],
            [(LineKind.Straight, [VertexRef.Existing(bottom.StartPointId), VertexRef.New(0)]),
             (LineKind.Straight, [VertexRef.Existing(bottom.StartPointId), VertexRef.New(1)])], "x"));
        stack.Execute(LineEdits.MoveParallel(doc, bottom.Id, 10, new Vec2(50, 5)));
        Assert.True(doc.FindPoint(bottom.StartPointId)!.Position.NearlyEquals(new(0, 10)));
    }

    [Fact]
    public void Translate_mueve_todos_los_puntos()
    {
        var line = Line(new(0, 0), new(30, 20), new(60, 0));
        stack.Execute(LineEdits.Translate(doc, line.Id, new Vec2(10, -5)));
        Assert.Equal([new Vec2(10, -5), new Vec2(40, 15), new Vec2(70, -5)], doc.LineVertices(doc.FindLine(line.Id)!).ToArray());
    }

    [Fact]
    public void Rotate_90_sobre_el_inicio()
    {
        var line = Line(new(0, 0), new(100, 0));
        stack.Execute(LineEdits.Rotate(doc, line.Id, true, 90));
        Assert.True(doc.FindPoint(line.EndPointId)!.Position.NearlyEquals(new(0, 100), 1e-9));
        Assert.True(doc.FindPoint(line.StartPointId)!.Position.NearlyEquals(new(0, 0)));
    }

    [Fact]
    public void MakeParallel_conserva_el_largo()
    {
        var reference = Line(new(0, 0), new(100, 0));
        var dir = new Vec2(Math.Cos(80 * Math.PI / 180), Math.Sin(80 * Math.PI / 180));
        var line = Line(new(0, 50), new Vec2(0, 50) + dir * 40);
        stack.Execute(LineEdits.MakeParallel(doc, reference.Id, line.Id, true));
        var v = doc.LineVertices(doc.FindLine(line.Id)!);
        Assert.Equal(40, v[0].DistanceTo(v[1]), 9);
        Assert.Equal(v[0].Y, v[1].Y, 9);
        Assert.True(v[0].NearlyEquals(new(0, 50)));
        Assert.True(v[1].X > 0);
    }

    [Fact]
    public void MakeParallel_con_curva_se_rechaza()
    {
        var reference = Line(new(0, 0), new(100, 0));
        var curve = Line(new(0, 50), new(30, 70), new(60, 50));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.MakeParallel(doc, reference.Id, curve.Id, true)));
        Assert.Contains("rectas", e.Message);
    }

    [Fact]
    public void Las_reglas_de_escalado_se_conservan()
    {
        var line = Line(new(0, 0), new(100, 0));
        var steps = Enumerable.Repeat(new Vec2(3, 1), doc.Sizes.StepCount).ToArray();
        stack.Execute(new SetGradeCommand(line.EndPointId, steps));
        stack.Execute(LineEdits.Translate(doc, line.Id, new Vec2(5, 5)));
        Assert.Equal(steps, doc.FindPoint(line.EndPointId)!.Grade!.ToArray());
    }

    [Fact]
    public void RotateToward_apunta_al_cursor()
    {
        var line = Line(new(0, 0), new(100, 0));
        stack.Execute(LineEdits.RotateToward(doc, line.Id, true, new Vec2(30, 30)));
        var end = doc.FindPoint(line.EndPointId)!.Position;
        Assert.True(end.NearlyEquals(new Vec2(100 / Math.Sqrt(2), 100 / Math.Sqrt(2)), 1e-9));
    }
}
