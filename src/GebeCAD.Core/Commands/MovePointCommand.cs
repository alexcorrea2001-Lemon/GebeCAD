using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

public sealed class MovePointCommand(int pointId, Vec2 delta) : ICommand
{
    private Vec2 original;

    public string Description => "Mover punto";

    public void Do(PatternDocument doc)
    {
        var p = doc.PointOf(pointId);
        var target = p.Position + delta;
        if (!target.IsWithinLimits) throw new ArgumentException("El desplazamiento no es válido o lleva el punto demasiado lejos.");
        original = p.Position;
        doc.SetPosition(pointId, target);
    }

    public void Undo(PatternDocument doc) => doc.SetPosition(pointId, original);
}
