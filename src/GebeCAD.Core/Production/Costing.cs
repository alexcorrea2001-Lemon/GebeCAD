using System.Globalization;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>De dónde sale la tela que gasta un tejido.</summary>
public enum CostSource
{
    /// <summary>De la marcada, que está hecha para ese tejido y lleva todas las tallas.</summary>
    Marker,

    /// <summary>Estimada con el aprovechamiento de la marcada: le faltan tallas de la orden.</summary>
    MarkerEfficiency,

    /// <summary>Estimada con el aprovechamiento escrito.</summary>
    Typed,

    /// <summary>Estimada con el aprovechamiento de siempre (80 %).</summary>
    Assumed,
}

/// <summary>Lo que dice la marcada: de qué tejido es, sus medidas y cuántas prendas lleva de cada talla. <c>Problem</c>: por qué no vale, o null.</summary>
public sealed record MarkerMeasure(string Fabric, double WidthMm, double LengthMm, double EfficiencyPct, IReadOnlyList<int> Garments, string? Problem)
{
    /// <summary>Hojas que se tienden cada vez que se corta la marcada: 2 con la tela enfrentada.</summary>
    public int PliesPerLay { get; init; } = 1;

    /// <summary>La marcada lleva también otros modelos: el largo es la parte que le toca a este por la tela que ocupa.</summary>
    public bool Shared { get; init; }

    /// <summary>Tela que hay en cada centímetro de largo respecto a su ancho: el doble en tubular, que son dos hojas.</summary>
    public int LayersPerWidth { get; init; } = 1;

    /// <summary>Prendas de las demás variantes del modelo (0.52), por su número en la marcada.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<int>> Others { get; init; } = new Dictionary<int, IReadOnlyList<int>>();

    /// <summary>
    /// Marcadas del reparto de la orden (0.52), o 0 si no viene de ahí. Entonces el largo es el de toda la tela, las prendas son las que salen de todas las
    /// capas y <see cref="Plies"/> dice cuántas son.
    /// </summary>
    public int Planned { get; init; }
    public int Plies { get; init; }

    public int GarmentsOf(int line, int size) => (line == 0 ? Garments : Others.GetValueOrDefault(line) ?? []) is var g && size < g.Count ? g[size] : 0;
}

/// <summary>Lo que gasta de tela cada prenda de una variante (0.52). <c>PerGarment</c>: null si ningún tejido tiene precio.</summary>
public sealed record VariantCost(string Name, int Garments, double? PerGarment);

/// <summary>
/// Un tejido del costo. <c>LengthMm</c>: tela para todas las prendas, con la de más; <c>PerSizeMm</c>: la de una prenda de cada talla.
/// <c>WastePct</c>: parte de la tela que no acaba en piezas. <c>Cost</c>: null si no tiene precio.
/// </summary>
public sealed record FabricCost(string Fabric, double WidthMm, CostSource Source, double EfficiencyPct, int? Plies, int Pieces, double LengthMm, double PerGarmentMm,
    double WastePct, double? Cost, double? CostPerGarment, IReadOnlyList<double> PerSizeMm, string Note)
{
    /// <summary>La de una prenda de cada variante, de las tallas que se piden (0.52).</summary>
    public IReadOnlyList<double> PerVariantMm { get; init; } = [];
}

/// <summary>
/// El costo. <c>Total</c> y <c>PerGarment</c>: solo la tela, null si ningún tejido tiene precio; <c>WithoutPrice</c>: los que se usan y no lo tienen.
/// <c>Expenses</c>: los otros gastos de cada prenda.
/// </summary>
public sealed record CostSheet(int Garments, bool FromOrder, IReadOnlyList<int> Quantities, IReadOnlyList<FabricCost> Fabrics, double? Total, double? PerGarment,
    IReadOnlyList<string> WithoutPrice, IReadOnlyList<Expense> Expenses)
{
    public double ExpensesPerGarment => Expenses.Sum(e => e.Amount);

    /// <summary>De qué variante es la tela de cada talla; en blanco, si el modelo no las tiene.</summary>
    public string SizesOf { get; init; } = "";

    /// <summary>Lo que cuesta cada variante, si el modelo las tiene (0.52).</summary>
    public IReadOnlyList<VariantCost> Variants { get; init; } = [];

    /// <summary>Cada prenda, con la tela y los otros gastos; null si no hay ningún precio.</summary>
    public double? AllPerGarment => PerGarment is null && Expenses.Count == 0 ? null : (PerGarment ?? 0) + ExpensesPerGarment;

    /// <summary>Todas las prendas, con la tela y los otros gastos.</summary>
    public double? AllTotal => AllPerGarment * Garments;
}

/// <summary>
/// Costo de la tela del modelo (0.40). Las prendas son las de la orden; sin orden, las de la marcada. El tejido que está marcado gasta lo que mide su
/// marcada por las capas que hacen falta; los demás se estiman: superficie de sus piezas entre el ancho y el aprovechamiento.
/// </summary>
public static class Costing
{
    public const double AssumedEfficiencyPct = 80;

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Tejidos del modelo; si no tiene, el de la orden o «Principal».</summary>
    public static IReadOnlyList<Fabric> FabricsOf(PatternDocument doc) =>
        doc.Model.Fabrics.Count > 0 ? doc.Model.Fabrics
        : [doc.Order is { } o ? new Fabric(o.Fabric, o.WidthMm) : new Fabric(Fabric.CommonNames[0], 1500)];

    /// <summary>Tejido del que se corta una pieza: el suyo o, si no tiene datos, el primero (para no olvidarla).</summary>
    private static string FabricOf(PatternDocument doc, PieceEntity piece, string first) => doc.Model.CutOf(piece.Id)?.Fabric ?? first;

    private static int PerGarment(PatternDocument doc, PieceEntity piece) => doc.Model.CutOf(piece.Id)?.Quantity ?? 1;

    /// <summary>Las variantes del modelo: su número, cómo se llaman y con qué número van en la marcada. Sin variantes, la prenda.</summary>
    private static (int Variant, string Name, int Line)[] LinesOf(PatternDocument doc) =>
        doc.Model.Variants.Count == 0 ? [(0, "", 0)] : [.. doc.Model.Variants.Select(v => (v.Number, v.Name, MarkerBook.LineOfVariant(v.Number)))];

    /// <summary>Cuántas de esa pieza lleva una prenda de esa variante, si es de ese tejido y se corta en esa talla.</summary>
    private static int CopiesIn(PatternDocument doc, PieceEntity piece, int variant, string fabric, string first, int size)
    {
        if (!doc.Model.Carries(piece.Id, variant) || !Cutting.CutsInSize(doc, piece.Id, size, variant)) return 0;
        var cut = doc.Model.CutOf(piece.Id, variant);
        return (cut?.Fabric ?? first) == fabric ? cut?.Quantity ?? 1 : 0;
    }

    /// <summary>¿Lleva la marcada las piezas de ese tejido, todas y ninguna más?</summary>
    private static bool Carries(PatternDocument doc, Marker m, string fabric, string first)
    {
        int Asked(PieceEntity p) => !doc.Model.Carries(p.Id, 0) || (doc.Model.CutOf(p.Id, 0)?.Fabric ?? first) != fabric ? 0 : doc.Model.CutOf(p.Id, 0)?.Quantity ?? 1;
        return doc.PiecesOnTable.All(p => MarkerGeometry.CopiesOf(doc, m, p.Id) == Asked(p));
    }

    /// <summary>De qué tejido es una marcada que no lo dice (las de antes de la 0.42): el de las piezas que lleva o, si no cuadra, el de la orden o el primero.</summary>
    internal static string FabricOfOld(PatternDocument doc, Marker m)
    {
        var fabrics = FabricsOf(doc);
        return (fabrics.FirstOrDefault(f => doc.PiecesOnTable.Any(p => FabricOf(doc, p, fabrics[0].Name) == f.Name) && Carries(doc, m, f.Name, fabrics[0].Name)) ?? fabrics.FirstOrDefault(f => f.Name == doc.Order?.Fabric) ?? fabrics[0]).Name;
    }

    /// <summary>Lo que se sabe por las marcadas: una por cada tejido del modelo que tenga algo colocado en la suya.</summary>
    public static IReadOnlyList<MarkerMeasure> Measures(PatternDocument doc) =>
        [.. FabricsOf(doc).Select(f => Measure(doc, f.Name)).OfType<MarkerMeasure>()];

    /// <summary>Qué parte de la marcada es de este patrón, por la tela que ocupan sus piezas (0.51): 1 si no lleva otros modelos.</summary>
    private static double ShareOf(PatternDocument doc, Marker m)
    {
        if (m.Placements.All(p => MarkerBook.IsOurs(p.Instance.PieceId))) return 1;
        double Area(IEnumerable<Placement> placed) => placed.Sum(p => Math.Abs(GebeCAD.Core.Geometry.Polygon.SignedArea(MarkerGeometry.PlacedShape(doc, m, p))));
        var all = MarkerGeometry.ValidPlacements(doc, m);
        return Area(all.Where(p => MarkerBook.IsOurs(p.Instance.PieceId))) / Math.Max(Area(all), 1e-9);
    }

    private static MarkerMeasure? Measure(PatternDocument doc, string fabric)
    {
        var made = doc.MarkersOf(fabric);
        if (made.All(m => m.Times.Count == 0)) return Measure(doc, fabric, made[0]);
        // Las del reparto de la orden, juntas: toda la tela y todas las prendas que salen de ella.
        var all = made.Where(m => m.Times.Count > 0).Select(m => (Marker: m, Measured: Measure(doc, fabric, m))).ToArray();
        if (all.All(x => x.Measured is null)) return null;
        double Mm((Marker Marker, MarkerMeasure? Measured) x) => (x.Measured?.LengthMm ?? 0) * x.Marker.Repeats * (x.Measured?.PliesPerLay ?? 1);
        var total = all.Sum(Mm);
        IReadOnlyList<int> Out(int line) => [.. Enumerable.Range(0, doc.CutSizes.Count).Select(k => all.Sum(x => x.Marker.QuantityOf(line, k) * x.Marker.Repeats))];
        return new MarkerMeasure(fabric, all[0].Marker.FabricWidthMm, total, all.Sum(x => Mm(x) * (x.Measured?.EfficiencyPct ?? 0)) / Math.Max(total, 1e-9), Out(0),
            all.Any(x => x.Measured is null) ? "falta por hacer alguna marcada de la orden" : all.Select(x => x.Measured!.Problem).FirstOrDefault(p => p is not null) is { } bad ? "en una marcada de la orden, " + bad : null)
        {
            Others = LinesOf(doc).Where(l => l.Line > 0).ToDictionary(l => l.Line, l => Out(l.Line)),
            Planned = all.Length, Plies = all.Sum(x => x.Marker.Repeats * MarkerGeometry.PliesPerLay(x.Marker.Options)),
            Shared = all.Any(x => x.Measured is { Shared: true }), LayersPerWidth = all.Max(x => x.Measured?.LayersPerWidth ?? 1),
        };
    }

    private static MarkerMeasure? Measure(PatternDocument doc, string fabric, Marker m)
    {
        if (LinesOf(doc).Sum(l => m.Quantities(l.Line).Sum()) == 0 || MarkerGeometry.ValidPlacements(doc, m).Count == 0) return null;
        var left = MarkerGeometry.Unplaced(doc, m).Count;
        var problem = !Carries(doc, m, fabric, FabricsOf(doc)[0].Name) ? "las piezas por prenda no son las del modelo" : left == 1 ? "falta 1 pieza por colocar" : left > 1 ? $"faltan {left} piezas por colocar"
            : MarkerGeometry.Issues(doc, m).Count > 0 ? "hay piezas que se montan o se salen; corrígela" : null;
        var share = ShareOf(doc, m);
        return new MarkerMeasure(fabric, m.FabricWidthMm, MarkerGeometry.Length(doc, m) * share, MarkerGeometry.EfficiencyPercent(doc, m),
            [.. Enumerable.Range(0, doc.CutSizes.Count).Select(k => m.QuantityOf(k))], problem)
        {
            Others = LinesOf(doc).Where(l => l.Line > 0).ToDictionary(l => l.Line, l => (IReadOnlyList<int>)[.. Enumerable.Range(0, doc.CutSizes.Count).Select(k => m.QuantityOf(l.Line, k))]),
            PliesPerLay = MarkerGeometry.PliesPerLay(m.Options),
            Shared = share < 1,
            LayersPerWidth = m.Options is { Spread: FabricSpread.Tubular, PerPlacement: 2 } ? 2 : 1,
        };
    }

    /// <summary>El costo con esos tejidos (los del modelo, o como están escritos en la ventana).</summary>
    public static CostSheet Of(PatternDocument doc, IReadOnlyList<Fabric> fabrics, IReadOnlyList<MarkerMeasure>? markers, IReadOnlyList<Expense>? expenses = null)
    {
        if (fabrics.Count == 0) throw new ArgumentException("No hay ningún tejido.");
        var lines = LinesOf(doc);
        var order = doc.Order is { } o && lines.Any(l => doc.CutSizes.Names.Any(n => o.QuantityOf(l.Line, n) > 0)) ? doc.Order : null;
        var first = doc.MarkerOf(fabrics[0].Name);
        // De cada variante, las prendas de cada talla.
        int[][] quantities = [.. lines.Select(l => Enumerable.Range(0, doc.CutSizes.Count).Select(k => order?.QuantityOf(l.Line, doc.CutSizes.Names[k]) ?? first.QuantityOf(l.Line, k)).ToArray())];
        if (quantities.Sum(q => q.Sum()) == 0) quantities[0][doc.CutSizes.BaseIndex] = 1;
        var garments = quantities.Sum(q => q.Sum());
        var rows = fabrics.Select(f => One(doc, fabrics[0].Name, f, order, quantities, garments, markers?.FirstOrDefault(m => m.Fabric == f.Name))).ToArray();
        var priced = rows.Where(r => r.Cost is not null).ToArray();
        double? total = priced.Length == 0 ? null : priced.Sum(r => r.Cost!.Value);
        return new CostSheet(garments, order is not null, [.. Enumerable.Range(0, doc.CutSizes.Count).Select(k => quantities.Sum(q => q[k]))], rows, total, total / garments,
            [.. rows.Where(r => r.Pieces > 0 && r.Cost is null).Select(r => r.Fabric)], expenses ?? doc.Model.Expenses)
        {
            SizesOf = lines[Shown(quantities)].Name,
            Variants = doc.Model.Variants.Count == 0 ? [] : [.. lines.Select((l, i) => new VariantCost(l.Name, quantities[i].Sum(),
                fabrics.All(f => f.PricePerMetre is null) ? null : fabrics.Select((f, k) => (f.PricePerMetre ?? 0) * rows[k].PerVariantMm[i] / 1000).Sum()))],
        };
    }

    private static FabricCost One(PatternDocument doc, string first, Fabric f, ProductionOrder? order, int[][] quantities, int garments, MarkerMeasure? marker)
    {
        var lines = LinesOf(doc);
        var sizes = Enumerable.Range(0, doc.CutSizes.Count).ToArray();
        var pieces = doc.PiecesOnTable.Where(p => lines.Any(l => sizes.Any(k => CopiesIn(doc, p, l.Variant, f.Name, first, k) > 0))).ToArray();
        var count = pieces.Sum(p => lines.Select((l, i) => sizes.Sum(k => quantities[i][k] == 0 ? 0 : CopiesIn(doc, p, l.Variant, f.Name, first, k) * quantities[i][k])).Sum());
        var width = order is not null && order.Fabric == f.Name ? order.WidthMm : f.WidthMm;
        var (source, efficiency) = f.EfficiencyPct is double typed ? (CostSource.Typed, typed) : (CostSource.Assumed, AssumedEfficiencyPct);

        // Superficie de tela en piezas (con su margen, y más grandes si la tela encoge) de una prenda de cada talla.
        var (longer, wider) = doc.MarkerOf(f.Name).Options.Growth;
        double[][] areas = [.. lines.Select(l => sizes.Select(k => pieces.Sum(p => CopiesIn(doc, p, l.Variant, f.Name, first, k) is > 0 and var n ? n * CutArea(doc, p, k) * longer * wider : 0)).ToArray())];
        // La de una prenda de cada variante: la media de las tallas que se piden o, si no se pide ninguna, la de la talla base.
        double[] each = [.. lines.Select((_, i) => quantities[i].Sum() is > 0 and var n ? sizes.Sum(k => areas[i][k] * quantities[i][k]) / n : areas[i][doc.CutSizes.BaseIndex])];
        var needed = lines.Select((_, i) => sizes.Sum(k => areas[i][k] * quantities[i][k])).Sum();
        var extra = 1 + (f.ExtraPct ?? 0) / 100;
        if (count == 0) return new(f.Name, width, source, efficiency, null, 0, 0, 0, 0, null, null, new double[sizes.Length], pieces.Length == 0 ? "Ninguna pieza es de este tejido." : "Ninguna pieza se corta en estas tallas.")
        {
            PerVariantMm = [.. each.Select(a => a / (width * efficiency / 100) * extra)],
        };
        double length;
        int? plies = null;
        var layers = 1;
        string note;
        if (marker is { Problem: null, LengthMm: > 0, EfficiencyPct: > 0 })
        {
            (width, layers) = (marker.WidthMm, marker.LayersPerWidth);
            efficiency = marker.EfficiencyPct;
            var asked = lines.SelectMany((l, i) => sizes.Where(k => quantities[i][k] > 0 && areas[i][k] > 0).Select(k => (l.Line, l.Name, Size: k, Many: quantities[i][k]))).ToArray();
            string Named((int Line, string Name, int Size, int Many) x) => doc.CutSizes.Names[x.Size] + (lines.Length > 1 ? $" de {x.Name}" : "");
            // Del reparto de la orden tienen que salir todas las prendas; una marcada suelta se corta las veces que haga falta.
            var without = asked.Where(x => marker.GarmentsOf(x.Line, x.Size) < (marker.Planned > 0 ? x.Many : 1)).Select(Named).ToArray();
            if (without.Length == 0 && marker.Planned > 0)
            {
                (source, plies, length) = (CostSource.Marker, marker.Plies, marker.LengthMm);
                note = $"De {(marker.Planned == 1 ? "la marcada" : $"las {marker.Planned} marcadas")} de la orden: {plies} {(plies == 1 ? "capa" : "capas")} en total." + (marker.Shared ? " Es la parte de este patrón: llevan también otros modelos." : "");
            }
            else if (without.Length == 0)
            {
                source = CostSource.Marker;
                var lays = asked.Max(x => (x.Many + marker.GarmentsOf(x.Line, x.Size) - 1) / marker.GarmentsOf(x.Line, x.Size));
                plies = lays * marker.PliesPerLay;
                length = marker.LengthMm * plies.Value;
                note = $"De la marcada: {Metres(marker.LengthMm)} por capa × {plies} {(plies == 1 ? "capa" : "capas")}." + (marker.Shared ? " Es la parte de este patrón: la marcada lleva también otros modelos." : "");
                var made = (marker.Garments.Sum() + marker.Others.Values.Sum(o => o.Sum())) * lays;
                if (made > garments) note += $" En esas capas salen {made} prendas y se piden {garments}.";
            }
            else
            {
                source = CostSource.MarkerEfficiency;
                length = needed / (width * layers * efficiency / 100);
                note = $"Estimado con el aprovechamiento de la marcada: {(marker.Planned > 0 ? "no salen todas las prendas de" : "no lleva")} {(without.Length == 1 ? "la talla" : "las tallas")} {string.Join(", ", without)}.";
            }
        }
        else
        {
            length = needed / (width * efficiency / 100);
            note = marker?.Problem is { } why ? $"Estimado: {(marker.Planned > 0 ? "" : "en la marcada ")}{why}."
                : source == CostSource.Typed ? "Estimado con el aprovechamiento escrito." : $"Estimado al {AssumedEfficiencyPct:0} %. Para el dato exacto, haz su marcada.";
        }
        length *= extra;
        // Con variantes, la de cada talla es de la primera que se pida.
        var perSize = areas[Shown(quantities)].Select(a => length * a / needed).ToArray();
        double? cost = f.PricePerMetre is double price ? length / 1000 * price : null;
        return new(f.Name, width, source, efficiency, plies, count, length, length / garments, (1 - needed / (length * width * layers)) * 100, cost, cost / garments, perSize, note) { PerVariantMm = [.. each.Select(a => length * a / needed)] };
    }

    /// <summary>La primera variante de la que se pide alguna prenda.</summary>
    private static int Shown(int[][] quantities) => Math.Max(0, Array.FindIndex(quantities, q => q.Sum() > 0));

    internal static double CutArea(PatternDocument doc, PieceEntity piece, int size)
    {
        var sized = doc.ForSize(size).Whole;
        return Math.Abs(Polygon.SignedArea(sized.PieceCutLine(sized.PieceOf(piece.Id))));
    }

    public static string Metres(double mm) => (mm / 1000).ToString("#,0.00", Es) + " m";

    public static string Money(double amount, string currency) => (amount.ToString("#,0.00", Es) + " " + currency).TrimEnd();
}
