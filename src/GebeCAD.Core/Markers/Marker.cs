using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Una pieza concreta a cortar: pieza, talla, número de copia y, si se ha partido en la marcada (0.43), qué parte.</summary>
public readonly record struct MarkerInstance(int PieceId, int SizeIndex, int Copy, PiecePart? Part = null)
{
    /// <summary>La pieza entera de la que sale.</summary>
    public MarkerInstance Whole => this with { Part = null };

    /// <summary>A mano: el de los registros escribe todas sus propiedades, y <see cref="Whole"/> es otra igual que esta, sin fin.</summary>
    public override string ToString() => $"pieza {PieceId}, talla {SizeIndex}, copia {Copy}" + (Part is { } part ? part.Second ? ", parte 2" : ", parte 1" : "");
}

/// <summary>
/// Una de las dos partes de una pieza partida (0.43): por dónde se parte, medido desde el principio de la pieza (<c>Across</c>) o desde su borde de abajo,
/// tal como entra en la tela; la costura que se añade a cada lado del corte; y si es la segunda parte.
/// </summary>
public readonly record struct PiecePart(bool Across, double AtMm, double SeamMm, bool Second);

/// <summary>Cómo se tiende la tela (0.43).</summary>
public enum FabricSpread
{
    /// <summary>Una hoja encima de otra, todas del derecho.</summary>
    Open,

    /// <summary>Enfrentada: una hoja del derecho y otra del revés, cara con cara.</summary>
    FaceToFace,

    /// <summary>Doblada a lo largo: orillo con orillo.</summary>
    Folded,

    /// <summary>Tubular: un tubo aplastado, sin orillos.</summary>
    Tubular,
}

/// <summary>Hacia dónde van las prendas (0.43).</summary>
public enum Bundling
{
    SameWay,

    /// <summary>Una sí y otra no.</summary>
    AlternateGarments,

    /// <summary>Todas las de una talla igual; la talla siguiente, al revés.</summary>
    AlternateSizes,
}

/// <summary>Dibujo de la tela (0.43): rayas a lo largo (cada cuánto y a qué distancia del borde de abajo) y a través (del principio). 0 = no hay.</summary>
public sealed record FabricPattern(double StripeMm, double StripeOffsetMm, double PlaidMm, double PlaidOffsetMm)
{
    public static readonly FabricPattern None = new(0, 0, 0, 0);

    public string? Validate()
    {
        foreach (var (repeat, offset) in new[] { (StripeMm, StripeOffsetMm), (PlaidMm, PlaidOffsetMm) })
        {
            if (!double.IsFinite(repeat) || repeat < 0 || repeat > 5000 || (repeat > 0 && repeat < 2)) return "Las rayas de la tela se repiten entre 0,2 cm y 5 m (0 si no hay).";
            if (!double.IsFinite(offset) || Math.Abs(offset) > 5000) return "La distancia a la primera raya no es válida.";
        }
        return null;
    }
}

/// <summary>Lo que se le permite a una pieza en la marcada (0.43). Lo que es null, como diga la tela.</summary>
public sealed record PieceLimits
{
    public bool? HalfTurn { get; init; }
    public bool? Flip { get; init; }
    public double? MaxTiltDeg { get; init; }

    /// <summary>Hueco que se deja a su alrededor, además de la separación entre piezas.</summary>
    public double ExtraGapMm { get; init; }

    public bool IsDefault => this == new PieceLimits();

    public string? Validate() =>
        MaxTiltDeg is { } t && (!double.IsFinite(t) || t < 0 || t > 90) ? "Los grados que se puede inclinar una pieza van de 0 a 90."
        : !double.IsFinite(ExtraGapMm) || ExtraGapMm < 0 || ExtraGapMm > MarkerSettings.MaxGapMm ? "El hueco alrededor de una pieza debe estar entre 0 y 50 cm." : null;
}

/// <summary>
/// Pieza colocada en la tela: posición de su esquina inferior izquierda, giro de 180° (el hilo queda al revés) y volteo
/// (reflejada de arriba abajo: el hilo sigue en el mismo sentido, como la otra pieza de un par). Desde la 0.42, además, los grados que va inclinada
/// (positivo = al contrario que las agujas del reloj, entre −90 y 90) y el grupo de piezas unidas al que pertenece (0 = suelta).
/// </summary>
public readonly record struct Placement(MarkerInstance Instance, Vec2 Offset, bool Rotated180, bool Flipped, double TiltDeg = 0, int Group = 0)
{
    /// <summary>Media pieza, puesta en el doblez de la tela (0.43): al abrirla sale entera.</summary>
    public bool Folded { get; init; }
}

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
    FabricSpread Spread,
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

    /// <summary>Con la tela en dos hojas (enfrentada, doblada o tubular), cada pieza colocada cuenta por dos. En las marcadas de antes, no.</summary>
    public bool Doubled { get; init; } = true;

    public Bundling Bundling { get; init; }

    public FabricPattern Pattern { get; init; } = FabricPattern.None;

    public static readonly MarkerSettings Default = new("", 0, 0, FabricSpread.Open, true, true, "", null, null);

    /// <summary>Resguardo abajo: en tubular y en la doblada no hay orillo, es el doblez.</summary>
    public double LowSelvedgeMm => Spread is FabricSpread.Tubular or FabricSpread.Folded ? 0 : SelvedgeMm;

    /// <summary>Resguardo arriba: en tubular no hay orillo.</summary>
    public double HighSelvedgeMm => Spread == FabricSpread.Tubular ? 0 : SelvedgeMm;

    /// <summary>Piezas que salen de cada una colocada.</summary>
    public int PerPlacement => Spread != FabricSpread.Open && Doubled ? 2 : 1;

    public string? Validate(double layWidthMm)
    {
        if (Code.Length > 120 || Category.Length > 60) return "El código o la categoría de la marcada son demasiado largos.";
        if (!double.IsFinite(GapMm) || GapMm < 0 || GapMm > MaxGapMm) return "La separación entre piezas debe estar entre 0 y 50 cm.";
        if (!double.IsFinite(SelvedgeMm) || SelvedgeMm < 0 || SelvedgeMm > MaxSelvedgeMm) return "El resguardo al orillo debe estar entre 0 y 50 cm.";
        if (LowSelvedgeMm + HighSelvedgeMm >= layWidthMm) return "Con ese resguardo no queda tela útil.";
        if (!double.IsFinite(MaxTiltDeg) || MaxTiltDeg < 0 || MaxTiltDeg > 90) return "Los grados que se puede inclinar una pieza van de 0 a 90.";
        if (!Enum.IsDefined(Spread) || !Enum.IsDefined(Bundling)) return "La forma de tender la tela no es válida.";
        if (Pattern.Validate() is { } pattern) return pattern;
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

    /// <summary>Permisos de las piezas que no van como diga la tela (0.43), por pieza.</summary>
    public IReadOnlyDictionary<int, PieceLimits> Limits { get; init; } = new Dictionary<int, PieceLimits>();

    /// <summary>Piezas partidas en la marcada (0.43): cada entera, con su primera parte.</summary>
    public IReadOnlyDictionary<MarkerInstance, PiecePart> Splits { get; init; } = new Dictionary<MarkerInstance, PiecePart>();

    /// <summary>Lo que mide de ancho la tela tendida: la mitad si va doblada a lo largo.</summary>
    public double LayWidthMm => Options.Spread == FabricSpread.Folded ? FabricWidthMm / 2 : FabricWidthMm;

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
        if (Limits.Values.Select(l => l.Validate()).FirstOrDefault(e => e is not null) is { } limit) return limit;
        if (Splits.Any(s => s.Key.Part is not null || s.Value.Second || !double.IsFinite(s.Value.AtMm) || s.Value.AtMm <= 0 || !double.IsFinite(s.Value.SeamMm) || s.Value.SeamMm < 0 || s.Value.SeamMm > 200))
            return "Hay una pieza partida por un sitio no válido.";
        return Options.Validate(LayWidthMm);
    }

    public bool Equals(Marker? o) =>
        o is not null && FabricWidthMm == o.FabricWidthMm && SizeQuantities.SequenceEqual(o.SizeQuantities)
        && PieceCopies.Count == o.PieceCopies.Count && PieceCopies.All(kv => o.PieceCopies.TryGetValue(kv.Key, out var v) && v == kv.Value)
        && Placements.SequenceEqual(o.Placements) && Options == o.Options && Fabric == o.Fabric && Flaws.SequenceEqual(o.Flaws)
        && Limits.Count == o.Limits.Count && Limits.All(kv => o.Limits.TryGetValue(kv.Key, out var v) && v == kv.Value)
        && Splits.Count == o.Splits.Count && Splits.All(kv => o.Splits.TryGetValue(kv.Key, out var v) && v == kv.Value);

    public override int GetHashCode() => HashCode.Combine(FabricWidthMm, SizeQuantities.Count, Placements.Count);
}
