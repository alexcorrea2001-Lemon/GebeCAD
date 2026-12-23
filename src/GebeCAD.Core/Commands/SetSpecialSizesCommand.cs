using GebeCAD.Core.Construction;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Cambia los arreglos y las tallas especiales (0.45). Las marcadas y la orden van detrás: cada cosa sigue siendo de su talla, también si cambia de nombre
/// (<paramref name="renamed"/>, del viejo al nuevo).
/// </summary>
public sealed class SetSpecialSizesCommand(IReadOnlyList<Alteration> alterations, IReadOnlyList<SpecialSize> sizes, IReadOnlyDictionary<string, string>? renamed = null, string description = "Largos y arreglos") : ICommand
{
    private IReadOnlyList<Alteration> alterationsBefore = [];
    private IReadOnlyList<SpecialSize> sizesBefore = [];
    private (IReadOnlyList<Marker> All, string? Shown) markersBefore;
    private ProductionOrder? orderBefore;
    private IReadOnlyList<GarmentMeasure> measuresBefore = [];

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        // Los puntos que ya no están no estorban; los arreglos a cero no se guardan.
        var clean = alterations.Select(a => a with { Points = a.Points.Where(p => doc.FindPoint(p.Key) is not null).ToDictionary(p => p.Key, p => p.Value) }).ToArray();
        var made = sizes.Select(s => s with { Name = s.Name.Trim(), Amounts = s.Amounts.Where(a => a.Value != 0).ToDictionary(a => a.Key, a => a.Value) }).ToArray();
        if (SpecialSizes.Validate(doc, clean, made) is { } error) throw new ArgumentException(error);
        (alterationsBefore, sizesBefore, markersBefore, orderBefore) = (doc.Alterations, doc.SpecialSizes, doc.MarkerState, doc.Order);
        var old = doc.CutSizes.Names;
        doc.SetSpecial(clean, made);
        measuresBefore = doc.Measures;
        var names = doc.CutSizes.Names;
        string Now(string n) => renamed is not null && renamed.TryGetValue(n, out var now) ? now : n;
        doc.SetMeasures([.. doc.Measures.Select(m => m with { Wanted = m.Wanted.Where(w => names.Contains(Now(w.Key), StringComparer.OrdinalIgnoreCase)).ToDictionary(w => Now(w.Key), w => w.Value) })]);
        Follow(doc, old, n => renamed is not null && renamed.TryGetValue(n, out var now) ? now : n);
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetSpecial(alterationsBefore, sizesBefore);
        doc.MarkerState = markersBefore;
        doc.SetOrder(orderBefore);
        doc.SetMeasures(measuresBefore);
    }

    /// <summary>La orden y las marcadas, a la lista de tallas nueva.</summary>
    internal static void Follow(PatternDocument doc, IReadOnlyList<string> old, Func<string, string> nameNow)
    {
        var now = doc.CutSizes;
        if (old.SequenceEqual(now.Names)) return;
        var to = old.Select(n => GarmentModel.IndexOf(now, nameNow(n))).ToArray();
        doc.MoveMarkerSizes(i => i < to.Length ? to[i] : -1, now.Count);
        if (doc.Order is not { } order) return;
        var quantities = new Dictionary<string, int>();
        foreach (var (name, q) in order.Quantities)
            if (GarmentModel.IndexOf(now, nameNow(name)) is >= 0 and var k) quantities[now.Names[k]] = quantities.GetValueOrDefault(now.Names[k]) + q;
        doc.SetOrder(order with { Quantities = quantities });
    }
}
