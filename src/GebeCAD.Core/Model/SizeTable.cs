namespace GebeCAD.Core.Model;

/// <summary>Tallas del proyecto, en orden de menor a mayor, y cuál es la talla base (la que se dibuja).</summary>
public sealed class SizeTable : IEquatable<SizeTable>
{
    public const int MaxSizes = 60;
    public const int MaxNameLength = 20;

    public SizeTable(IReadOnlyList<string> names, int baseIndex)
    {
        if (Validate(names, baseIndex) is { } error) throw new ArgumentException(error);
        Names = names.Select(n => n.Trim()).ToArray();
        BaseIndex = baseIndex;
    }

    public static SizeTable Default { get; } = new(["36", "38", "40", "42", "44"], 2);

    public IReadOnlyList<string> Names { get; }
    public int BaseIndex { get; }
    public int Count => Names.Count;

    /// <summary>Número de saltos de talla (36→38, 38→40…): uno menos que tallas.</summary>
    public int StepCount => Names.Count - 1;

    public string BaseName => Names[BaseIndex];

    public static string? Validate(IReadOnlyList<string>? names, int baseIndex)
    {
        if (names is null || names.Count == 0) return "Tiene que haber al menos una talla.";
        if (names.Count > MaxSizes) return $"Como máximo {MaxSizes} tallas.";
        if (names.Any(string.IsNullOrWhiteSpace)) return "Ninguna talla puede estar vacía.";
        if (names.Any(n => n.Trim().Length > MaxNameLength)) return "El nombre de una talla es demasiado largo.";
        if (names.Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count) return "Hay tallas repetidas.";
        if (baseIndex < 0 || baseIndex >= names.Count) return "La talla base no está en la lista.";
        return null;
    }

    public bool Equals(SizeTable? o) => o is not null && BaseIndex == o.BaseIndex && Names.SequenceEqual(o.Names);
    public override bool Equals(object? obj) => Equals(obj as SizeTable);
    public override int GetHashCode() => HashCode.Combine(BaseIndex, Names.Count);
}
