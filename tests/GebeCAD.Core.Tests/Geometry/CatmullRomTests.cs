using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

public class CatmullRomTests
{
    [Fact]
    public void PassesThroughPoints()
    {
        Vec2[] through = [new(0, 0), new(30, 40), new(80, 20), new(120, 60)];
        var s = CatmullRom.Sample(through, 64);
        foreach (var p in through) Assert.Contains(s, q => q.NearlyEquals(p, 1e-9));
        Assert.Equal(3 * 64 + 1, s.Count);
    }

    [Fact]
    public void QuarterCircleLength()
    {
        var through = Enumerable.Range(0, 7).Select(i => i * Math.PI / 12)
            .Select(a => new Vec2(100 * Math.Cos(a), 100 * Math.Sin(a))).ToArray();
        Assert.Equal(50 * Math.PI, Polyline.Length(CatmullRom.Sample(through)), 1);
    }

    [Fact]
    public void Sample_DuplicatePoints_Finite()
    {
        var s = CatmullRom.Sample([new(0, 0), new(0, 0), new(10, 0), new(10, 1e-9), new(20, 5)]);
        Assert.All(s, p => Assert.True(p.IsFinite));
        Assert.Equal(new Vec2(20, 5), s[^1]);
    }

    [Fact]
    public void TwoPoints_IsStraight() =>
        Assert.Equal(2, CatmullRom.Sample([new(0, 0), new(10, 0)]).Count);
}
