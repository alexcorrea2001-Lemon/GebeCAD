using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Una pieza concreta a cortar: pieza, talla y número de copia.</summary>
public readonly record struct MarkerInstance(int PieceId, int SizeIndex, int Copy);

/// <summary>
/// Pieza colocada en la tela: posición de su esquina inferior izquierda, giro de 180° (el hilo queda al revés) y volteo
/// (reflejada de arriba abajo: el hilo sigue en el mismo sentido, como la otra pieza de un par). Desde la 0.42, además, los grados que va inclinada
/// (positivo = al contrario que las agujas del reloj, entre −90 y 90) y el grupo de piezas unidas al que pertenece (0 = suelta).
/// </summary>
public readonly record struct Placement(MarkerInstance Instance, Vec2 Offset, bool Rotated180, bool Flipped, double TiltDeg = 0, int Group = 0);

/// <summary>Zona mala de la tela (0.42): un rectángulo con una tara o una mancha, donde no se puede poner nada.</summary>
public readonly record struct FabricFlaw(Vec2 Min, Vec2 Max)
{
    public IReadOnlyList<Vec2> Outline => [Min, new Vec2(Max.X, Min.Y), Max, new Vec2(Min.X, Max.Y)];
}

/// <summary>
/// Ajustes de la marcada (0.21): código, separación entre piezas, resguardo a los orillos, tejido tubular (los bordes
/// son dobleces: sin resguardo), giros permitidos y límites del tendido (categoría, capas y largo máximos).
/// </summary>
public sealed record MarkerSettings(
    string Code,
    double GapMm,
    double SelvedgeMm,
    bool Tubular,
    bool Rotate180Allowed,
    bool FlipAllowed,
    string Category,
    int? MaxPlies,
    double? MaxSpreadMm)
{
    public const double MaxGapMm = 500;
    public const double MaxSelvedgeMm = 500;

    /// <summary>Grados que se puede inclinar una pieza como mucho (0.42). Con 0, el hilo va siempre a lo largo de la tela.</summary>
    public double MaxTiltDeg { get; init; }

    public static readonly MarkerSettings Default = new("", 0, 0, false, true, true, "", null, null);

    /// <summary>Resguardo que de verdad se aplica: en tubular no hay orillos.</summary>
    public double EffectiveSelvedgeMm => Tubular ? 0 : SelvedgeMm;

    public string? Validate(double fabricWidthMm)
    {
        if (Code.Length > 120 || Category.Length > 60) return "El código o la categoría de la marcada son demasiado largos.";
        if (!double.IsFinite(GapMm) || GapMm < 0 || GapMm > MaxGapMm) return "La separación entre piezas debe estar entre 0 y 50 cm.";
        if (!double.IsFinite(SelvedgeMm) || SelvedgeMm < 0 || SelvedgeMm > MaxSelvedgeMm) return "El resguardo al orillo debe estar entre 0 y 50 cm.";
        if (EffectiveSelvedgeMm * 2 >= fabricWidthMm) return "Con ese resguardo no queda tela útil.";
        if (!double.IsFinite(MaxTiltDeg) || MaxTiltDeg < 0 || MaxTiltDeg > 90) return "Los grados que se puede inclinar una pieza van de 0 a 90.";
        if (MaxPlies is { } p && (p < 1 || p > 1000)) return "Las capas máximas deben estar entre 1 y 1000.";
        if (MaxSpreadMm is { } l && (!double.IsFinite(l) || l <= 0 || l > 1_000_000)) return "El largo máximo de tendido no es válido.";
        return null;
    }
}

/// <summary>
/// Marcada de un tejido (0.42): ancho de tela, orden (cantidad por talla y piezas por prenda), piezas colocadas, zonas malas y ajustes.
/// Inmutable: cada cambio crea una marcada nueva (así se deshace fácilmente).
/// </summary>
public sealed record Marker(
    double FabricWidthMm,
    IReadOnlyList<int> SizeQuantities,
    IReadOnlyDictionary<int, int> PieceCopies,
    IReadOnlyList<Placement> Placements,
    MarkerSettings? Settings = null)
{
    /// <summary>Los ajustes, o los de siempre si la marcada no tiene.</summary>
    public MarkerSettings Options => Settings ?? MarkerSettings.Default;

    /// <summary>Tejido del que es la marcada.</summary>
    public string Fabric { get; init; } = "";

    public IReadOnlyList<FabricFlaw> Flaws { get; init; } = [];

    public const int MaxFlaws = 200;
    public const double DefaultWidthMm = 1500;
    public const double MaxWidthMm = 100_000;
    public const int MaxQuantity = 1000;
    public const int MaxCopies = 100;

    public static Marker CreateDefault(SizeTable sizes) =>
        new(DefaultWidthMm, Enumerable.Range(0, sizes.Count).Select(i => i == sizes.BaseIndex ? 1 : 0).ToArray(),
            new Dictionary<int, int>(), []);

    public int QuantityOf(int sizeIndex) => sizeIndex < SizeQuantities.Count ? SizeQuantities[sizeIndex] : 0;

    /// <summary>Piezas por prenda escritas en la marcada. Las que no están salen del modelo: ver <see cref="MarkerGeometry.CopiesOf"/>.</summary>
    public int CopiesOf(int pieceId) => PieceCopies.TryGetValue(pieceId, out var c) ? c : 1;

    public string? Validate()
    {
        if (!double.IsFinite(FabricWidthMm) || FabricWidthMm <= 0 || FabricWidthMm > MaxWidthMm) return "El ancho de la tela no es válido.";
        if (SizeQuantities.Any(q => q < 0 || q > MaxQuantity)) return $"Las cantidades por talla deben estar entre 0 y {MaxQuantity}.";
        if (PieceCopies.Values.Any(c => c < 0 || c > MaxCopies)) return $"Las piezas por prenda deben estar entre 0 y {MaxCopies}.";
        if (Fabric.Length > 60) return "El nombre del tejido es demasiado largo.";
        if (Placements.Any(p => !double.IsFinite(p.TiltDeg) || Math.Abs(p.TiltDeg) > 90 || p.Group < 0)) return "Hay piezas giradas o unidas de una forma no válida.";
        if (Flaws.Count > MaxFlaws) return "Hay demasiadas zonas malas.";
        if (Flaws.Any(f => !f.Min.IsWithinLimits || !f.Max.IsWithinLimits || f.Max.X - f.Min.X < 1 || f.Max.Y - f.Min.Y < 1)) return "Una zona mala necesita al menos 1 mm de largo y de ancho.";
        if (Placements.Any(p => !p.Offset.IsWithinLimits || p.Instance.SizeIndex < 0 || p.Instance.Copy < 0)) return "Hay piezas colocadas en posiciones no válidas.";
        if (Placements.Select(p => p.Instance).Distinct().Count() != Placements.Count) return "Una pieza está colocada dos veces.";
        return Options.Validate(FabricWidthMm);
    }

    public bool Equals(Marker? o) =>
        o is not null && FabricWidthMm == o.FabricWidthMm && SizeQuantities.SequenceEqual(o.SizeQuantities)
        && PieceCopies.Count == o.PieceCopies.Count && PieceCopies.All(kv => o.PieceCopies.TryGetValue(kv.Key, out var v) && v == kv.Value)
        && Placements.SequenceEqual(o.Placements) && Options == o.Options && Fabric == o.Fabric && Flaws.SequenceEqual(o.Flaws);

    public override int GetHashCode() => HashCode.Combine(FabricWidthMm, SizeQuantities.Count, Placements.Count);
}
