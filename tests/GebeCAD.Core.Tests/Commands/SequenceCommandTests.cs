using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class SequenceCommandTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public SequenceCommandTests() => stack = new UndoStack(doc);

    private string State() => string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines);

    [Fact]
    public void Cada_paso_ve_el_resultado_del_anterior_y_se_deshace_entero()
    {
        stack.Execute(Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 0))));
        var before = State();
        var id = doc.Lines[0].Id;
        var seq = new SequenceCommand("Dos cortes",
            d => LineEdits.Split(d, id, true, 60),
            d => LineEdits.Split(d, id, true, 30));
        stack.Execute(seq);
        Assert.Equal(3, doc.Lines.Count);
        Assert.Equal(2, seq.Steps.Count);
        var after = State();
        var next = doc.NextId;
        stack.Undo();
        Assert.Equal(before, State());
        stack.Redo();
        Assert.Equal(after, State());
        Assert.Equal(next, doc.NextId);
    }

    [Fact]
    public void Si_un_paso_falla_no_cambia_nada()
    {
        stack.Execute(Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 0))));
        var before = State();
        var id = doc.Lines[0].Id;
        var seq = new SequenceCommand("Mal",
            d => LineEdits.Split(d, id, true, 60),
            d => LineEdits.Split(d, id, true, 500));
        Assert.Throws<ArgumentException>(() => stack.Execute(seq));
        Assert.Equal(before, State());
    }
}
