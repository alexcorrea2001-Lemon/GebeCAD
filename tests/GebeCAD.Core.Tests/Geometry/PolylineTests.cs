using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

public class PolylineTests
{
    private static readonly Vec2[] Square = [new(0, 0), new(100, 0), new(100, 100), new(0, 100)];

    [Fact] public void Length_Square() => Assert.Equal(300, Polyline.Length(Square), 9);

    [Fact]
    public void AtDistance_Middle()
    {
        var (p, t) = Polyline.AtDistance(Square, 150);
        Assert.True(p.NearlyEquals(new Vec2(100, 50)));
        Assert.True(t.NearlyEquals(new Vec2(0, 1)));
    }

    [Fact]
    public void AtDistance_Clamps()
    {
        Assert.True(Polyline.AtDistance(Square, -5).Point.NearlyEquals(new Vec2(0, 0)));
        Assert.True(Polyline.AtDistance(Square, 1000).Point.NearlyEquals(new Vec2(0, 100)));
    }

    [Fact]
    public void Closest_ProjectsOnSegment()
    {
        var (along, point, dist) = Polyline.Closest(Square, new Vec2(110, 30));
        Assert.Equal(130, along, 9);
        Assert.True(point.NearlyEquals(new Vec2(100, 30)));
        Assert.Equal(10, dist, 9);
    }

    [Fact]
    public void Intersections_Cross()
    {
        var hits = Polyline.Intersections([new(0, 0), new(100, 100)], [new(0, 100), new(100, 0)]);
        Assert.True(Assert.Single(hits).NearlyEquals(new Vec2(50, 50)));
    }

    [Fact]
    public void Intersections_Parallel_Empty() =>
        Assert.Empty(Polyline.Intersections([new(0, 0), new(100, 0)], [new(0, 10), new(100, 10)]));

    [Fact]
    public void Intersections_SharedVertexCountedOnce() =>
        Assert.Single(Polyline.Intersections([new(0, 0), new(50, 50), new(100, 0)], [new(50, 0), new(50, 100)]));

    [Fact]
    public void Offset_StraightLeft10()
    {
        var o = Polyline.Offset([new(0, 0), new(100, 0)], 10);
        Assert.True(o[0].NearlyEquals(new Vec2(0, 10)));
        Assert.True(o[1].NearlyEquals(new Vec2(100, 10)));
    }

    [Fact]
    public void Offset_Corner_KeepsDistanceToBothSides()
    {
        var o = Polyline.Offset([new(0, 0), new(100, 0), new(100, 100)], -10);
        Assert.True(o[1].NearlyEquals(new Vec2(110, -10)), o[1].ToString());
    }
}
