using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Pone (o quita, con null) la regla de escalado de un punto.</summary>
public sealed class SetGradeCommand(int pointId, IReadOnlyList<Vec2>? steps) : ICommand
{
    private readonly Vec2[]? newSteps = steps?.ToArray();
    private IReadOnlyList<Vec2>? before;
    private int? ruleBefore;

    public string Description => "Regla de escalado";

    public void Do(PatternDocument doc)
    {
        var point = doc.PointOf(pointId);
        if (PointEntity.ValidateGrade(newSteps, doc.Sizes) is { } error) throw new ArgumentException(error);
        before = point.Grade;
        ruleBefore = doc.PointRules.TryGetValue(pointId, out var r) ? r : null;
        point.Grade = newSteps;
        // Sin escalado ya no lleva regla; con escalado retocado sigue enlazado (con tallas alteradas).
        if (newSteps is null) doc.SetPointRule(pointId, null);
    }

    public void Undo(PatternDocument doc)
    {
        doc.PointOf(pointId).Grade = before;
        doc.SetPointRule(pointId, ruleBefore);
    }
}

/// <summary>Pone (o quita, con null) la misma regla de escalado en varios puntos a la vez. Se deshace de una vez.</summary>
public sealed class SetGradesCommand(IReadOnlyList<int> pointIds, IReadOnlyList<Vec2>? steps) : ICommand
{
    private readonly int[] ids = pointIds.Distinct().ToArray();
    private readonly Vec2[]? newSteps = steps?.ToArray();
    private IReadOnlyList<Vec2>?[] before = [];
    private int?[] rulesBefore = [];

    public string Description => ids.Length == 1 ? "Regla de escalado" : $"Regla de escalado ({ids.Length} puntos)";

    public void Do(PatternDocument doc)
    {
        if (ids.Length == 0) throw new ArgumentException("Elige al menos un punto.");
        if (PointEntity.ValidateGrade(newSteps, doc.Sizes) is { } error) throw new ArgumentException(error);
        var points = ids.Select(doc.PointOf).ToArray();
        before = points.Select(p => p.Grade).ToArray();
        rulesBefore = ids.Select(id => doc.PointRules.TryGetValue(id, out var r) ? r : (int?)null).ToArray();
        foreach (var p in points) p.Grade = newSteps;
        if (newSteps is null) foreach (var id in ids) doc.SetPointRule(id, null);
    }

    public void Undo(PatternDocument doc)
    {
        for (var i = 0; i < ids.Length; i++)
        {
            doc.PointOf(ids[i]).Grade = before[i];
            doc.SetPointRule(ids[i], rulesBefore[i]);
        }
    }
}

/// <summary>Copia la regla de escalado de un punto a otro, pudiendo invertir X o Y.</summary>
public sealed class CopyGradeCommand(int fromPointId, int toPointId, bool flipX, bool flipY) : ICommand
{
    private IReadOnlyList<Vec2>? before;

    public string Description => "Copiar escalado";

    public void Do(PatternDocument doc)
    {
        if (fromPointId == toPointId) throw new ArgumentException("Elige un punto distinto al de origen.");
        var source = doc.PointOf(fromPointId).Grade ?? throw new ArgumentException("El punto de origen no tiene regla de escalado.");
        var target = doc.PointOf(toPointId);
        before = target.Grade;
        target.Grade = source.Select(s => new Vec2(flipX ? -s.X : s.X, flipY ? -s.Y : s.Y)).ToArray();
    }

    public void Undo(PatternDocument doc) => doc.PointOf(toPointId).Grade = before;
}

/// <summary>
/// Cambia la tabla de tallas. Ajusta las reglas de todos los puntos: conserva los saltos que ya
/// tenían y, si hay más saltos, repite el último incremento.
/// </summary>
public sealed class SetSizeTableCommand(IReadOnlyList<string> names, int baseIndex) : ICommand
{
    private SizeTable? before;
    private Dictionary<int, IReadOnlyList<Vec2>?> gradesBefore = [];
    private IReadOnlyList<GradeRule> rulesBefore = [];

    public string Description => "Tabla de tallas";

    public void Do(PatternDocument doc)
    {
        var table = new SizeTable(names, baseIndex);
        before = doc.Sizes;
        gradesBefore = doc.Points.ToDictionary(p => p.Id, p => p.Grade);
        foreach (var p in doc.Points)
        {
            if (p.Grade is not { } g) continue;
            p.Grade = table.StepCount == 0 ? null
                : Enumerable.Range(0, table.StepCount).Select(i => i < g.Count ? g[i] : g.Count > 0 ? g[^1] : Vec2.Zero).ToArray();
        }
        // Las reglas de la biblioteca se ajustan igual que los puntos.
        rulesBefore = doc.GradeRules;
        doc.SetGradeRules(doc.GradeRules.Select(r => r with
        {
            Steps = Enumerable.Range(0, table.StepCount).Select(i => i < r.Steps.Count ? r.Steps[i] : r.Steps.Count > 0 ? r.Steps[^1] : Vec2.Zero).ToArray(),
        }).ToArray());
        doc.Sizes = table;
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetGradeRules(rulesBefore);
        doc.Sizes = before!;
        foreach (var (id, grade) in gradesBefore)
            if (doc.FindPoint(id) is { } p) p.Grade = grade;
    }
}
