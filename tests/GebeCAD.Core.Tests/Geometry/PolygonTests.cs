using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

public class PolygonTests
{
    private static readonly Vec2[] Square = [new(0, 0), new(100, 0), new(100, 100), new(0, 100)];

    [Fact] public void SignedArea_CcwPositive() => Assert.Equal(10000, Polygon.SignedArea(Square), 9);
    [Fact] public void SignedArea_CwNegative() => Assert.Equal(-10000, Polygon.SignedArea(Square.Reverse().ToArray()), 9);
    [Fact] public void Contains_Inside() => Assert.True(Polygon.Contains(Square, new Vec2(50, 50)));
    [Fact] public void Contains_Outside() => Assert.False(Polygon.Contains(Square, new Vec2(150, 50)));
    [Fact] public void Centroid_Square() => Assert.True(Polygon.Centroid(Square).NearlyEquals(new Vec2(50, 50)));
}
