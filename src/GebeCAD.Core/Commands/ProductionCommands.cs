using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia el modelo entero (tejidos, cortes, costuras por talla). Lo que apunta a piezas borradas se quita.</summary>
public sealed class SetModelCommand(GarmentModel model) : ICommand
{
    private GarmentModel? before;
    private (IReadOnlyList<GebeCAD.Core.Markers.Marker> All, string? Shown) markers;

    public string Description => "Modelo";

    public void Do(PatternDocument doc)
    {
        var clean = Cutting.Pruned(doc, model);
        if (clean.Validate(doc) is { } error) throw new ArgumentException(error);
        (before, markers) = (doc.Model, doc.MarkerState);
        var names = Costing.FabricsOf(doc).Select(f => f.Name).ToArray();
        doc.SetModel(clean);
        doc.MoveMarkers(names, before.Fabrics.Count > 0);
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetModel(before!);
        doc.MarkerState = markers;
    }
}

/// <summary>Pone, cambia o quita (null) la orden de producción.</summary>
public sealed class SetOrderCommand(ProductionOrder? order) : ICommand
{
    private ProductionOrder? before;
    private (IReadOnlyList<GebeCAD.Core.Markers.Marker> All, string? Shown) markers;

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

/// <summary>Lleva la orden a la marcada: ancho, cantidad por talla y piezas por prenda del tejido de la orden.</summary>
public sealed class OrderToMarkerCommand : ICommand
{
    private (IReadOnlyList<GebeCAD.Core.Markers.Marker> All, string? Shown) before;

    public string Description => "Orden a la marcada";

    public void Do(PatternDocument doc)
    {
        if (doc.Order is not { } order) throw new ArgumentException("Primero rellena la orden de producción.");
        var marker = Cutting.ToMarker(doc, order);
        if (marker.Validate() is { } error) throw new ArgumentException(error);
        before = doc.MarkerState;
        doc.SetMarker(marker);
    }

    public void Undo(PatternDocument doc) => doc.MarkerState = before;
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
