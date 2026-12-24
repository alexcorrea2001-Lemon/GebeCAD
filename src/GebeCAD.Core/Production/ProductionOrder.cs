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

/// <summary>Prendas de un modelo o variante en un color (0.52). <c>Model</c>, su número en la marcada; <c>Color</c>, su sitio en la lista de colores.</summary>
public sealed record OrderRow(int Model, int Color, IReadOnlyDictionary<string, int> Quantities)
{
    public bool Equals(OrderRow? o) => o is not null && Model == o.Model && Color == o.Color && ProductionOrder.Same(Quantities, o.Quantities);

    public override int GetHashCode() => HashCode.Combine(Model, Color, Quantities.Count);
}

/// <summary>Un tejido en la orden (0.52): su ancho y lo que se puede tender. Null, sin límite.</summary>
public sealed record OrderFabric(string Name, double WidthMm)
{
    public int? MaxPlies { get; init; }
    public double? MaxSpreadMm { get; init; }

    /// <summary>Prendas en cada marcada, como mucho.</summary>
    public int? MaxGarments { get; init; }

    /// <summary>El color de la prenda da igual: el mismo forro para todas.</summary>
    public bool AnyColor { get; init; }
}

/// <summary>
/// Orden de producción: lo que pide la fábrica sobre el modelo. Número, tejido (con su ancho y largo disponible),
/// límites del tendido, casado de cuadro o raya y cantidad por talla (por nombre de talla). Desde la 0.52 puede llevar colores, otras variantes, otros
/// modelos y los límites de cada tejido; <c>Quantities</c> son las prendas de nuestro modelo en el primer color.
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
    public const int MaxColors = 100;
    public const double MaxExtraPct = 50;

    /// <summary>Colores que se piden (0.52). Vacío: uno solo, sin nombre.</summary>
    public IReadOnlyList<string> Colors { get; init; } = [];

    /// <summary>Las demás filas: otros colores, otras variantes y otros modelos.</summary>
    public IReadOnlyList<OrderRow> Rows { get; init; } = [];

    /// <summary>Prendas en cada marcada del tejido principal, como mucho.</summary>
    public int? MaxGarments { get; init; }

    /// <summary>En el tejido principal, el color da igual.</summary>
    public bool AnyColor { get; init; }

    /// <summary>Prendas de más que se aceptan de cada talla, en %, si así hacen falta menos marcadas.</summary>
    public double ExtraPct { get; init; }

    /// <summary>Los demás tejidos del modelo, los que se han cambiado.</summary>
    public IReadOnlyList<OrderFabric> Fabrics { get; init; } = [];

    /// <summary>Cuántos colores se cuentan: uno, si no se han escrito.</summary>
    public int ColorCount => Math.Max(1, Colors.Count);

    /// <summary>Prendas de nuestro modelo (en su primera variante) de esa talla, de todos los colores.</summary>
    public int QuantityOf(string size) => QuantityOf(0, size);

    /// <summary>Prendas de un modelo o variante, de todos los colores.</summary>
    public int QuantityOf(int model, string size) => Enumerable.Range(0, ColorCount).Sum(c => QuantityOf(model, c, size));

    public int QuantityOf(int model, int color, string size) => QuantitiesOf(model, color).GetValueOrDefault(size);

    public IReadOnlyDictionary<string, int> QuantitiesOf(int model, int color) =>
        model == 0 && color == 0 ? Quantities : Rows.FirstOrDefault(r => r.Model == model && r.Color == color)?.Quantities ?? new Dictionary<string, int>();

    /// <summary>Con esas prendas de un modelo en un color.</summary>
    public ProductionOrder WithRow(int model, int color, IReadOnlyDictionary<string, int> quantities)
    {
        if (model == 0 && color == 0) return this with { Quantities = quantities };
        var others = Rows.Where(r => r.Model != model || r.Color != color);
        return this with { Rows = [.. (quantities.Values.All(q => q == 0) ? others : others.Append(new OrderRow(model, color, quantities))).OrderBy(r => r.Model).ThenBy(r => r.Color)] };
    }

    /// <summary>Con un color más. El primero se queda con las prendas que ya había sin color.</summary>
    public ProductionOrder WithColor(string name) => this with { Colors = [.. Colors, name] };

    /// <summary>Sin ese color ni sus prendas. Al quitar el único que hay, sus prendas se quedan, ya sin color.</summary>
    public ProductionOrder WithoutColor(int color)
    {
        if (color < 0 || color >= Colors.Count) return this;
        if (Colors.Count == 1) return this with { Colors = [] };
        var left = this with { Colors = [.. Colors.Where((_, c) => c != color)], Quantities = new Dictionary<string, int>(), Rows = [] };
        foreach (var r in Rows.Prepend(new OrderRow(0, 0, Quantities)).Where(r => r.Color != color)) left = left.WithRow(r.Model, r.Color > color ? r.Color - 1 : r.Color, r.Quantities);
        return left;
    }

    /// <summary>Prendas en total: de todos los modelos, variantes, colores y tallas que hay ahora.</summary>
    public int TotalGarments(PatternDocument doc) => doc.ForMarkers.Models.Sum(m => m.Doc.CutSizes.Names.Sum(n => QuantityOf(m.Number, n)));

    /// <summary>Cómo va en la orden ese tejido: lo escrito o, si no se ha tocado, el ancho y los límites que tenga su marcada.</summary>
    public OrderFabric FabricOf(PatternDocument doc, string name)
    {
        if (name == Fabric) return new OrderFabric(name, WidthMm) { MaxPlies = MaxPlies, MaxSpreadMm = MaxSpreadMm, MaxGarments = MaxGarments, AnyColor = AnyColor };
        if (Fabrics.FirstOrDefault(f => f.Name == name) is { } own) return own;
        var m = doc.MarkerOf(name);
        return new OrderFabric(name, m.FabricWidthMm) { MaxPlies = m.Options.MaxPlies ?? MaxPlies, MaxSpreadMm = m.Options.MaxSpreadMm ?? MaxSpreadMm, MaxGarments = MaxGarments };
    }

    public ProductionOrder WithFabric(OrderFabric f) => f.Name == Fabric ? this with { WidthMm = f.WidthMm, MaxPlies = f.MaxPlies, MaxSpreadMm = f.MaxSpreadMm, MaxGarments = f.MaxGarments, AnyColor = f.AnyColor }
        : this with { Fabrics = [.. Fabrics.Where(x => x.Name != f.Name), f] };

    /// <summary>La orden con las tallas de nuestro modelo cambiadas de nombre; las que devuelven null se quitan.</summary>
    internal ProductionOrder WithSizes(Func<string, string?> now)
    {
        Dictionary<string, int> Moved(IReadOnlyDictionary<string, int> old)
        {
            var quantities = new Dictionary<string, int>();
            foreach (var (name, q) in old) if (now(name) is { } to) quantities[to] = quantities.GetValueOrDefault(to) + q;
            return quantities;
        }
        return this with { Quantities = Moved(Quantities), Rows = [.. Rows.Select(r => GebeCAD.Core.Markers.MarkerBook.IsOurLine(r.Model) ? r with { Quantities = Moved(r.Quantities) } : r)] };
    }

    internal static bool Same(IReadOnlyDictionary<string, int> a, IReadOnlyDictionary<string, int> b) => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    public bool Equals(ProductionOrder? o) =>
        o is not null && Number == o.Number && Fabric == o.Fabric && WidthMm == o.WidthMm && LengthMm == o.LengthMm
        && MaxSpreadMm == o.MaxSpreadMm && MaxPlies == o.MaxPlies && MinEfficiencyPct == o.MinEfficiencyPct && GapMm == o.GapMm
        && Direction == o.Direction && Match == o.Match && MatchLines.SequenceEqual(o.MatchLines) && Notes == o.Notes
        && Same(Quantities, o.Quantities) && Colors.SequenceEqual(o.Colors) && Rows.SequenceEqual(o.Rows) && Fabrics.SequenceEqual(o.Fabrics)
        && MaxGarments == o.MaxGarments && AnyColor == o.AnyColor && ExtraPct == o.ExtraPct;

    public override int GetHashCode() => HashCode.Combine(Number, Fabric, WidthMm, Quantities.Count);

    /// <summary>Orden nueva para el documento: primer tejido del modelo (o «Principal» a 150 cm) y 1 prenda en la talla base.</summary>
    public static ProductionOrder CreateDefault(PatternDocument doc)
    {
        var fabric = doc.Model.Fabrics.FirstOrDefault() ?? new Production.Fabric("Principal", 1500);
        return new ProductionOrder("", fabric.Name, fabric.WidthMm, null, null, null, null, 0, FabricDirection.OneWay, MatchKind.None, [],
            new Dictionary<string, int> { [doc.Sizes.BaseName] = 1 }, "");
    }

    /// <summary>Prendas en cada marcada con las que empieza una orden nueva.</summary>
    public const int UsualGarments = 6;

    /// <summary>
    /// La orden con la que se empieza a escribir (0.52): las prendas que ya lleve la marcada, de todos los modelos. Si no hay ninguna empezada, una de la talla
    /// base.
    /// </summary>
    public static ProductionOrder StartFor(PatternDocument doc)
    {
        var start = CreateDefault(doc) with { MaxGarments = UsualGarments };
        var m = doc.Marker;
        if (!doc.Markers.Any(x => x.Key == m.Key) || doc.ForMarkers.Models.All(x => m.Quantities(x.Number).Sum() == 0)) return start;
        foreach (var x in doc.ForMarkers.Models)
            start = start.WithRow(x.Number, 0, x.Doc.CutSizes.Names.Select((n, k) => (n, m.QuantityOf(x.Number, k))).Where(q => q.Item2 > 0).ToDictionary(q => q.n, q => q.Item2));
        return start;
    }

    /// <summary>Comprueba la orden. Devuelve el motivo si no vale, o null.</summary>
    public string? Validate(PatternDocument doc) => Problem(doc) ?? (TotalGarments(doc) == 0 ? "Pon la cantidad de al menos una talla." : null);

    /// <summary>
    /// Lo mismo, pero sin exigir que pida alguna prenda: al cambiar la tabla de tallas o quitar una variante se puede quedar a cero, y el archivo se tiene
    /// que poder abrir.
    /// </summary>
    internal string? Problem(PatternDocument doc)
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
        if (Colors.Count > MaxColors) return $"Una orden puede llevar {MaxColors} colores como mucho.";
        if (Colors.Any(c => c.Trim().Length == 0)) return "Cada color necesita un nombre.";
        if (Colors.Any(c => c.Length > Production.Fabric.MaxNameLength || c.Any(char.IsControl))) return $"El nombre de un color tiene como mucho {Production.Fabric.MaxNameLength} letras.";
        if (Colors.Select(c => Ui.CommandSearch.Normalize(c).Trim()).Distinct().Count() != Colors.Count) return "Hay dos colores que se llaman igual.";
        if (Rows.Select(r => (r.Model, r.Color)).Distinct().Count() != Rows.Count || Rows.Any(r => r.Color < 0 || r.Color >= ColorCount || (r.Model, r.Color) == (0, 0))) return "Las filas de la orden no son válidas.";
        if (!(ExtraPct is >= 0 and <= MaxExtraPct)) return $"Las prendas de más van de 0 a {MaxExtraPct:0} %.";
        foreach (var f in Fabrics.Prepend(new OrderFabric(Fabric, WidthMm) { MaxGarments = MaxGarments }))
        {
            if (!(f.WidthMm is >= Production.Fabric.MinWidthMm and <= Production.Fabric.MaxWidthMm)) return $"{f.Name}: el ancho de la tela debe estar entre {Production.Fabric.MinWidthMm / 10:0} y {Production.Fabric.MaxWidthMm / 10:0} cm.";
            if (f.MaxPlies is { } most && (most < 1 || most > MaxPliesLimit)) return $"{f.Name}: las capas máximas deben estar entre 1 y {MaxPliesLimit}.";
            if (f.MaxSpreadMm is { } table && !(table is > 0 and <= 1_000_000)) return $"{f.Name}: el largo máximo de tendido no es válido.";
            if (f.MaxGarments is { } many && (many < 1 || many > GebeCAD.Core.Markers.Marker.MaxQuantity)) return $"{f.Name}: las prendas de cada marcada van de 1 a {GebeCAD.Core.Markers.Marker.MaxQuantity}.";
        }
        if (Fabrics.Any(f => f.Name == Fabric) || Fabrics.Select(f => f.Name).Distinct().Count() != Fabrics.Count) return "Hay un tejido repetido en la orden.";
        foreach (var row in Rows)
        {
            if (row.Quantities.Values.Any(q => q < 0 || q > MaxQuantity)) return $"Las cantidades por talla deben estar entre 0 y {MaxQuantity}.";
            if (doc.ForMarkers.Models.FirstOrDefault(m => m.Number == row.Model) is not { Doc: { } own }) return "La orden pide prendas de un modelo que ya no está.";
            if (row.Quantities.Keys.Any(k => GarmentModel.IndexOf(own.CutSizes, k) < 0)) return "Hay una cantidad de una talla que no está en la tabla de tallas.";
        }
        if (Quantities.Values.Any(q => q < 0 || q > MaxQuantity)) return $"Las cantidades por talla deben estar entre 0 y {MaxQuantity}.";
        if (Quantities.Keys.Any(k => GarmentModel.IndexOf(doc.CutSizes, k) < 0)) return "Hay una cantidad de una talla que no está en la tabla de tallas.";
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
