using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

public class UndoStackTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public UndoStackTests() => stack = new UndoStack(doc);

    private int AddPoint(double x, double y)
    {
        var c = new AddPointCommand(new Vec2(x, y));
        stack.Execute(c);
        return c.CreatedId;
    }

    private int AddLine(int a, int b)
    {
        var c = new AddLineCommand(a, b);
        stack.Execute(c);
        return c.CreatedId;
    }

    [Fact]
    public void AddPoint_ThenUndo_Empty()
    {
        AddPoint(1, 2);
        Assert.Single(doc.Points);
        stack.Undo();
        Assert.Empty(doc.Points);
        stack.Redo();
        Assert.Equal(new Vec2(1, 2), Assert.Single(doc.Points).Position);
    }

    [Fact]
    public void AddPoint_DefaultNameFromId()
    {
        var id = AddPoint(0, 0);
        Assert.Equal($"P{id}", doc.FindPoint(id)!.Name);
    }

    [Fact]
    public void AddLine_LengthIs100()
    {
        var a = AddPoint(0, 0);
        var b = AddPoint(60, 80);
        AddLine(a, b);
        Assert.Equal(100.0, doc.LineLength(Assert.Single(doc.Lines)), 9);
    }

    [Fact]
    public void MovePoint_LineFollows()
    {
        var a = AddPoint(0, 0);
        var b = AddPoint(60, 80);
        AddLine(a, b);
        stack.Execute(new MovePointCommand(b, new Vec2(-60, -80 + 50)));
        Assert.Equal(50.0, doc.LineLength(doc.Lines[0]), 9);
        stack.Undo();
        Assert.Equal(100.0, doc.LineLength(doc.Lines[0]), 9);
    }

    [Fact]
    public void DeletePoint_RemovesLines_UndoRestoresSameIds()
    {
        var a = AddPoint(0, 0);
        var b = AddPoint(10, 0);
        var c = AddPoint(10, 10);
        var l1 = AddLine(a, b);
        var l2 = AddLine(b, c);
        stack.Execute(new DeletePointCommand(b));
        Assert.Equal(2, doc.Points.Count);
        Assert.Empty(doc.Lines);
        stack.Undo();
        Assert.Equal(3, doc.Points.Count);
        Assert.Equal(new[] { l1, l2 }, doc.Lines.Select(l => l.Id).OrderBy(i => i));
        Assert.NotNull(doc.FindPoint(b));
    }

    [Fact]
    public void AddLine_SamePoint_Throws()
    {
        var a = AddPoint(0, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddLineCommand(a, a)));
        Assert.False(stack.CanUndo && doc.Lines.Count > 0);
    }

    [Fact]
    public void AddLine_MissingPoint_Throws()
    {
        var a = AddPoint(0, 0);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddLineCommand(a, 999)));
    }

    [Fact]
    public void AddLine_Duplicate_Throws()
    {
        var a = AddPoint(0, 0);
        var b = AddPoint(1, 0);
        AddLine(a, b);
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddLineCommand(b, a)));
        Assert.Single(doc.Lines);
    }

    [Fact]
    public void FailedCommand_NotOnStack()
    {
        var a = AddPoint(0, 0);
        try { stack.Execute(new AddLineCommand(a, a)); } catch (ArgumentException) { }
        stack.Undo();
        Assert.Empty(doc.Points);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void AddPoint_NonFinite_Throws()
    {
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddPointCommand(new Vec2(double.NaN, 0))));
        Assert.Empty(doc.Points);
    }

    [Fact]
    public void Redo_ClearedAfterNewCommand()
    {
        AddPoint(0, 0);
        stack.Undo();
        Assert.True(stack.CanRedo);
        AddPoint(1, 1);
        Assert.False(stack.CanRedo);
    }

    [Fact]
    public void IsDirty_FalseAfterMarkSaved_TrueAfterChange_FalseAfterUndoBackToSaved()
    {
        Assert.False(stack.IsDirty);
        AddPoint(0, 0);
        Assert.True(stack.IsDirty);
        stack.MarkSaved();
        Assert.False(stack.IsDirty);
        AddPoint(1, 1);
        Assert.True(stack.IsDirty);
        stack.Undo();
        Assert.False(stack.IsDirty);
        stack.Undo();
        Assert.True(stack.IsDirty);
    }

    [Fact]
    public void IsDirty_StaysTrue_WhenSavedStateUnreachable()
    {
        AddPoint(0, 0);
        stack.MarkSaved();
        stack.Undo();
        AddPoint(5, 5);
        Assert.True(stack.IsDirty);
    }

    [Fact]
    public void Changed_RaisedOnExecuteUndoRedo()
    {
        var n = 0;
        doc.Changed += () => n++;
        AddPoint(0, 0);
        stack.Undo();
        stack.Redo();
        Assert.Equal(3, n);
    }

    [Fact]
    public void Ids_NeverReused()
    {
        var a = AddPoint(0, 0);
        stack.Undo();
        var b = AddPoint(0, 0);
        Assert.NotEqual(a, b);
    }
}
