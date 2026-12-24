using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia el modelo entero (tejidos, cortes, costuras por talla). Lo que apunta a piezas borradas se quita.</summary>
public sealed class SetModelCommand(GarmentModel model) : ICommand
{
    private GarmentModel? before;
    private GebeCAD.Core.Markers.MarkerSet markers;
    private ProductionOrder? order;

    public string Description => "Modelo";

    public void Do(PatternDocument doc)
    {
        var clean = Cutting.Pruned(doc, Renamed(doc.Model, model));
        if (clean.Validate(doc) is { } error) throw new ArgumentException(error);
        (before, markers, order) = (doc.Model, doc.MarkerState, doc.Order);
        var names = Costing.FabricsOf(doc).Select(f => f.Name).ToArray();
        doc.SetModel(clean);
        doc.MoveMarkers(names, before.Fabrics.Count > 0);
        if (before.Variants.SequenceEqual(clean.Variants)) return;
        doc.MarkerState = GebeCAD.Core.Markers.MarkerModels.AfterVariants(doc);
        if (order is not null) doc.SetOrder(Cutting.Pruned(doc, order));
    }

    /// <summary>Si un tejido cambia de nombre, las variantes que lo usan van detrás.</summary>
    private static GarmentModel Renamed(GarmentModel old, GarmentModel now)
    {
        if (now.Variants.Count == 0 || old.Fabrics.Count != now.Fabrics.Count) return now;
        var to = old.Fabrics.Zip(now.Fabrics).Where(f => now.FabricNamed(f.First.Name) is null && old.FabricNamed(f.Second.Name) is null).ToDictionary(f => f.First.Name, f => f.Second.Name);
        return to.Count == 0 ? now : now with
        {
            Variants = [.. now.Variants.Select(v => v with { Changes = v.Changes.ToDictionary(c => c.Key, c => c.Value is { } cut && to.TryGetValue(cut.Fabric, out var name) ? cut with { Fabric = name } : c.Value) })],
        };
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetModel(before!);
        doc.MarkerState = markers;
        doc.SetOrder(order);
    }
}

/// <summary>Pone, cambia o quita (null) la orden de producción.</summary>
public sealed class SetOrderCommand(ProductionOrder? order) : ICommand
{
    private ProductionOrder? before;
    private GebeCAD.Core.Markers.MarkerSet markers;

    public string Description => order is null ? "Quitar orden" : "Orden de producción";

    public void Do(PatternDocument doc)
    {
        var clean = order is null ? null : Cutting.Pruned(doc, order);
        if (clean?.Validate(doc) is { } error) throw new ArgumentException(error);
        (before, markers) = (doc.Order, doc.MarkerState);
        var names = Costing.FabricsOf(doc).Select(f => f.Name).ToArray();
        doc.SetOrder(clean);
        doc.MoveMarkers(names, doc.Model.Fabrics.Count > 0);
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetOrder(before);
        doc.MarkerState = markers;
    }
}

/// <summary>Envía piezas al menú (las guarda aparte, fuera de la mesa) o las vuelve a sacar.</summary>
public sealed class StorePiecesCommand(IReadOnlyCollection<int> pieceIds, bool store) : ICommand
{
    private int[]? before;

    public string Description => store ? "Enviar al menú" : "Sacar del menú";

    public void Do(PatternDocument doc)
    {
        var ids = pieceIds.Where(id => doc.FindPiece(id) is not null).ToArray();
        if (ids.Length == 0) throw new ArgumentException(store ? "Elige la pieza que quieres guardar aparte." : "Elige la pieza que quieres sacar.");
        before = [.. doc.StoredPieces];
        var set = doc.StoredPieces.Where(id => doc.FindPiece(id) is not null).ToHashSet();
        foreach (var id in ids)
            if (store) set.Add(id);
            else set.Remove(id);
        doc.SetStored(set);
    }

    public void Undo(PatternDocument doc) => doc.SetStored(before!);
}
