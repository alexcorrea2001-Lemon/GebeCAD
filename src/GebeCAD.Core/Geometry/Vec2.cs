namespace GebeCAD.Core.Geometry;

/// <summary>Punto o vector 2D en milímetros. Eje Y hacia arriba.</summary>
public readonly record struct Vec2(double X, double Y)
{
    /// <summary>Tolerancia geométrica en milímetros.</summary>
    public const double Tolerance = 1e-6;

    public static readonly Vec2 Zero = new(0, 0);

    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);

    public double Length => Math.Sqrt(X * X + Y * Y);

    public double DistanceTo(Vec2 other) => (other - this).Length;

    public bool NearlyEquals(Vec2 other, double tolerance = Tolerance) =>
        Math.Abs(X - other.X) <= tolerance && Math.Abs(Y - other.Y) <= tolerance;

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);
}
