using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.View;

/// <summary>Qué tallas se ven superpuestas (0.36): todas, solo donde cambia el salto, o de una a otra.</summary>
public sealed record SizeView
{
    private readonly bool breaks;
    private readonly int from;
    private readonly int to;

    private SizeView(bool breaks, int from, int to) => (this.breaks, this.from, this.to) = (breaks, from, to);

    public static SizeView All { get; } = new(false, 0, int.MaxValue);

    /// <summary>La primera, la última, la base y aquellas en las que algún punto cambia de crecimiento.</summary>
    public static SizeView Breaks { get; } = new(true, 0, int.MaxValue);

    public static SizeView Range(int from, int to) => new(false, Math.Min(from, to), Math.Max(from, to));

    /// <summary>Tallas que se ven, por orden.</summary>
    public IReadOnlyList<int> Visible(PatternDocument doc)
    {
        var last = doc.Sizes.Count - 1;
        var sizes = Enumerable.Range(0, last + 1);
        if (!breaks) return [.. sizes.Where(k => k >= Math.Min(from, last) && k <= to)];
        var grades = doc.Points.Select(p => p.Grade).OfType<IReadOnlyList<Vec2>>().Where(g => g.Count == last).ToArray();
        return [.. sizes.Where(k => k == 0 || k == last || k == doc.Sizes.BaseIndex || grades.Any(g => !g[k - 1].NearlyEquals(g[k], 1e-6)))];
    }

    /// <summary>Cuánto se desplaza una talla para que ese punto coincida con el de la base (tallas apiladas en un punto).</summary>
    public static Vec2 StackOffset(PatternDocument doc, int pointId, int sizeIndex) =>
        doc.FindPoint(pointId) is { } p ? p.Position - doc.GradedPosition(p, sizeIndex) : Vec2.Zero;
}
