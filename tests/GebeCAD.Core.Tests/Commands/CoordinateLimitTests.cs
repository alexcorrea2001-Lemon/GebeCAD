using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

/// <summary>Un punto que se puede crear o mover siempre debe poder guardarse y volver a abrirse.</summary>
public class CoordinateLimitTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public CoordinateLimitTests() => stack = new UndoStack(doc);

    [Fact]
    public void AddPoint_BeyondLimit_Throws_AndDocumentUnchanged()
    {
        Assert.Throws<ArgumentException>(() => stack.Execute(new AddPointCommand(new Vec2(Vec2.MaxAbsCoordinate * 2, 0))));
        Assert.Empty(doc.Points);
    }

    [Fact]
    public void MovePoint_BeyondLimit_Throws_AndPointStays()
    {
        var add = new AddPointCommand(new Vec2(10, 20));
        stack.Execute(add);
        Assert.Throws<ArgumentException>(() => stack.Execute(new MovePointCommand(add.CreatedId, new Vec2(0, Vec2.MaxAbsCoordinate))));
        Assert.True(doc.FindPoint(add.CreatedId)!.Position.NearlyEquals(new Vec2(10, 20)));
    }

    [Fact]
    public void PointAtLimit_SavesAndReloads()
    {
        stack.Execute(new AddPointCommand(new Vec2(-Vec2.MaxAbsCoordinate, Vec2.MaxAbsCoordinate)));
        var reloaded = GebeCAD.Core.IO.GbcSerializer.Deserialize(GebeCAD.Core.IO.GbcSerializer.Serialize(doc));
        Assert.Single(reloaded.Points);
    }
}
