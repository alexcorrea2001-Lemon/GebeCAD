using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Un arreglo (0.45): lo que se mueve cada punto por cada centímetro que se pida. (0, −1) es que baja entero; (0,25, 0), que se va a la derecha una
/// cuarta parte. Son las reglas de arreglo de AccuMark. Un punto con (0, 0) se queda quieto aunque esté en medio de una curva que cambia.
/// </summary>
public sealed record Alteration(string Name, IReadOnlyDictionary<int, Vec2> Points)
{
    /// <summary>Lo que mide en cada talla el cuerpo o la prenda (mm), por nombre de talla. Sirve para escribir la medida del cliente en vez de la diferencia.</summary>
    public IReadOnlyDictionary<string, double> Measures { get; init; } = new Dictionary<string, double>();

    public bool Equals(Alteration? o) => o is not null && Name == o.Name && Same(Points, o.Points) && Same(Measures, o.Measures);

    public override int GetHashCode() => HashCode.Combine(Name, Points.Count);

    internal static bool Same<K, V>(IReadOnlyDictionary<K, V> a, IReadOnlyDictionary<K, V> b) where K : notnull =>
        a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && Equals(v, x.Value));
}

/// <summary>
/// Una talla que sale de otra con sus arreglos (0.45): «40 L», o la de un cliente. Vale en la orden, la marcada, el plotter y el costo como las demás.
/// </summary>
/// <param name="Amounts">Cuánto se pide de cada arreglo (mm), por su nombre.</param>
public sealed record SpecialSize(string Name, string Size, IReadOnlyDictionary<string, double> Amounts)
{
    /// <summary>Es de un cliente concreto, no un largo.</summary>
    public bool Custom { get; init; }

    public bool Equals(SpecialSize? o) => o is not null && Name == o.Name && Size == o.Size && Custom == o.Custom && Alteration.Same(Amounts, o.Amounts);

    public override int GetHashCode() => HashCode.Combine(Name, Size, Custom);
}
