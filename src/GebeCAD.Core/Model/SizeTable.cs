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
        Regular = Names.Count;
    }

    /// <summary>La tabla con otras detrás (las tallas especiales, 0.45): no entran en el escalado.</summary>
    private SizeTable(SizeTable table, IReadOnlyList<string> special)
    {
        (Names, BaseIndex, Regular) = ([.. table.Names, .. special], table.BaseIndex, table.Regular);
    }

    internal SizeTable With(IReadOnlyList<string> special) => new(this, special);

    /// <summary>Cuántas son de la tabla; las que siguen son especiales.</summary>
    public int Regular { get; }

    public static SizeTable Default { get; } = new(["36", "38", "40", "42", "44"], 2);

    /// <summary>Tabla para empezar (0.26): nombre y tallas.</summary>
    public sealed record Preset(string Name, SizeTable Table);

    /// <summary>Tablas habituales para empezar; la primera es la de serie.</summary>
    public static IReadOnlyList<Preset> Presets { get; } =
    [
        new("36 a 44 (base 40)", Default),
        new("34 a 48 (base 40)", new(["34", "36", "38", "40", "42", "44", "46", "48"], 3)),
        new("S a XL (base M)", new(["S", "M", "L", "XL"], 1)),
        new("XS a XXL (base M)", new(["XS", "S", "M", "L", "XL", "XXL"], 2)),
        new("Caballero o señora 36 a 46 (base 40)", new(["36", "38", "40", "42", "44", "46"], 2)),
        new("Caballero 46 a 58 (base 50)", new(["46", "48", "50", "52", "54", "56", "58"], 2)),
        new("Niño 3 a 12 (base 8)", new(["3", "4", "5", "6", "7", "8", "9", "10", "11", "12"], 5)),
        new("Infantil 2 a 16 (base 8)", new(["2", "4", "6", "8", "10", "12", "14", "16"], 3)),
    ];

    private static readonly string[] LetterSizes = ["XXS", "XS", "S", "M", "L", "XL", "XXL", "3XL", "4XL", "5XL"];

    /// <summary>Tallas dentro de una frase: «la talla 36», «las tallas 36, 38 y 42».</summary>
    public static string InWords(IReadOnlyList<string> names) =>
        names.Count == 1 ? $"la talla {names[0]}" : $"las tallas {string.Join(", ", names.Take(names.Count - 1))} y {names[^1]}";

    /// <summary>De menor a mayor si son todas números o todas letras (S, M, L…); si no, como están.</summary>
    public static IReadOnlyList<string> Sorted(IReadOnlyList<string> names)
    {
        var numbers = names.Select(n => double.TryParse(n.Trim(), System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray();
        if (numbers.All(double.IsFinite)) return [.. names.Zip(numbers).OrderBy(p => p.Second).Select(p => p.First)];
        static int Letter(string name) => name.Trim().ToUpperInvariant() switch { "2XS" => 0, "2XL" => 6, "XXXL" => 7, "XXXXL" => 8, var n => Array.IndexOf(LetterSizes, n) };
        return names.All(n => Letter(n) >= 0) ? [.. names.OrderBy(Letter)] : names;
    }

    /// <summary>
    /// Talla que sigue a las que hay (para «Añadir talla»): 36, 38, 40 → 42; S, M, L → XL. Vacío si no se adivina.
    /// Nunca devuelve una que ya está.
    /// </summary>
    public static string SuggestNext(IReadOnlyList<string> names)
    {
        var clean = names.Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();
        if (clean.Length == 0) return "";
        var upper = clean.Select(n => n.ToUpperInvariant()).ToArray();
        if (upper.All(n => LetterSizes.Contains(n)))
        {
            var last = upper.Max(n => Array.IndexOf(LetterSizes, n));
            return last + 1 < LetterSizes.Length ? LetterSizes[last + 1] : "";
        }
        var numbers = new List<int>();
        foreach (var n in clean)
        {
            if (!int.TryParse(n, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v)) return "";
            numbers.Add(v);
        }
        numbers.Sort();
        var step = numbers.Count >= 2 && numbers[^1] - numbers[^2] > 0 ? numbers[^1] - numbers[^2] : 2;
        var next = numbers[^1] + step;
        while (numbers.Contains(next)) next += step;
        return next.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public IReadOnlyList<string> Names { get; }
    public int BaseIndex { get; }
    public int Count => Names.Count;

    /// <summary>Número de saltos de talla (36→38, 38→40…): uno menos que tallas.</summary>
    public int StepCount => Regular - 1;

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

    public bool Equals(SizeTable? o) => o is not null && BaseIndex == o.BaseIndex && Regular == o.Regular && Names.SequenceEqual(o.Names);
    public override bool Equals(object? obj) => Equals(obj as SizeTable);
    public override int GetHashCode() => HashCode.Combine(BaseIndex, Names.Count);
}
