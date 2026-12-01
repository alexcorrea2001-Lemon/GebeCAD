using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

public sealed class DeleteLineCommand(int lineId) : ICommand
{
    private LineEntity? line;

    public string Description => "Borrar línea";

    public void Do(PatternDocument doc)
    {
        line = doc.FindLine(lineId) ?? throw new ArgumentException($"La línea {lineId} no existe.");
        doc.RemoveLine(lineId);
    }

    public void Undo(PatternDocument doc) => doc.InsertLine(line!);
}
