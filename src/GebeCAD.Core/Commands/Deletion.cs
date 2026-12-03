using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Borrar varias cosas a la vez (por ejemplo, lo elegido con un rectángulo), en un solo paso de deshacer.</summary>
public static class Deletion
{
    public static ICommand Of(PatternDocument doc, IReadOnlyCollection<int> lineIds, IReadOnlyCollection<int> pointIds)
    {
        if (lineIds.Count == 0 && pointIds.Count == 0) throw new ArgumentException("No hay nada elegido para borrar.");
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var id in lineIds.Distinct())
            steps.Add(d => d.FindLine(id) is null ? Nothing() : new DeleteLineCommand(id));
        foreach (var id in pointIds.Distinct())
            steps.Add(d => d.FindPoint(id) is null ? Nothing() : new DeletePointCommand(id));
        var count = lineIds.Count + pointIds.Count;
        return new SequenceCommand(count == 1 ? "Borrar" : $"Borrar {count} elementos", steps.ToArray());
    }

    private static ICommand Nothing() => new ApplyEditCommand("", _ => new EditBatch());
}
