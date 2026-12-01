using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

public class SeamOutlineTests
{
    private static IReadOnlyList<IReadOnlyList<Vec2>> Edges(params Vec2[] corners) =>
        corners.Select((c, i) => (IReadOnlyList<Vec2>)[c, corners[(i + 1) % corners.Length]]).ToArray();

    private static double[] Seams(int n, double s) => Enumerable.Repeat(s, n).ToArray();

    private static readonly Vec2[] SquareCcw = [new(0, 0), new(100, 0), new(100, 100), new(0, 100)];

    [Fact]
    public void Square_Seam10_Is120Square()
    {
        var cut = SeamOutline.Build(Edges(SquareCcw), Seams(4, 10));
        Assert.Equal(14400, Math.Abs(Polygon.SignedArea(cut)), 6);
        foreach (var c in new Vec2[] { new(-10, -10), new(110, -10), new(110, 110), new(-10, 110) })
            Assert.Contains(cut, p => p.NearlyEquals(c));
        Assert.Equal(4, cut.Count);
    }

    [Fact]
    public void Square_CwAndCcw_SameCutLine()
    {
        var cw = SeamOutline.Build(Edges(SquareCcw.Reverse().ToArray()), Seams(4, 10));
        Assert.Equal(14400, Math.Abs(Polygon.SignedArea(cw)), 6);
        Assert.Contains(cw, p => p.NearlyEquals(new Vec2(110, -10)));
    }

    [Fact]
    public void ZeroSeam_EqualsSewLine() =>
        Assert.Equal(10000, Math.Abs(Polygon.SignedArea(SeamOutline.Build(Edges(SquareCcw), Seams(4, 0)))), 6);

    [Fact]
    public void MixedSeams_OneEdge20()
    {
        var cut = SeamOutline.Build(Edges(SquareCcw), [20, 10, 10, 10]);
        Assert.Equal(120 * 130, Math.Abs(Polygon.SignedArea(cut)), 6);
        Assert.Contains(cut, p => p.NearlyEquals(new Vec2(110, -20)));
    }

    [Fact]
    public void LShape_ConcaveCorner()
    {
        Vec2[] l = [new(0, 0), new(200, 0), new(200, 100), new(100, 100), new(100, 200), new(0, 200)];
        var cut = SeamOutline.Build(Edges(l), Seams(6, 10));
        Assert.Equal(38400, Math.Abs(Polygon.SignedArea(cut)), 6);
        Assert.Contains(cut, p => p.NearlyEquals(new Vec2(110, 110)));
        Assert.Equal(6, cut.Count);
    }

    [Fact]
    public void CurvedEdge_StaysAtSeamDistance()
    {
        var arc = CatmullRom.Sample(Enumerable.Range(0, 9).Select(i => i * Math.PI / 8)
            .Select(a => new Vec2(100 * Math.Cos(a), 100 * Math.Sin(a))).ToArray());
        IReadOnlyList<Vec2> bottom = [new(-100, 0), new(100, 0)];
        var sew = arc.Concat(bottom.Skip(1)).ToList();
        var cut = SeamOutline.Build([arc, bottom], [10, 10]);
        foreach (var p in cut)
        {
            var (_, q, d) = Polyline.Closest(sew, p);
            if (q.DistanceTo(new Vec2(100, 0)) < 20 || q.DistanceTo(new Vec2(-100, 0)) < 20) continue;
            Assert.InRange(d, 9.9, 10.1);
        }
        Assert.True(Math.Abs(Polygon.SignedArea(cut)) > Math.Abs(Polygon.SignedArea(sew)));
    }
}
