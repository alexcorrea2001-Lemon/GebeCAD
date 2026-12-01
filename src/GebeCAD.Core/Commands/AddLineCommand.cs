using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

public sealed class AddLineCommand(int startPointId, int endPointId) : ICommand
{
    public int CreatedId { get; private set; }

    public string Description => "Añadir línea";

    public void Do(PatternDocument doc)
    {
        if (startPointId == endPointId) throw new ArgumentException("Una línea necesita dos puntos distintos.");
        doc.PointOf(startPointId);
        doc.PointOf(endPointId);
        if (doc.Lines.Any(l => l.Connects(startPointId, endPointId)))
            throw new ArgumentException("Ya existe una línea entre esos dos puntos.");
        if (CreatedId == 0) CreatedId = doc.AllocateId();
        doc.InsertLine(new LineEntity(CreatedId, startPointId, endPointId));
    }

    public void Undo(PatternDocument doc) => doc.RemoveLine(CreatedId);
}
