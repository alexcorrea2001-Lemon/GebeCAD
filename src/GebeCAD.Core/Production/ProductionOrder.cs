using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>Dirección del tejido: con dibujo o pelo (todas las piezas en el mismo sentido) o sin dirección (se pueden girar 180°).</summary>
public enum FabricDirection
{
    OneWay,
    BothWays,
}

/// <summary>Qué hay que casar al cortar.</summary>
public enum MatchKind
{
    None,
    Stripes,
    Plaid,
}

/// <summary>
/// Línea de casado: en esa pieza, el cuadro o la raya tiene que caer igual sobre esa línea (interna o del contorno). Con número 0 casa con la raya de la
/// tela; del 1 al 15 (0.43), con las líneas del mismo número de las demás piezas de la prenda.
/// </summary>
public readonly record struct MatchLine(int PieceId, int LineId, int Number = 0)
{
    public const int MaxNumber = 15;
}

/// <summary>
/// Orden de producción: lo que pide la fábrica sobre el modelo. Número, tejido (con su ancho y largo disponible),
/// límites del tendido, casado de cuadro o raya y cantidad por talla (por nombre de talla).
/// </summary>
public sealed record ProductionOrder(
    string Number,
    string Fabric,
    double WidthMm,
    double? LengthMm,
    double? MaxSpreadMm,
    int? MaxPlies,
    double? MinEfficiencyPct,
    double GapMm,
    FabricDirection Direction,
    MatchKind Match,
    IReadOnlyList<MatchLine> MatchLines,
    IReadOnlyDictionary<string, int> Quantities,
    string Notes)
{
    public const int MaxQuantity = 100_000;
    public const int MaxPliesLimit = 1000;

    public int QuantityOf(string size) => Quantities.TryGetValue(size, out var q) ? q : 0;

    /// <summary>Prendas en total (todas las tallas de la tabla).</summary>
    public int TotalGarments(SizeTable sizes) => sizes.Names.Sum(QuantityOf);

    public bool Equals(ProductionOrder? o) =>
        o is not null && Number == o.Number && Fabric == o.Fabric && WidthMm == o.WidthMm && LengthMm == o.LengthMm
        && MaxSpreadMm == o.MaxSpreadMm && MaxPlies == o.MaxPlies && MinEfficiencyPct == o.MinEfficiencyPct && GapMm == o.GapMm
        && Direction == o.Direction && Match == o.Match && MatchLines.SequenceEqual(o.MatchLines) && Notes == o.Notes
        && Quantities.Count == o.Quantities.Count && Quantities.All(kv => o.Quantities.TryGetValue(kv.Key, out var v) && v == kv.Value);

    public override int GetHashCode() => HashCode.Combine(Number, Fabric, WidthMm, Quantities.Count);

    /// <summary>Orden nueva para el documento: primer tejido del modelo (o «Principal» a 150 cm) y 1 prenda en la talla base.</summary>
    public static ProductionOrder CreateDefault(PatternDocument doc)
    {
        var fabric = doc.Model.Fabrics.FirstOrDefault() ?? new Production.Fabric("Principal", 1500);
        return new ProductionOrder("", fabric.Name, fabric.WidthMm, null, null, null, null, 0, FabricDirection.OneWay, MatchKind.None, [],
            new Dictionary<string, int> { [doc.Sizes.BaseName] = 1 }, "");
    }

    /// <summary>Comprueba la orden. Devuelve el motivo si no vale, o null.</summary>
    public string? Validate(PatternDocument doc)
    {
        if (Number.Length > GarmentModel.MaxTextLength || Notes.Length > 2000) return "El número o las notas de la orden son demasiado largos.";
        if (Fabric.Trim().Length == 0) return "Elige el tejido de la orden.";
        if (!double.IsFinite(WidthMm) || WidthMm < Production.Fabric.MinWidthMm || WidthMm > Production.Fabric.MaxWidthMm)
            return $"El ancho de la tela debe estar entre {Production.Fabric.MinWidthMm / 10:0} y {Production.Fabric.MaxWidthMm / 10:0} cm.";
        if (LengthMm is { } l && (!double.IsFinite(l) || l <= 0 || l > 1_000_000)) return "El largo de la tela no es válido.";
        if (MaxSpreadMm is { } s && (!double.IsFinite(s) || s <= 0 || s > 1_000_000)) return "El largo máximo de tendido no es válido.";
        if (MaxPlies is { } p && (p < 1 || p > MaxPliesLimit)) return $"Las capas máximas deben estar entre 1 y {MaxPliesLimit}.";
        if (MinEfficiencyPct is { } e && (!double.IsFinite(e) || e <= 0 || e > 100)) return "El aprovechamiento mínimo debe estar entre 0 y 100 %.";
        if (!double.IsFinite(GapMm) || GapMm < 0 || GapMm > 500) return "La separación entre piezas debe estar entre 0 y 50 cm.";
        if (Quantities.Values.Any(q => q < 0 || q > MaxQuantity)) return $"Las cantidades por talla deben estar entre 0 y {MaxQuantity}.";
        if (Quantities.Keys.Any(k => GarmentModel.IndexOf(doc.CutSizes, k) < 0)) return "Hay una cantidad de una talla que no está en la tabla de tallas.";
        if (TotalGarments(doc.CutSizes) == 0) return "Pon la cantidad de al menos una talla.";
        foreach (var m in MatchLines)
        {
            if (m.Number is < 0 or > MatchLine.MaxNumber) return $"El número de una línea de casado va de 0 a {MatchLine.MaxNumber}.";
            if (doc.FindPiece(m.PieceId) is not { } piece) return "Hay una línea de casado de una pieza que ya no existe.";
            if (!piece.UsesLine(m.LineId) && !piece.UsesInternal(m.LineId)) return $"{piece.Name}: la línea de casado no es de esa pieza.";
        }
        if (Match == MatchKind.None && MatchLines.Count > 0) return "Hay líneas de casado pero la orden no pide casar cuadro ni raya.";
        return null;
    }
}
