using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class DeleteLineCommandTests
{
    [Fact]
    public void DeleteLine_KeepsPoints_UndoRestores()
    {
        var doc = new PatternDocument();
        var s = new UndoStack(doc);
        var a = new AddPointCommand(new Vec2(0, 0)); s.Execute(a);
        var b = new AddPointCommand(new Vec2(1, 0)); s.Execute(b);
        var l = new AddLineCommand(a.CreatedId, b.CreatedId); s.Execute(l);
        s.Execute(new DeleteLineCommand(l.CreatedId));
        Assert.Empty(doc.Lines);
        Assert.Equal(2, doc.Points.Count);
        s.Undo();
        Assert.Equal(l.CreatedId, Assert.Single(doc.Lines).Id);
    }
}
