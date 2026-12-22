using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>
/// Tejido del modelo: nombre («Principal», «Forro», «Entretela»…) y ancho útil en mm. Para el costo (0.40), si se han escrito: precio del metro,
/// aprovechamiento con el que se estima (%) y tela de más por puntas, taras o pruebas (%).
/// </summary>
public sealed record Fabric(string Name, double WidthMm, double? PricePerMetre = null, double? EfficiencyPct = null, double? ExtraPct = null)
{
    public const double MaxPrice = 1_000_000_000;

    public const int MaxNameLength = 60;
    public const double MinWidthMm = 100;
    public const double MaxWidthMm = 10_000;

    /// <summary>Anchos habituales del taller (cm), para la lista desplegable.</summary>
    public static readonly double[] CommonWidthsCm = [90, 140, 145, 150, 160];

    /// <summary>Tejidos habituales, para empezar un modelo.</summary>
    public static readonly string[] CommonNames = ["Principal", "Forro", "Entretela", "Contraste", "Vivo"];
}

/// <summary>Otro gasto de cada prenda además de la tela (0.40): botones, corte, confección…</summary>
public sealed record Expense(string Name, double Amount)
{
    public static readonly string[] CommonNames = ["Botones, hilo y cremalleras", "Corte", "Confección", "Plancha y embalaje"];
}

/// <summary>
/// Cómo se corta una pieza: de qué tejido, cuántas por prenda, si van por pares (izquierda y derecha, una
/// reflejada) y en qué tallas (null = en todas). Las tallas van por nombre.
/// </summary>
public sealed record PieceCut(string Fabric, int Quantity, bool Pairs, IReadOnlyList<string>? Sizes)
{
    public const int MaxQuantity = 100;

    public bool Equals(PieceCut? o) =>
        o is not null && Fabric == o.Fabric && Quantity == o.Quantity && Pairs == o.Pairs
        && (Sizes is null ? o.Sizes is null : o.Sizes is not null && Sizes.SequenceEqual(o.Sizes));

    public override int GetHashCode() => HashCode.Combine(Fabric, Quantity, Pairs, Sizes?.Count);

    /// <summary>¿Se corta en esa talla?</summary>
    public bool InSize(string sizeName) => Sizes is null || Sizes.Contains(sizeName);
}

/// <summary>
/// Excepción de costura: en las tallas de <c>FromSize</c> a <c>ToSize</c> (por nombre, ambas incluidas), el tramo
/// <c>EdgeIndex</c> de la pieza lleva otro margen. La talla base siempre usa el margen general de la pieza.
/// </summary>
public readonly record struct SeamException(int PieceId, int EdgeIndex, string FromSize, string ToSize, double SeamMm);

/// <summary>
/// Modelo: la «ficha» de la prenda. Referencia, descripción, tejidos, cómo se corta cada pieza y las excepciones de
/// costura por talla. Inmutable: cada cambio crea un modelo nuevo.
/// </summary>
public sealed record GarmentModel(
    string Reference,
    string Description,
    IReadOnlyList<Fabric> Fabrics,
    IReadOnlyDictionary<int, PieceCut> Cuts,
    IReadOnlyList<SeamException> SeamExceptions)
{
    public const int MaxTextLength = 200;
    public const int MaxExpenses = 50;

    /// <summary>Otros gastos de cada prenda (0.40).</summary>
    public IReadOnlyList<Expense> Expenses { get; init; } = [];

    public static readonly GarmentModel Empty = new("", "", [], new Dictionary<int, PieceCut>(), []);

    public bool IsEmpty => Reference.Length == 0 && Description.Length == 0 && Fabrics.Count == 0 && Cuts.Count == 0 && SeamExceptions.Count == 0 && Expenses.Count == 0;

    public PieceCut? CutOf(int pieceId) => Cuts.TryGetValue(pieceId, out var c) ? c : null;

    public Fabric? FabricNamed(string name) => Fabrics.FirstOrDefault(f => f.Name == name);

    public GarmentModel WithCut(int pieceId, PieceCut? cut)
    {
        var cuts = new Dictionary<int, PieceCut>(Cuts);
        if (cut is null) cuts.Remove(pieceId);
        else cuts[pieceId] = cut;
        return this with { Cuts = cuts };
    }

    public bool Equals(GarmentModel? o) =>
        o is not null && Reference == o.Reference && Description == o.Description && Fabrics.SequenceEqual(o.Fabrics)
        && Cuts.Count == o.Cuts.Count && Cuts.All(kv => o.Cuts.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value))
        && SeamExceptions.SequenceEqual(o.SeamExceptions) && Expenses.SequenceEqual(o.Expenses);

    public override int GetHashCode() => HashCode.Combine(Reference, Fabrics.Count, Cuts.Count, SeamExceptions.Count);

    /// <summary>Margen del tramo en esa talla si hay una excepción que la cubre; si no, null. La base nunca la tiene.</summary>
    public double? SeamFor(SizeTable sizes, int pieceId, int edgeIndex, int sizeIndex)
    {
        if (sizeIndex == sizes.BaseIndex || SeamExceptions.Count == 0) return null;
        double? found = null;
        foreach (var e in SeamExceptions)
        {
            if (e.PieceId != pieceId || e.EdgeIndex != edgeIndex) continue;
            var (a, b) = (IndexOf(sizes, e.FromSize), IndexOf(sizes, e.ToSize));
            if (a < 0 || b < 0) continue;
            if (sizeIndex >= Math.Min(a, b) && sizeIndex <= Math.Max(a, b)) found = e.SeamMm; // la última manda
        }
        return found;
    }

    internal static int IndexOf(SizeTable sizes, string name)
    {
        for (var i = 0; i < sizes.Count; i++)
            if (sizes.Names[i] == name) return i;
        return -1;
    }

    /// <summary>Comprueba el modelo contra el documento. Devuelve el motivo si no vale, o null.</summary>
    public string? Validate(PatternDocument doc)
    {
        if (Reference.Length > MaxTextLength || Description.Length > MaxTextLength) return $"La referencia y la descripción pueden tener como mucho {MaxTextLength} letras.";
        foreach (var f in Fabrics)
        {
            if (f.Name.Trim().Length == 0) return "Cada tejido necesita un nombre.";
            if (f.Name.Length > Fabric.MaxNameLength) return $"El nombre del tejido puede tener como mucho {Fabric.MaxNameLength} letras.";
            if (!double.IsFinite(f.WidthMm) || f.WidthMm < Fabric.MinWidthMm || f.WidthMm > Fabric.MaxWidthMm)
                return $"El ancho de «{f.Name}» debe estar entre {Fabric.MinWidthMm / 10:0} y {Fabric.MaxWidthMm / 10:0} cm.";
            if (f.PricePerMetre is double price && !(price >= 0 && price <= Fabric.MaxPrice)) return $"El precio de «{f.Name}» no es válido.";
            if (f.EfficiencyPct is double used && !(used > 0 && used <= 100)) return $"El aprovechamiento de «{f.Name}» debe estar entre 1 y 100 %.";
            if (f.ExtraPct is double extra && !(extra >= 0 && extra <= 100)) return $"La tela de más de «{f.Name}» debe estar entre 0 y 100 %.";
        }
        if (Expenses.Count > MaxExpenses) return $"Como mucho, {MaxExpenses} gastos.";
        foreach (var e in Expenses)
        {
            if (e.Name.Trim().Length == 0) return "Escribe de qué es cada gasto.";
            if (e.Name.Length > Fabric.MaxNameLength) return $"El nombre del gasto puede tener como mucho {Fabric.MaxNameLength} letras.";
            if (!(e.Amount >= 0 && e.Amount <= Fabric.MaxPrice)) return $"El importe de «{e.Name}» no es válido.";
        }
        if (Fabrics.Select(f => f.Name.Trim().ToLowerInvariant()).Distinct().Count() != Fabrics.Count) return "Hay dos tejidos con el mismo nombre.";
        foreach (var (pieceId, cut) in Cuts)
        {
            var name = doc.FindPiece(pieceId)?.Name ?? $"la pieza {pieceId}";
            if (doc.FindPiece(pieceId) is null) return "Hay un corte de una pieza que ya no existe.";
            if (FabricNamed(cut.Fabric) is null) return $"El tejido de {name} («{cut.Fabric}») no está en la lista de tejidos.";
            if (cut.Quantity < 1 || cut.Quantity > PieceCut.MaxQuantity) return $"{name}: cortar entre 1 y {PieceCut.MaxQuantity}.";
            if (cut.Pairs && cut.Quantity % 2 != 0) return $"{name}: en pares la cantidad tiene que ser par (2, 4…).";
            if (cut.Sizes is { } s)
            {
                if (s.Count == 0) return $"{name}: elige al menos una talla.";
                if (s.Any(n => IndexOf(doc.Sizes, n) < 0)) return $"{name}: hay una talla que no está en la tabla de tallas.";
            }
        }
        foreach (var e in SeamExceptions)
        {
            if (doc.FindPiece(e.PieceId) is not { } piece) return "Hay una costura por talla de una pieza que ya no existe.";
            if (e.EdgeIndex < 0 || e.EdgeIndex >= piece.Edges.Count) return $"{piece.Name}: la costura por talla es de un tramo que ya no existe.";
            if (!double.IsFinite(e.SeamMm) || e.SeamMm < 0 || e.SeamMm > PieceEntity.MaxSeamMm) return "El margen debe estar entre 0 y 100 cm.";
            var (a, b) = (IndexOf(doc.Sizes, e.FromSize), IndexOf(doc.Sizes, e.ToSize));
            if (a < 0 || b < 0) return "La costura por talla usa una talla que no está en la tabla.";
            if (doc.Sizes.BaseIndex >= Math.Min(a, b) && doc.Sizes.BaseIndex <= Math.Max(a, b))
                return $"La talla base ({doc.Sizes.BaseName}) usa el margen general: cámbialo con «Margen» sin tallas.";
        }
        return null;
    }
}
