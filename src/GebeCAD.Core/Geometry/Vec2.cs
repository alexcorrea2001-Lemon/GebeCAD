namespace GebeCAD.Core.Geometry;

/// <summary>Punto o vector 2D en milímetros. Eje Y hacia arriba.</summary>
public readonly record struct Vec2(double X, double Y)
{
    /// <summary>Tolerancia geométrica en milímetros.</summary>
    public const double Tolerance = 1e-6;

    /// <summary>Máximo valor absoluto de una coordenada, en mm (1000 km). Lo comparten la entrada, los comandos y el formato .gbc.</summary>
    public const double MaxAbsCoordinate = 1e9;

    public static readonly Vec2 Zero = new(0, 0);

    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);

    /// <summary>Finito y dentro de ±<see cref="MaxAbsCoordinate"/>.</summary>
    public bool IsWithinLimits => IsFinite && Math.Abs(X) <= MaxAbsCoordinate && Math.Abs(Y) <= MaxAbsCoordinate;

    public double Length => Math.Sqrt(X * X + Y * Y);

    public double DistanceTo(Vec2 other) => (other - this).Length;

    /// <summary>Producto escalar.</summary>
    public double Dot(Vec2 o) => X * o.X + Y * o.Y;

    /// <summary>Producto vectorial (z): positivo si <paramref name="o"/> gira a la izquierda.</summary>
    public double Cross(Vec2 o) => X * o.Y - Y * o.X;

    public bool NearlyEquals(Vec2 other, double tolerance = Tolerance) =>
        Math.Abs(X - other.X) <= tolerance && Math.Abs(Y - other.Y) <= tolerance;

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);

    /// <summary>Vector de largo 1 en la misma dirección (el mismo si es nulo).</summary>
    public Vec2 Normalized() => Length < 1e-12 ? this : this * (1 / Length);
}
