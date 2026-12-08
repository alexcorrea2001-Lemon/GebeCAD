using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Regla de escalado con número (biblioteca de reglas): cuánto se mueve el punto en cada salto de talla (mm).</summary>
public sealed record GradeRule(int Number, string Name, IReadOnlyList<Vec2> Steps)
{
    public const int MaxNumber = 9999;
    public const int MaxNameLength = 60;

    public bool Equals(GradeRule? o) => o is not null && Number == o.Number && Name == o.Name && Steps.SequenceEqual(o.Steps);

    public override int GetHashCode() => HashCode.Combine(Number, Name, Steps.Count);

    /// <summary>Cómo se ve en una lista: «3 · Costado».</summary>
    public override string ToString() =>
        Name.Length > 0 ? $"{Number.ToString(System.Globalization.CultureInfo.InvariantCulture)} · {Name}" : Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
