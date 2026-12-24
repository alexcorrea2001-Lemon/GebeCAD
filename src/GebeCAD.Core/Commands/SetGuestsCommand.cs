using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Añade, quita o pone al día los modelos de otros proyectos que van en nuestras marcadas (0.51). Lo calcula <see cref="MarkerModels"/>.</summary>
public sealed class SetGuestsCommand(MarkerSet now, string description) : ICommand
{
    private MarkerSet before;

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        foreach (var m in now.All)
            if (m.Validate() is { } error) throw new ArgumentException(error);
        before = doc.MarkerState;
        doc.MarkerState = now;
    }

    public void Undo(PatternDocument doc) => doc.MarkerState = before;
}
