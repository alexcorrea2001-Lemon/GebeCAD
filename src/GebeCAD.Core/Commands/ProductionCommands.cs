using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia el modelo entero (tejidos, cortes, costuras por talla). Lo que apunta a piezas borradas se quita.</summary>
public sealed class SetModelCommand(GarmentModel model) : ICommand
{
    private GarmentModel? before;

    public string Description => "Modelo";

    public void Do(PatternDocument doc)
    {
        var clean = Cutting.Pruned(doc, model);
        if (clean.Validate(doc) is { } error) throw new ArgumentException(error);
        before = doc.Model;
        doc.SetModel(clean);
    }

    public void Undo(PatternDocument doc) => doc.SetModel(before!);
}

/// <summary>Pone, cambia o quita (null) la orden de producción.</summary>
public sealed class SetOrderCommand(ProductionOrder? order) : ICommand
{
    private ProductionOrder? before;

    public string Description => order is null ? "Quitar orden" : "Orden de producción";

    public void Do(PatternDocument doc)
    {
        var clean = order is null ? null : Cutting.Pruned(doc, order);
        if (clean?.Validate(doc) is { } error) throw new ArgumentException(error);
        before = doc.Order;
        doc.SetOrder(clean);
    }

    public void Undo(PatternDocument doc) => doc.SetOrder(before);
}

/// <summary>Lleva la orden a la marcada: ancho, cantidad por talla y piezas por prenda del tejido de la orden.</summary>
public sealed class OrderToMarkerCommand : ICommand
{
    private GebeCAD.Core.Markers.Marker? before;

    public string Description => "Orden a la marcada";

    public void Do(PatternDocument doc)
    {
        if (doc.Order is not { } order) throw new ArgumentException("Primero rellena la orden de producción.");
        var marker = Cutting.ToMarker(doc, order);
        if (marker.Validate() is { } error) throw new ArgumentException(error);
        before = doc.Marker;
        doc.SetMarker(marker);
    }

    public void Undo(PatternDocument doc) => doc.SetMarker(before!);
}
