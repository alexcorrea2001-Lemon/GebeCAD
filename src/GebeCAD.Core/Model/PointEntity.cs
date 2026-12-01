using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

public sealed class PointEntity
{
    internal PointEntity(int id, string name, Vec2 position)
    {
        Id = id;
        Name = name;
        Position = position;
    }

    public int Id { get; }
    public string Name { get; internal set; }
    public Vec2 Position { get; internal set; }

    /// <summary>Regla de escalado: incremento ΔX/ΔY (mm) en cada salto de talla, o null si el punto no escala.</summary>
    public IReadOnlyList<Vec2>? Grade { get; internal set; }

    public const double MaxGradeStepMm = 1_000_000;

    public static string? ValidateGrade(IReadOnlyList<Vec2>? steps, SizeTable sizes)
    {
        if (steps is null) return null;
        if (steps.Count != sizes.StepCount)
            return $"La regla necesita un incremento por cada salto de talla ({sizes.StepCount}).";
        if (steps.Any(s => !s.IsFinite || Math.Abs(s.X) > MaxGradeStepMm || Math.Abs(s.Y) > MaxGradeStepMm))
            return "Hay incrementos de escalado no válidos.";
        return null;
    }
}
