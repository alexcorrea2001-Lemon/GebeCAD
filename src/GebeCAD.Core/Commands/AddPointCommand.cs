using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

public sealed class AddPointCommand(Vec2 position, string? name = null) : ICommand
{
    public int CreatedId { get; private set; }

    public string Description => "Añadir punto";

    public void Do(PatternDocument doc)
    {
        if (!position.IsWithinLimits) throw new ArgumentException("Las coordenadas del punto no son válidas o están demasiado lejos.");
        if (CreatedId == 0) CreatedId = doc.AllocateId();
        doc.InsertPoint(new PointEntity(CreatedId, name ?? $"P{CreatedId}", position));
    }

    public void Undo(PatternDocument doc) => doc.RemovePoint(CreatedId);
}
