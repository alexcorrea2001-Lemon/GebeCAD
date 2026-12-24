using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Añade, quita o pone al día los modelos de otros proyectos que van en nuestras marcadas (0.51). Lo calcula <see cref="MarkerModels"/>.</summary>
public sealed class SetGuestsCommand(MarkerSet now, string description) : ICommand
{
    private MarkerSet before;
    private GebeCAD.Core.Production.ProductionOrder? orderBefore;

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        foreach (var m in now.All)
            if (m.Validate() is { } error) throw new ArgumentException(error);
        (before, orderBefore) = (doc.MarkerState, doc.Order);
        doc.MarkerState = now;
        // La orden no pide prendas de un modelo que se ha quitado (0.52): si no, las heredaría otro con su número.
        if (doc.Order is { } order && !before.Guests.SequenceEqual(now.Guests)) doc.SetOrder(GebeCAD.Core.Production.Cutting.Pruned(doc, order));
    }

    public void Undo(PatternDocument doc)
    {
        doc.MarkerState = before;
        doc.SetOrder(orderBefore);
    }
}
