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
}

/// <summary>
/// Un tejido del costo. <c>LengthMm</c>: tela para todas las prendas, con la de más; <c>PerSizeMm</c>: la de una prenda de cada talla.
/// <c>WastePct</c>: parte de la tela que no acaba en piezas. <c>Cost</c>: null si no tiene precio.
/// </summary>
public sealed record FabricCost(string Fabric, double WidthMm, CostSource Source, double EfficiencyPct, int? Plies, int Pieces, double LengthMm, double PerGarmentMm,
    double WastePct, double? Cost, double? CostPerGarment, IReadOnlyList<double> PerSizeMm, string Note);

/// <summary>
/// El costo. <c>Total</c> y <c>PerGarment</c>: solo la tela, null si ningún tejido tiene precio; <c>WithoutPrice</c>: los que se usan y no lo tienen.
/// <c>Expenses</c>: los otros gastos de cada prenda.
/// </summary>
public sealed record CostSheet(int Garments, bool FromOrder, IReadOnlyList<int> Quantities, IReadOnlyList<FabricCost> Fabrics, double? Total, double? PerGarment,
    IReadOnlyList<string> WithoutPrice, IReadOnlyList<Expense> Expenses)
{
    public double ExpensesPerGarment => Expenses.Sum(e => e.Amount);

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

    /// <summary>¿Lleva la marcada las piezas de ese tejido, todas y ninguna más?</summary>
    private static bool Carries(PatternDocument doc, Marker m, string fabric, string first) =>
        doc.PiecesOnTable.Any(p => FabricOf(doc, p, first) == fabric)
        && doc.PiecesOnTable.All(p => MarkerGeometry.CopiesOf(doc, m, p.Id) == (FabricOf(doc, p, first) == fabric ? PerGarment(doc, p) : 0));

    /// <summary>De qué tejido es una marcada que no lo dice (las de antes de la 0.42): el de las piezas que lleva o, si no cuadra, el de la orden o el primero.</summary>
    internal static string FabricOfOld(PatternDocument doc, Marker m)
    {
        var fabrics = FabricsOf(doc);
        return (fabrics.FirstOrDefault(f => Carries(doc, m, f.Name, fabrics[0].Name)) ?? fabrics.FirstOrDefault(f => f.Name == doc.Order?.Fabric) ?? fabrics[0]).Name;
    }

    /// <summary>Lo que se sabe por las marcadas: una por cada tejido del modelo que tenga algo colocado en la suya.</summary>
    public static IReadOnlyList<MarkerMeasure> Measures(PatternDocument doc) =>
        [.. FabricsOf(doc).Select(f => Measure(doc, f.Name)).OfType<MarkerMeasure>()];

    /// <summary>Qué parte de la marcada es de este patrón, por la tela que ocupan sus piezas (0.51): 1 si no lleva otros modelos.</summary>
    private static double ShareOf(PatternDocument doc, Marker m)
    {
        if (m.Placements.All(p => p.Instance.PieceId < GuestModel.Step)) return 1;
        double Area(IEnumerable<Placement> placed) => placed.Sum(p => Math.Abs(GebeCAD.Core.Geometry.Polygon.SignedArea(MarkerGeometry.PlacedShape(doc, m, p))));
        var all = MarkerGeometry.ValidPlacements(doc, m);
        return Area(all.Where(p => p.Instance.PieceId < GuestModel.Step)) / Math.Max(Area(all), 1e-9);
    }

    private static MarkerMeasure? Measure(PatternDocument doc, string fabric)
    {
        var m = doc.MarkerOf(fabric);
        if (m.SizeQuantities.Sum() == 0 || MarkerGeometry.ValidPlacements(doc, m).Count == 0) return null;
        var left = MarkerGeometry.Unplaced(doc, m).Count;
        var problem = !Carries(doc, m, fabric, FabricsOf(doc)[0].Name) ? "las piezas por prenda no son las del modelo" : left == 1 ? "falta 1 pieza por colocar" : left > 1 ? $"faltan {left} piezas por colocar"
            : MarkerGeometry.Issues(doc, m).Count > 0 ? "hay piezas que se montan o se salen; corrígela" : null;
        var share = ShareOf(doc, m);
        return new MarkerMeasure(fabric, m.FabricWidthMm, MarkerGeometry.Length(doc, m) * share, MarkerGeometry.EfficiencyPercent(doc, m),
            [.. Enumerable.Range(0, doc.CutSizes.Count).Select(k => m.QuantityOf(k))], problem)
        {
            PliesPerLay = MarkerGeometry.PliesPerLay(m.Options),
            Shared = share < 1,
            LayersPerWidth = m.Options is { Spread: FabricSpread.Tubular, PerPlacement: 2 } ? 2 : 1,
        };
    }

    /// <summary>El costo con esos tejidos (los del modelo, o como están escritos en la ventana).</summary>
    public static CostSheet Of(PatternDocument doc, IReadOnlyList<Fabric> fabrics, IReadOnlyList<MarkerMeasure>? markers, IReadOnlyList<Expense>? expenses = null)
    {
        if (fabrics.Count == 0) throw new ArgumentException("No hay ningún tejido.");
        var order = doc.Order is { } o && o.TotalGarments(doc.CutSizes) > 0 ? doc.Order : null;
        var first = doc.MarkerOf(fabrics[0].Name);
        var quantities = Enumerable.Range(0, doc.CutSizes.Count).Select(k => order?.QuantityOf(doc.CutSizes.Names[k]) ?? first.QuantityOf(k)).ToArray();
        if (quantities.Sum() == 0) quantities[doc.CutSizes.BaseIndex] = 1;
        var garments = quantities.Sum();
        var rows = fabrics.Select(f => One(doc, fabrics[0].Name, f, order, quantities, garments, markers?.FirstOrDefault(m => m.Fabric == f.Name))).ToArray();
        var priced = rows.Where(r => r.Cost is not null).ToArray();
        double? total = priced.Length == 0 ? null : priced.Sum(r => r.Cost!.Value);
        return new CostSheet(garments, order is not null, quantities, rows, total, total / garments, [.. rows.Where(r => r.Pieces > 0 && r.Cost is null).Select(r => r.Fabric)], expenses ?? doc.Model.Expenses);
    }

    private static FabricCost One(PatternDocument doc, string first, Fabric f, ProductionOrder? order, int[] quantities, int garments, MarkerMeasure? marker)
    {
        var sizes = Enumerable.Range(0, doc.CutSizes.Count).ToArray();
        var pieces = doc.PiecesOnTable.Where(p => FabricOf(doc, p, first) == f.Name).ToArray();
        var count = pieces.Sum(p => PerGarment(doc, p) * sizes.Where(k => Cutting.CutsInSize(doc, p.Id, k)).Sum(k => quantities[k]));
        var width = order is not null && order.Fabric == f.Name ? order.WidthMm : f.WidthMm;
        var (source, efficiency) = f.EfficiencyPct is double typed ? (CostSource.Typed, typed) : (CostSource.Assumed, AssumedEfficiencyPct);
        if (count == 0) return new(f.Name, width, source, efficiency, null, 0, 0, 0, 0, null, null, new double[sizes.Length], pieces.Length == 0 ? "Ninguna pieza es de este tejido." : "Ninguna pieza se corta en estas tallas.");

        // Superficie de tela en piezas (con su margen) de una prenda de cada talla.
        var areas = sizes.Select(k => pieces.Where(p => Cutting.CutsInSize(doc, p.Id, k)).Sum(p => PerGarment(doc, p) * CutArea(doc, p, k))).ToArray();
        var needed = sizes.Sum(k => areas[k] * quantities[k]);
        var extra = 1 + (f.ExtraPct ?? 0) / 100;
        double length;
        int? plies = null;
        var layers = 1;
        string note;
        if (marker is { Problem: null, LengthMm: > 0, EfficiencyPct: > 0 })
        {
            (width, layers) = (marker.WidthMm, marker.LayersPerWidth);
            efficiency = marker.EfficiencyPct;
            var without = sizes.Where(k => quantities[k] > 0 && marker.Garments[k] == 0).Select(k => doc.CutSizes.Names[k]).ToArray();
            if (without.Length == 0)
            {
                source = CostSource.Marker;
                var lays = sizes.Where(k => quantities[k] > 0).Max(k => (quantities[k] + marker.Garments[k] - 1) / marker.Garments[k]);
                plies = lays * marker.PliesPerLay;
                length = marker.LengthMm * plies.Value;
                note = $"De la marcada: {Metres(marker.LengthMm)} por capa × {plies} {(plies == 1 ? "capa" : "capas")}." + (marker.Shared ? " Es la parte de este patrón: la marcada lleva también otros modelos." : "");
                var made = marker.Garments.Sum() * lays;
                if (made > garments) note += $" En esas capas salen {made} prendas y se piden {garments}.";
            }
            else
            {
                source = CostSource.MarkerEfficiency;
                length = needed / (width * layers * efficiency / 100);
                note = $"Estimado con el aprovechamiento de la marcada: no lleva {(without.Length == 1 ? "la talla" : "las tallas")} {string.Join(", ", without)}.";
            }
        }
        else
        {
            length = needed / (width * efficiency / 100);
            note = marker?.Problem is { } why ? $"Estimado: en la marcada {why}."
                : source == CostSource.Typed ? "Estimado con el aprovechamiento escrito." : $"Estimado al {AssumedEfficiencyPct:0} %. Para el dato exacto, haz su marcada.";
        }
        length *= extra;
        var perSize = areas.Select(a => length * a / needed).ToArray();
        double? cost = f.PricePerMetre is double price ? length / 1000 * price : null;
        return new(f.Name, width, source, efficiency, plies, count, length, length / garments, (1 - needed / (length * width * layers)) * 100, cost, cost / garments, perSize, note);
    }

    private static double CutArea(PatternDocument doc, PieceEntity piece, int size)
    {
        var sized = doc.ForSize(size).Whole;
        return Math.Abs(Polygon.SignedArea(sized.PieceCutLine(sized.PieceOf(piece.Id))));
    }

    public static string Metres(double mm) => (mm / 1000).ToString("#,0.00", Es) + " m";

    public static string Money(double amount, string currency) => (amount.ToString("#,0.00", Es) + " " + currency).TrimEnd();
}
