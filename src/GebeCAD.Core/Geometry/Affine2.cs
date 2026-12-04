namespace GebeCAD.Core.Geometry;

/// <summary>Transformación afín del plano: p ↦ M·p + T, con M = [[A, B], [C, D]].</summary>
public readonly record struct Affine2(double A, double B, double C, double D, Vec2 T)
{
    public static Affine2 Identity { get; } = new(1, 0, 0, 1, Vec2.Zero);

    public static Affine2 Translation(Vec2 d) => new(1, 0, 0, 1, d);

    /// <summary>Giro de <paramref name="radians"/> (positivo = antihorario) alrededor de <paramref name="center"/>.</summary>
    public static Affine2 Rotation(Vec2 center, double radians)
    {
        var (c, s) = (Math.Cos(radians), Math.Sin(radians));
        return new(c, -s, s, c, center - new Vec2(c * center.X - s * center.Y, s * center.X + c * center.Y));
    }

    /// <summary>Reflejo sobre la recta que pasa por <paramref name="a"/> y <paramref name="b"/>.</summary>
    public static Affine2 Reflection(Vec2 a, Vec2 b)
    {
        var d = b - a;
        var u = d * (1 / d.Length);
        var (xx, xy, yy) = (2 * u.X * u.X - 1, 2 * u.X * u.Y, 2 * u.Y * u.Y - 1);
        return new(xx, xy, xy, yy, a - new Vec2(xx * a.X + xy * a.Y, xy * a.X + yy * a.Y));
    }

    public Vec2 Apply(Vec2 p) => new(A * p.X + B * p.Y + T.X, C * p.X + D * p.Y + T.Y);

    /// <summary>Solo la parte lineal (para direcciones e incrementos de escalado).</summary>
    public Vec2 Linear(Vec2 v) => new(A * v.X + B * v.Y, C * v.X + D * v.Y);

    /// <summary>Primero esta transformación y luego <paramref name="next"/>.</summary>
    public Affine2 Then(Affine2 next) => new(
        next.A * A + next.B * C, next.A * B + next.B * D,
        next.C * A + next.D * C, next.C * B + next.D * D,
        next.Apply(T));

    public Affine2 Inverse()
    {
        var det = A * D - B * C;
        var (ia, ib, ic, id) = (D / det, -B / det, -C / det, A / det);
        return new(ia, ib, ic, id, new Vec2(-(ia * T.X + ib * T.Y), -(ic * T.X + id * T.Y)));
    }

    /// <summary>¿Hace lo mismo que <paramref name="o"/> (dentro de la tolerancia)?</summary>
    public bool NearlyEquals(Affine2 o, double tolerance = 1e-6) =>
        Math.Abs(A - o.A) < tolerance && Math.Abs(B - o.B) < tolerance && Math.Abs(C - o.C) < tolerance && Math.Abs(D - o.D) < tolerance
        && T.NearlyEquals(o.T, tolerance);
}
