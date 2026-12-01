using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Una pieza concreta a cortar: pieza, talla y número de copia.</summary>
public readonly record struct MarkerInstance(int PieceId, int SizeIndex, int Copy);

/// <summary>Pieza colocada en la tela: posición de su esquina inferior izquierda, giro de 180° y volteo.</summary>
public readonly record struct Placement(MarkerInstance Instance, Vec2 Offset, bool Rotated180, bool Flipped);

/// <summary>
/// Marcada: ancho de tela, orden (cantidad por talla y piezas por prenda) y piezas colocadas.
/// Inmutable: cada cambio crea una marcada nueva (así se deshace fácilmente).
/// </summary>
public sealed record Marker(
    double FabricWidthMm,
    IReadOnlyList<int> SizeQuantities,
    IReadOnlyDictionary<int, int> PieceCopies,
    IReadOnlyList<Placement> Placements)
{
    public const double DefaultWidthMm = 1500;
    public const double MaxWidthMm = 100_000;
    public const int MaxQuantity = 1000;
    public const int MaxCopies = 100;

    public static Marker CreateDefault(SizeTable sizes) =>
        new(DefaultWidthMm, Enumerable.Range(0, sizes.Count).Select(i => i == sizes.BaseIndex ? 1 : 0).ToArray(),
            new Dictionary<int, int>(), []);

    public int QuantityOf(int sizeIndex) => sizeIndex < SizeQuantities.Count ? SizeQuantities[sizeIndex] : 0;

    public int CopiesOf(int pieceId) => PieceCopies.TryGetValue(pieceId, out var c) ? c : 1;

    public string? Validate()
    {
        if (!double.IsFinite(FabricWidthMm) || FabricWidthMm <= 0 || FabricWidthMm > MaxWidthMm) return "El ancho de la tela no es válido.";
        if (SizeQuantities.Any(q => q < 0 || q > MaxQuantity)) return $"Las cantidades por talla deben estar entre 0 y {MaxQuantity}.";
        if (PieceCopies.Values.Any(c => c < 1 || c > MaxCopies)) return $"Las piezas por prenda deben estar entre 1 y {MaxCopies}.";
        if (Placements.Any(p => !p.Offset.IsWithinLimits || p.Instance.SizeIndex < 0 || p.Instance.Copy < 0)) return "Hay piezas colocadas en posiciones no válidas.";
        if (Placements.Select(p => p.Instance).Distinct().Count() != Placements.Count) return "Una pieza está colocada dos veces.";
        return null;
    }

    public bool Equals(Marker? o) =>
        o is not null && FabricWidthMm == o.FabricWidthMm && SizeQuantities.SequenceEqual(o.SizeQuantities)
        && PieceCopies.Count == o.PieceCopies.Count && PieceCopies.All(kv => o.PieceCopies.TryGetValue(kv.Key, out var v) && v == kv.Value)
        && Placements.SequenceEqual(o.Placements);

    public override int GetHashCode() => HashCode.Combine(FabricWidthMm, SizeQuantities.Count, Placements.Count);
}
