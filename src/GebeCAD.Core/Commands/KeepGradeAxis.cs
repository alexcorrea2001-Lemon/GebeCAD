using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Envuelve un comando (0.54): si gira una línea de hilo de más, los puntos que escalan con ella crecen hacia donde va ahora, con los mismos números. Si
/// gira la pieza entera, sus reglas ya han girado con ella y no hay nada que hacer.
/// </summary>
public sealed class KeepGradeAxis(ICommand inner) : ICommand
{
    private readonly List<(int Id, IReadOnlyList<Vec2>? Grade)> before = [];

    public string Description => inner.Description;

    public void Do(PatternDocument doc)
    {
        var was = doc.Points.Where(p => p.Grade is not null && doc.GradeLineOf(p.Id) is not null).Select(p => (p.Id, p.Grade, Line: doc.GradeLineOf(p.Id)!.Id, Angle: doc.DirectionOf(doc.GradeLineOf(p.Id)!))).ToArray();
        inner.Do(doc);
        before.Clear();
        foreach (var w in was)
        {
            if (doc.FindPoint(w.Id) is not { Grade: { } now } p || doc.GradeLineOf(w.Id) is not { } line || line.Id != w.Line || !now.SequenceEqual(w.Grade!)) continue;
            var turn = doc.DirectionOf(line) - w.Angle;
            if (Math.Abs(Math.IEEERemainder(turn, 2 * Math.PI)) < 1e-9) continue;
            before.Add((w.Id, p.Grade));
            var map = Affine2.Rotation(Vec2.Zero, turn);
            p.Grade = [.. now.Select(map.Linear)];
        }
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, grade) in before)
            if (doc.FindPoint(id) is { } p) p.Grade = grade;
        inner.Undo(doc);
    }
}
