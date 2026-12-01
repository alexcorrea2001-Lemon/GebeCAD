using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Borra un punto y las líneas que lo usan, como una sola operación.</summary>
public sealed class DeletePointCommand(int pointId) : ICommand
{
    private PointEntity? point;
    private List<LineEntity> removedLines = [];

    public string Description => "Borrar punto";

    public void Do(PatternDocument doc)
    {
        point = doc.PointOf(pointId);
        removedLines = doc.Lines.Where(l => l.Uses(pointId)).ToList();
        foreach (var l in removedLines) doc.RemoveLine(l.Id);
        doc.RemovePoint(pointId);
    }

    public void Undo(PatternDocument doc)
    {
        doc.InsertPoint(point!);
        foreach (var l in removedLines) doc.InsertLine(l);
    }
}
