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
/// Cambia la tabla de tallas y ajusta las reglas de todos los puntos (y piquetes). Las tallas que siguen estando no cambian de
/// forma: una intermedia nueva parte el salto y una que se quita junta los suyos; por los extremos se repite el último salto.
/// Con <paramref name="keepShapes"/>, si la base pasa a ser otra talla, se dibuja esa talla como estaba; si no, el dibujo de
/// ahora pasa a llamarse así.
/// </summary>
public sealed class SetSizeTableCommand(IReadOnlyList<string> names, int baseIndex, bool keepShapes = false) : ICommand
{
    private SizeTable? before;
    private (int Id, Vec2 Position, IReadOnlyList<Vec2>? Grade)[] pointsBefore = [];
    private PieceEntity[] piecesBefore = [];
    private IReadOnlyList<GradeRule> rulesBefore = [];
    private IReadOnlyList<Alteration> alterationsBefore = [];
    private IReadOnlyList<SpecialSize> specialBefore = [];
    private GebeCAD.Core.Markers.MarkerSet markersBefore;
    private GebeCAD.Core.Production.ProductionOrder? orderBefore;
    private IReadOnlyList<GebeCAD.Core.Production.GarmentMeasure> measuresBefore = [];

    public string Description => "Tabla de tallas";

    public void Do(PatternDocument doc)
    {
        var table = new SizeTable(names, baseIndex);
        var old = doc.Sizes;
        before = old;
        pointsBefore = doc.Points.Select(p => (p.Id, p.Position, p.Grade)).ToArray();
        piecesBefore = doc.Pieces.ToArray();
        var newBase = keepShapes ? IndexOf(old, table.BaseName) : -1;
        if (newBase >= 0 && newBase != old.BaseIndex)
        {
            var sized = doc.ForSize(newBase);
            var notches = piecesBefore.Where(p => p.Notches.Any(n => n.Grade is not null) || p.Drills.Any(x => x.Grade is not null))
                .Select(p => p.WithNotches(sized.PieceOf(p.Id).Notches).WithDrills(sized.PieceOf(p.Id).Drills)).ToArray();
            foreach (var (id, position) in doc.Points.Select(p => (p.Id, doc.GradedPosition(p, newBase))).ToArray()) doc.PointOf(id).Position = position;
            foreach (var p in notches) doc.ReplacePiece(p);
        }
        foreach (var p in doc.Points)
            if (p.Grade is { } g) p.Grade = table.StepCount == 0 ? null : Remap(g, old, table);
        foreach (var piece in doc.Pieces.Where(p => p.Notches.Any(n => n.Grade is not null)).ToArray())
            doc.ReplacePiece(piece.WithNotches([.. piece.Notches.Select(n => n.Grade is not { } g ? n : n with
            {
                Grade = table.StepCount == 0 ? null : g with { Steps = [.. Remap([.. g.Steps.Select(x => new Vec2(x, 0))], old, table).Select(v => v.X)] },
            })]));
        foreach (var piece in doc.Pieces.Where(p => p.Drills.Any(x => x.Grade is not null)).ToArray())
            doc.ReplacePiece(piece.WithDrills([.. piece.Drills.Select(x => x.Grade is not { } g ? x : x with { Grade = table.StepCount == 0 ? null : Remap(g, old, table) })]));
        // Las reglas de la biblioteca se ajustan igual que los puntos.
        rulesBefore = doc.GradeRules;
        doc.SetGradeRules(doc.GradeRules.Select(r => r with { Steps = Remap(r.Steps, old, table) }).ToArray());
        (alterationsBefore, specialBefore, markersBefore, orderBefore) = (doc.Alterations, doc.SpecialSizes, doc.MarkerState, doc.Order);
        var cut = doc.CutSizes.Names;
        // Una talla que cambia de nombre sin moverse de su sitio sigue siendo la misma; las especiales de una que se quita se van con ella.
        string Now(string name) => IndexOf(table, name) >= 0 || IndexOf(old, name) is not (>= 0 and var i) || i >= table.Count || IndexOf(old, table.Names[i]) >= 0 ? name : table.Names[i];
        doc.Sizes = table;
        doc.SetSpecial([.. doc.Alterations.Select(a => a with { Measures = a.Measures.Where(m => IndexOf(table, Now(m.Key)) >= 0).ToDictionary(m => Now(m.Key), m => m.Value) })],
            [.. doc.SpecialSizes.Select(s => s with { Size = Now(s.Size) }).Where(s => IndexOf(table, s.Size) >= 0 && IndexOf(table, s.Name) < 0)]);
        SetSpecialSizesCommand.Follow(doc, cut, Now);
        measuresBefore = doc.Measures;
        var left = doc.CutSizes;
        doc.SetMeasures([.. doc.Measures.Select(m => m with { Wanted = m.Wanted.Where(w => IndexOf(left, Now(w.Key)) >= 0).ToDictionary(w => Now(w.Key), w => w.Value) })]);
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetGradeRules(rulesBefore);
        doc.Sizes = before!;
        doc.SetSpecial(alterationsBefore, specialBefore);
        doc.MarkerState = markersBefore;
        doc.SetOrder(orderBefore);
        doc.SetMeasures(measuresBefore);
        foreach (var piece in piecesBefore) if (doc.FindPiece(piece.Id) is { } now && !ReferenceEquals(now, piece)) doc.ReplacePiece(piece);
        foreach (var (id, position, grade) in pointsBefore)
            if (doc.FindPoint(id) is { } p) (p.Position, p.Grade) = (position, grade);
    }

    private static int IndexOf(SizeTable table, string name) => table.Names.ToList().FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

    private static Vec2[] Remap(IReadOnlyList<Vec2> steps, SizeTable old, SizeTable table)
    {
        var known = table.Names.Select((n, i) => (New: i, Old: IndexOf(old, n))).Where(x => x.Old >= 0).ToArray();
        // Con otros nombres (o en otro orden) no se sabe qué talla es cuál: se conservan los saltos por su sitio.
        if (steps.Count != old.StepCount || known.Length < 2 || known.Zip(known.Skip(1)).Any(p => p.Second.Old <= p.First.Old))
            return [.. Enumerable.Range(0, table.StepCount).Select(i => i < steps.Count ? steps[i] : steps.Count > 0 ? steps[^1] : Vec2.Zero)];
        var (first, last) = (known[0], known[^1]);
        var result = new Vec2[table.StepCount];
        for (var i = 0; i < first.New; i++) result[i] = steps[first.Old];
        for (var i = last.New; i < result.Length; i++) result[i] = steps[last.Old - 1];
        foreach (var (a, b) in known.Zip(known.Skip(1)))
        {
            var total = Vec2.Zero;
            for (var i = a.Old; i < b.Old; i++) total += steps[i];
            if (b.New == a.New + 1)
            {
                result[a.New] = total;
                continue;
            }
            // Tallas nuevas en medio: cada una se lleva la parte que le toca por su número (38 → 39 → 40, la mitad).
            var numbers = Enumerable.Range(a.New, b.New - a.New + 1)
                .Select(i => double.TryParse(table.Names[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray();
            var byNumber = numbers.All(double.IsFinite) && numbers.Zip(numbers.Skip(1)).All(p => p.Second > p.First);
            for (var i = a.New; i < b.New; i++)
                result[i] = total * (byNumber ? (numbers[i - a.New + 1] - numbers[i - a.New]) / (numbers[^1] - numbers[0]) : 1.0 / (b.New - a.New));
        }
        return result;
    }
}

/// <summary>Cuánto se mueve un taladro en cada salto de talla (0.46); null, nada.</summary>
public sealed class GradeDrillCommand(int pieceId, int index, IReadOnlyList<Vec2>? steps) : PieceEditCommand(pieceId)
{
    public override string Description => "Escalar taladro";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (index < 0 || index >= piece.Drills.Count) throw new ArgumentException("Ese taladro ya no existe.");
        if (PointEntity.ValidateGrade(steps, doc.Sizes) is { } error) throw new ArgumentException(error);
        return piece.WithDrills([.. piece.Drills.Select((d, i) => i == index ? d with { Grade = steps?.ToArray() } : d)]);
    }
}

/// <summary>Cómo se mueve un piquete por su línea en las otras tallas (0.36).</summary>
public sealed class GradeNotchCommand(int pieceId, int index, NotchGrade? grade) : PieceEditCommand(pieceId)
{
    public override string Description => "Escalar piquete";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (index < 0 || index >= piece.Notches.Count) throw new ArgumentException("Ese piquete ya no existe.");
        return piece.WithNotches([.. piece.Notches.Select((n, i) => i == index ? n with { Grade = grade } : n)]);
    }
}

/// <summary>
/// Pone otra tabla de reglas en el proyecto (0.36). Los puntos con número de regla pasan a crecer como dice la tabla; los que
/// llevan una regla que no está en ella se quedan sin crecimiento.
/// </summary>
public sealed class SetRuleTableCommand(IReadOnlyList<GradeRule> rules) : ICommand
{
    private IReadOnlyList<GradeRule> before = [];
    private (int Id, IReadOnlyList<Vec2>? Grade, int Rule)[] points = [];

    public string Description => "Asignar tabla de reglas";

    public void Do(PatternDocument doc)
    {
        foreach (var r in rules) GradeRules.Validate(doc, r);
        before = doc.GradeRules;
        points = doc.PointRules.Where(kv => doc.FindPoint(kv.Key)?.Grade is not null).Select(kv => (kv.Key, doc.PointOf(kv.Key).Grade, kv.Value)).ToArray();
        doc.SetGradeRules(rules);
        foreach (var (id, _, number) in points)
        {
            var rule = rules.FirstOrDefault(r => r.Number == number);
            doc.PointOf(id).Grade = rule?.Steps.Select(doc.GradeAxisOf(id).Linear).ToArray() ?? new Vec2[doc.Sizes.StepCount];
            if (rule is null) doc.SetPointRule(id, null);
        }
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetGradeRules(before);
        foreach (var (id, grade, rule) in points)
        {
            doc.PointOf(id).Grade = grade;
            doc.SetPointRule(id, rule);
        }
    }
}
