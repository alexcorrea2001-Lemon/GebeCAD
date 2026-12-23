using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia los grupos de piezas (0.48).</summary>
public sealed class SetGroupsCommand(string description, IReadOnlyList<PieceGroup> groups) : ICommand
{
    private IReadOnlyList<PieceGroup>? before;

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        before = doc.AllGroups;
        doc.SetGroups(groups);
    }

    public void Undo(PatternDocument doc) => doc.SetGroups(before!);
}

/// <summary>Guarda (o, con null, olvida) cómo están unas piezas para compararlas después (0.48).</summary>
public sealed class SetSnapshotsCommand(string description, IReadOnlyDictionary<int, PieceSnapshot?> snapshots) : ICommand
{
    private Dictionary<int, PieceSnapshot?>? before;

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        before = snapshots.Keys.ToDictionary(id => id, doc.SnapshotOf);
        foreach (var (id, s) in snapshots) doc.SetSnapshot(id, s);
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, s) in before!) doc.SetSnapshot(id, s);
    }
}
