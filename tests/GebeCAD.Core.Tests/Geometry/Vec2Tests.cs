using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

public class Vec2Tests
{
    [Fact] public void Distance_100mm() => Assert.Equal(100.0, new Vec2(0, 0).DistanceTo(new Vec2(60, 80)), 9);
    [Fact] public void NearlyEquals_WithinTolerance() => Assert.True(new Vec2(1, 1).NearlyEquals(new Vec2(1 + 5e-7, 1)));
    [Fact] public void NearlyEquals_OutsideTolerance() => Assert.False(new Vec2(1, 1).NearlyEquals(new Vec2(1 + 2e-6, 1)));
    [Fact] public void IsFinite_FalseForNaN() => Assert.False(new Vec2(double.NaN, 0).IsFinite);
    [Fact] public void IsFinite_FalseForInfinity() => Assert.False(new Vec2(0, double.PositiveInfinity).IsFinite);
    [Fact] public void Operators() => Assert.Equal(new Vec2(4, 6), new Vec2(1, 2) + new Vec2(3, 4));
    [Fact] public void Subtract() => Assert.Equal(new Vec2(-2, -2), new Vec2(1, 2) - new Vec2(3, 4));
}
