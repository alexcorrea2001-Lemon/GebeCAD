using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class UsabilityTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public UsabilityTests() => stack = new UndoStack(doc);

    [Fact]
    public void No_se_crea_una_linea_encima_de_otra_igual()
    {
        stack.Execute(Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 0))));
        var line = doc.Lines[0];
        stack.Execute(Construct.Parallel(doc, line, 10, new Vec2(50, 5)));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Construct.Parallel(doc, line, 10, new Vec2(50, 5))));
        Assert.Contains("igual", e.Message);
        Assert.Throws<ArgumentException>(() => stack.Execute(Construct.Line((null, new Vec2(100, 0)), (null, new Vec2(0, 0)))));
        Assert.Equal(2, doc.Lines.Count);
    }

    [Fact]
    public void Borrar_varias_cosas_de_una_vez()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var p = new AddPointCommand(new Vec2(300, 300));
        stack.Execute(p);
        var before = doc.Points.Count;
        var lines = doc.Lines.Take(2).Select(l => l.Id).ToArray();
        stack.Execute(Deletion.Of(doc, lines, [p.CreatedId, doc.Lines[0].StartPointId]));
        Assert.True(doc.Lines.Count <= 2);
        Assert.Null(doc.FindPoint(p.CreatedId));
        stack.Undo();
        Assert.Equal(4, doc.Lines.Count);
        Assert.Equal(before, doc.Points.Count);
        Assert.Throws<ArgumentException>(() => Deletion.Of(doc, [], []));
    }

    [Fact]
    public void Largo_hacia_el_raton()
    {
        stack.Execute(Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 0))));
        var id = doc.Lines[0].Id;
        Assert.Equal(130, LineEdits.LengthToward(doc, id, false, new Vec2(130, 20)), 6);
        Assert.Equal(60, LineEdits.LengthToward(doc, id, false, new Vec2(60, -5)), 6);
        Assert.Equal(70, LineEdits.LengthToward(doc, id, true, new Vec2(30, 5)), 6);
        Assert.Equal(140, LineEdits.LengthToward(doc, id, true, new Vec2(-40, 0)), 6);
    }
}
