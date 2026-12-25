using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.View;

public class LabelLayoutTests
{
    private static bool Overlap(LabelLayout.Placed a, LabelLayout.Placed b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    [Fact]
    public void LoneLabel_GoesAboveRightOfItsPoint()
    {
        var placed = LabelLayout.Place([new LabelLayout.Request(new Vec2(100, 100), 30, 14, false)]);
        var p = Assert.Single(placed);
        Assert.True(p.X > 100 && p.Y + p.Height < 100, $"Debe ir arriba a la derecha: {p}");
    }

    [Fact]
    public void NearbyPoints_GetLabelsThatDoNotOverlap()
    {
        // Como en la captura: dos puntos casi juntos con nombres de igual tamaño.
        var placed = LabelLayout.Place(
        [
            new(new Vec2(100, 100), 30, 14, false),
            new(new Vec2(104, 96), 30, 14, false),
        ]);
        Assert.Equal(2, placed.Count);
        Assert.False(Overlap(placed[0], placed[1]), $"Se pisan: {placed[0]} y {placed[1]}");
    }

    [Fact]
    public void CrowdedLabels_AreHiddenRatherThanPiledUp()
    {
        var requests = Enumerable.Range(0, 20).Select(i => new LabelLayout.Request(new Vec2(100 + i * 0.5, 100), 30, 14, false)).ToList();
        var placed = LabelLayout.Place(requests);
        Assert.True(placed.Count < requests.Count);
        for (var i = 0; i < placed.Count; i++)
            for (var j = i + 1; j < placed.Count; j++)
                Assert.False(Overlap(placed[i], placed[j]));
    }

    [Fact]
    public void ImportantLabel_IsAlwaysShown_AndWinsItsPlace()
    {
        var requests = Enumerable.Range(0, 10).Select(i => new LabelLayout.Request(new Vec2(100 + i, 100), 30, 14, i == 9)).ToList();
        var placed = LabelLayout.Place(requests);
        Assert.Contains(placed, p => p.Index == 9);
    }

    [Fact]
    public void ManyPoints_ArePlacedQuickly_WithoutOverlaps()
    {
        var rng = new Random(7);
        var requests = Enumerable.Range(0, 3000)
            .Select(_ => new LabelLayout.Request(new Vec2(rng.NextDouble() * 1600, rng.NextDouble() * 900), 32, 14, false)).ToList();
        // El mejor de varios intentos: con las demás pruebas a la vez, uno suelto puede tardar lo que sea.
        var best = long.MaxValue;
        for (var n = 0; n < 5 && best >= 200; n++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            LabelLayout.Place(requests);
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }
        Assert.True(best < 200, $"Tardó {best} ms");
        var placed = LabelLayout.Place(requests);
        var sorted = placed.OrderBy(p => p.X).ToList();
        for (var i = 0; i < sorted.Count; i++)
            for (var j = i + 1; j < sorted.Count && sorted[j].X < sorted[i].X + sorted[i].Width; j++)
                Assert.False(Overlap(sorted[i], sorted[j]));
    }
}
