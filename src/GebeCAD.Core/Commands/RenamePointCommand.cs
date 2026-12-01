using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

public sealed class RenamePointCommand(int pointId, string name) : ICommand
{
    public const int MaxNameLength = 200;
    private string? before;

    public string Description => "Renombrar punto";

    public void Do(PatternDocument doc)
    {
        var point = doc.PointOf(pointId);
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("El nombre del punto no puede estar vacío.");
        if (name.Trim().Length > MaxNameLength) throw new ArgumentException("El nombre del punto es demasiado largo.");
        before = point.Name;
        point.Name = name.Trim();
    }

    public void Undo(PatternDocument doc) => doc.PointOf(pointId).Name = before!;
}
