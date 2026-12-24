using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>Una columna del reparto: una talla de un modelo o variante.</summary>
public readonly record struct PlanItem(int Model, int Size);

/// <summary>
/// El reparto de un tejido de la orden: lo que se pide de cada color y talla, y las marcadas que lo cortan. <c>Colors</c>: los de la orden, o uno en blanco
/// si no lleva o si en este tejido da igual.
/// </summary>
public sealed record FabricPlan(OrderFabric Fabric, IReadOnlyList<string> Colors, IReadOnlyList<PlanItem> Items, int[][] Wanted, IReadOnlyList<PlannedMarker> Markers)
{
    /// <summary>Prendas que salen de ese color y talla.</summary>
    public int MadeOf(int color, int item) => Markers.Sum(m => m.Garments[item] * m.Times[color]);

    public int WantedOf(int color, int item) => Wanted[color][item];

    private int Sum(Func<int, int, int> of) => Enumerable.Range(0, Colors.Count).Sum(c => Enumerable.Range(0, Items.Count).Sum(i => of(c, i)));

    /// <summary>Prendas que salen en total.</summary>
    public int Garments => Sum(MadeOf);

    /// <summary>Prendas que se piden y no salen.</summary>
    public int Missing => Sum((c, i) => Math.Max(0, WantedOf(c, i) - MadeOf(c, i)));

    /// <summary>Prendas que salen de más.</summary>
    public int Extra => Sum((c, i) => Math.Max(0, MadeOf(c, i) - WantedOf(c, i)));
}

/// <summary>
/// La orden repartida en marcadas (0.52). Como en AccuMark, de una orden salen solas todas las marcadas que hacen falta, con sus tallas y sus capas, y luego
/// se pueden cambiar a mano. El reparto no se guarda aparte: está en las propias marcadas.
/// </summary>
public static class OrderPlan
{
    /// <summary>El reparto de todos los tejidos que se cortan en la orden.</summary>
    public static IReadOnlyList<FabricPlan> All(PatternDocument doc, ProductionOrder order) =>
        [.. doc.MarkerFabrics.Select(f => For(doc, order, f)).Where(p => p.Items.Count > 0)];

    /// <summary>El reparto de un tejido, calculado.</summary>
    public static FabricPlan For(PatternDocument doc, ProductionOrder order, string fabric)
    {
        var empty = Asked(doc, order, fabric);
        if (empty.Items.Count == 0) return empty;
        var limits = new PlanLimits(empty.Fabric.MaxPlies is { } plies ? Math.Max(1, plies / PliesEach(doc, fabric)) : null, empty.Fabric.MaxGarments, empty.Fabric.MaxSpreadMm, order.ExtraPct);
        return empty with { Markers = CutPlan.Make(empty.Wanted, limits, [.. empty.Items.Select(i => GarmentLength(doc, empty.Fabric, i))]) };
    }

    /// <summary>El que hay en las marcadas del proyecto. Sin marcadas, si no se ha repartido.</summary>
    public static FabricPlan Current(PatternDocument doc, ProductionOrder order, string fabric)
    {
        var made = doc.MarkersOf(fabric).Where(m => m.Times.Count > 0).ToArray();
        return Filled(doc, Asked(doc, order, fabric), [.. made.Select(m => ((Func<PlanItem, int>)(i => m.QuantityOf(i.Model, i.Size)), m.Times))]);
    }

    /// <summary>
    /// El mismo reparto con lo que se pide ahora, para cuando se ha cambiado a mano y luego cambia la orden: las marcadas se quedan como estaban y se ve lo que
    /// falta o sobra.
    /// </summary>
    public static FabricPlan Again(PatternDocument doc, ProductionOrder order, FabricPlan before) =>
        Filled(doc, Asked(doc, order, before.Fabric.Name), [.. before.Markers.Select(m => ((Func<PlanItem, int>)(i => Garments(before, m, i.Model, i.Size)), (IReadOnlyDictionary<string, int>)TimesOf(before, m)))]);

    private static FabricPlan Filled(PatternDocument doc, FabricPlan asked, IReadOnlyList<(Func<PlanItem, int> Garments, IReadOnlyDictionary<string, int> Times)> made)
    {
        // Lo que lleve una marcada sin que se pida también cuenta: sale de más.
        PlanItem[] items = [.. asked.Items, .. doc.ForMarkers.Models.SelectMany(x => Enumerable.Range(0, x.Doc.CutSizes.Count).Select(k => new PlanItem(x.Number, k)))
            .Where(i => !asked.Items.Contains(i) && Cuts(doc, asked.Fabric.Name, i) && made.Any(m => m.Garments(i) > 0))];
        string[] colors = [.. asked.Colors, .. made.SelectMany(m => m.Times.Keys).Distinct().Where(c => !asked.Colors.Contains(c))];
        return asked with
        {
            Colors = colors, Items = items,
            Wanted = [.. colors.Select((_, c) => items.Select((_, i) => c < asked.Colors.Count && i < asked.Items.Count ? asked.Wanted[c][i] : 0).ToArray())],
            Markers = [.. made.Select(m => new PlannedMarker([.. items.Select(m.Garments)], [.. colors.Select(c => m.Times.GetValueOrDefault(c))]))],
        };
    }

    /// <summary>Lo que se pide de un tejido, sin repartir. Las prendas que no llevan nada de él no cuentan.</summary>
    private static FabricPlan Asked(PatternDocument doc, ProductionOrder order, string fabric)
    {
        var own = order.FabricOf(doc, fabric);
        PlanItem[] items = [.. from m in doc.ForMarkers.Models
                               from k in Enumerable.Range(0, m.Doc.CutSizes.Count)
                               where order.QuantityOf(m.Number, m.Doc.CutSizes.Names[k]) > 0
                               let item = new PlanItem(m.Number, k)
                               where Cuts(doc, fabric, item)
                               select item];
        var names = doc.ForMarkers.Models.ToDictionary(m => m.Number, m => m.Doc.CutSizes.Names);
        var together = order.Colors.Count == 0 || own.AnyColor;
        return new FabricPlan(own, together ? [""] : order.Colors, items,
            [.. (together ? [null] : Enumerable.Range(0, order.Colors.Count).Select(c => (int?)c)).Select(c => items.Select(i => c is { } one ? order.QuantityOf(i.Model, one, names[i.Model][i.Size]) : order.QuantityOf(i.Model, names[i.Model][i.Size])).ToArray())], []);
    }

    /// <summary>¿Lleva esa prenda alguna pieza de ese tejido?</summary>
    private static bool Cuts(PatternDocument doc, string fabric, PlanItem item) => PiecesOf(doc, fabric, item).Any();

    private static IEnumerable<(MarkerModel Model, PieceEntity Piece, int Copies)> PiecesOf(PatternDocument doc, string fabric, PlanItem item)
    {
        var (book, blank) = (doc.ForMarkers, new Marker(1000, [], new Dictionary<int, int>(), []) { Fabric = fabric });
        var model = book.Models.First(m => m.Number == item.Model);
        return model.Doc.PiecesOnTable.Where(p => Cutting.CutsInSize(model.Doc, p.Id, item.Size, model.Variant)).Select(p => (model, p, MarkerGeometry.CopiesOf(doc, blank, model.IdOf(p.Id)))).Where(x => x.Item3 > 0);
    }

    /// <summary>Lo que gasta de largo una prenda, estimado: lo que ocupan sus piezas, con lo que encoja la tela, entre el ancho y el aprovechamiento.</summary>
    public static double GarmentLength(PatternDocument doc, OrderFabric fabric, PlanItem item)
    {
        var efficiency = doc.Model.FabricNamed(fabric.Name)?.EfficiencyPct ?? Costing.AssumedEfficiencyPct;
        var o = doc.MarkerOf(fabric.Name).Options;
        var sheets = o.PerPlacement == 2 && o.Spread is FabricSpread.FaceToFace or FabricSpread.Tubular ? 2 : 1;
        return PiecesOf(doc, fabric.Name, item).Sum(x => x.Copies * Costing.CutArea(x.Model.Doc, x.Piece, item.Size)) * o.Growth.Length * o.Growth.Width / (fabric.WidthMm * sheets * efficiency / 100);
    }

    /// <summary>Hojas que se tienden cada vez que se corta: dos con la tela enfrentada.</summary>
    private static int PliesEach(PatternDocument doc, string fabric) => MarkerGeometry.PliesPerLay(doc.MarkerOf(fabric).Options);

    /// <summary>Hojas de tela que se cortan de esa marcada, entre todos los colores.</summary>
    public static int PliesOf(PatternDocument doc, FabricPlan plan, PlannedMarker m) => m.Repeats * PliesEach(doc, plan.Fabric.Name);

    /// <summary>En cuántos tendidos, si no caben todas las hojas en uno.</summary>
    public static int LaysOf(PatternDocument doc, FabricPlan plan, PlannedMarker m) => plan.Fabric.MaxPlies is { } most ? (PliesOf(doc, plan, m) + most - 1) / most : 1;

    /// <summary>Largo de una marcada del reparto: el de verdad si ya está hecha; si no, el estimado.</summary>
    public static (double Mm, bool Real) LengthOf(PatternDocument doc, FabricPlan plan, PlannedMarker m)
    {
        if (doc.MarkersOf(plan.Fabric.Name).FirstOrDefault(x => x.FabricWidthMm == plan.Fabric.WidthMm && Same(doc, plan, m, x)) is { } made && made.Placements.Count > 0 && MarkerGeometry.Unplaced(doc, made).Count == 0)
            return (MarkerGeometry.Length(doc, made), true);
        return (plan.Items.Select((i, k) => m.Garments[k] == 0 ? 0 : m.Garments[k] * GarmentLength(doc, plan.Fabric, i)).Sum(), false);
    }

    /// <summary>¿Lleva esa marcada justo las prendas de la del reparto?</summary>
    private static bool Same(PatternDocument doc, FabricPlan plan, PlannedMarker m, Marker made) =>
        doc.ForMarkers.Models.All(x => Enumerable.Range(0, x.Doc.CutSizes.Count).All(k => made.QuantityOf(x.Number, k) == Garments(plan, m, x.Number, k)));

    private static int Garments(FabricPlan plan, PlannedMarker m, int model, int size)
    {
        for (var i = 0; i < plan.Items.Count; i++) if (plan.Items[i] == new PlanItem(model, size)) return m.Garments[i];
        return 0;
    }

    /// <summary>¿Son ya así las marcadas del proyecto?</summary>
    public static bool IsDone(PatternDocument doc, FabricPlan plan)
    {
        var made = doc.MarkersOf(plan.Fabric.Name).Where(m => m.Times.Count > 0).ToList();
        if (made.Count != plan.Markers.Count) return false;
        foreach (var m in plan.Markers)
            if (made.FindIndex(x => x.FabricWidthMm == plan.Fabric.WidthMm && x.Options.MaxPlies == plan.Fabric.MaxPlies && x.Options.MaxSpreadMm == plan.Fabric.MaxSpreadMm && Same(doc, plan, m, x) && ProductionOrder.Same(x.Times, TimesOf(plan, m))) is >= 0 and var at) made.RemoveAt(at);
            else return false;
        return true;
    }

    private static Dictionary<string, int> TimesOf(FabricPlan plan, PlannedMarker m) =>
        plan.Colors.Select((c, k) => (c, m.Times[k])).Where(t => t.Item2 > 0).ToDictionary(t => t.c, t => t.Item2);

    /// <summary>
    /// Las marcadas del proyecto con esos repartos: una por cada marcada, con sus prendas, sus capas y el ancho y los límites de la orden. Una que ya llevaba
    /// las mismas prendas se queda como estaba, con todo colocado; las que sobran se quitan. Se hace con <c>SetGuestsCommand</c>.
    /// </summary>
    public static MarkerSet Applied(PatternDocument doc, IReadOnlyList<FabricPlan> plans)
    {
        var now = new List<Marker>();
        foreach (var plan in plans)
        {
            var left = doc.MarkersOf(plan.Fabric.Name).ToList();
            var first = left[0];
            // Primero las que ya estaban igual; las demás aprovechan lo que valga de las que quedan.
            var from = plan.Markers.Select(m => left.FindIndex(x => Same(doc, plan, m, x)) is >= 0 and var at ? Take(at) : null).ToArray();
            Marker Take(int at)
            {
                var x = left[at];
                left.RemoveAt(at);
                return x;
            }
            for (var k = 0; k < plan.Markers.Count; k++)
            {
                var m = plan.Markers[k];
                var old = from[k] ?? (left.Count > 0 ? Take(0) : first with { Placements = [], Flaws = [], Guides = [], Splits = new Dictionary<MarkerInstance, PiecePart>() });
                foreach (var x in doc.ForMarkers.Models) old = old.WithQuantities(x.Number, [.. Enumerable.Range(0, x.Doc.CutSizes.Count).Select(s => Garments(plan, m, x.Number, s))]);
                old = old with
                {
                    Number = k + 1, Times = TimesOf(plan, m), FabricWidthMm = plan.Fabric.WidthMm, PieceCopies = new Dictionary<int, int>(),
                    Settings = old.Options with { MaxPlies = plan.Fabric.MaxPlies, MaxSpreadMm = plan.Fabric.MaxSpreadMm },
                };
                var needed = MarkerGeometry.RequiredInstances(doc, old).ToHashSet();
                now.Add(old with { Placements = [.. old.Placements.Where(p => needed.Contains(p.Instance))] });
            }
        }
        // De un tejido que ya no se corta en la orden no quedan marcadas del reparto anterior.
        now.AddRange(doc.Markers.Where(m => plans.All(p => p.Fabric.Name != m.Fabric) && m.Times.Count == 0 && m.Number == 1));
        return doc.MarkerState with { All = now, Shown = now.Count > 0 ? now[0].Key : doc.MarkerState.Shown };
    }

    /// <summary>Lo que no cuadra entre las marcadas de un tejido y la orden, para avisar.</summary>
    internal static IEnumerable<string> Problems(PatternDocument doc, ProductionOrder order, string fabric)
    {
        var plan = Current(doc, order, fabric);
        var names = doc.ForMarkers.Models.ToDictionary(m => m.Number, m => (m.Name, m.Doc.CutSizes.Names));
        string Sizes(Func<int, int, int> of)
        {
            var some = Enumerable.Range(0, plan.Items.Count).Where(i => Enumerable.Range(0, plan.Colors.Count).Any(c => of(c, i) > 0))
                .Select(i => names[plan.Items[i].Model].Names[plan.Items[i].Size] + (names.Count > 1 ? $" de {names[plan.Items[i].Model].Name}" : "")).ToArray();
            return string.Join(", ", some);
        }
        var where = plan.Markers.Count == 1 ? $"la marcada de {fabric}" : $"las {plan.Markers.Count} marcadas de {fabric}";
        if (plan.Missing > 0) yield return $"Con {where} {(plan.Missing == 1 ? "falta 1 prenda" : $"faltan {plan.Missing} prendas")} de la orden: talla {Sizes((c, i) => plan.WantedOf(c, i) - plan.MadeOf(c, i))}.";
        // Las de más que se aceptan al repartir no se avisan.
        if (plan.Extra > 0 && Enumerable.Range(0, plan.Colors.Count).Any(c => Enumerable.Range(0, plan.Items.Count).Any(i => plan.MadeOf(c, i) > plan.WantedOf(c, i) * (1 + order.ExtraPct / 100) + 1e-9)))
            yield return $"Con {where} {(plan.Extra == 1 ? "sale 1 prenda" : $"salen {plan.Extra} prendas")} de más: talla {Sizes((c, i) => plan.MadeOf(c, i) - plan.WantedOf(c, i))}.";
    }
}
