using System.Globalization;
using System.Text;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Guarda una regla con número (nueva o cambiada). Los puntos enlazados a esa regla pasan a la nueva y conservan
/// sus retoques (las tallas alteradas siguen alteradas lo mismo).
/// </summary>
public sealed class SaveGradeRuleCommand(GradeRule rule) : ICommand
{
    private IReadOnlyList<GradeRule>? rulesBefore;
    private readonly Dictionary<int, IReadOnlyList<Vec2>?> gradesBefore = [];

    public string Description => $"Regla {rule.Number}";

    public void Do(PatternDocument doc)
    {
        GradeRules.Validate(doc, rule);
        rulesBefore = doc.GradeRules;
        gradesBefore.Clear();
        if (doc.GradeRules.FirstOrDefault(r => r.Number == rule.Number) is { } old && old.Steps.Count == rule.Steps.Count)
            foreach (var (id, number) in doc.PointRules.ToArray())
            {
                if (number != rule.Number || doc.FindPoint(id) is not { Grade: { } g } p || g.Count != rule.Steps.Count) continue;
                gradesBefore[id] = g;
                var axis = doc.GradeAxisOf(id);
                p.Grade = g.Select((v, i) => v + axis.Linear(rule.Steps[i] - old.Steps[i])).ToArray();
            }
        doc.SetGradeRules([.. doc.GradeRules.Where(r => r.Number != rule.Number), rule with { Steps = rule.Steps.ToArray() }]);
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, g) in gradesBefore) doc.PointOf(id).Grade = g;
        doc.SetGradeRules(rulesBefore!);
    }
}

/// <summary>Borra una regla de la biblioteca. Los puntos se quedan con el escalado que tenían, ya sin enlace.</summary>
public sealed class DeleteGradeRuleCommand(int number) : ICommand
{
    private IReadOnlyList<GradeRule>? before;
    private int[] unlinked = [];

    public string Description => $"Borrar regla {number}";

    public void Do(PatternDocument doc)
    {
        if (doc.GradeRules.All(r => r.Number != number)) throw new ArgumentException($"No hay ninguna regla con el número {number}.");
        before = doc.GradeRules;
        unlinked = doc.PointRules.Where(kv => kv.Value == number).Select(kv => kv.Key).ToArray();
        foreach (var id in unlinked) doc.SetPointRule(id, null);
        doc.SetGradeRules(doc.GradeRules.Where(r => r.Number != number).ToArray());
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetGradeRules(before!);
        foreach (var id in unlinked) doc.SetPointRule(id, number);
    }
}

/// <summary>Pone una regla de la biblioteca en los puntos: su escalado y el enlace a su número.</summary>
public sealed class AssignGradeRuleCommand(IReadOnlyList<int> pointIds, int number) : ICommand
{
    private readonly int[] ids = pointIds.Distinct().ToArray();
    private (int Id, IReadOnlyList<Vec2>? Grade, int? Rule)[] before = [];

    public string Description => ids.Length == 1 ? $"Regla {number}" : $"Regla {number} ({ids.Length} puntos)";

    public void Do(PatternDocument doc)
    {
        var rule = doc.GradeRules.FirstOrDefault(r => r.Number == number)
            ?? throw new ArgumentException($"No hay ninguna regla con el número {number}. Créala en «Reglas».");
        if (ids.Length == 0) throw new ArgumentException("Elige los puntos a los que quieres poner la regla.");
        if (PointEntity.ValidateGrade(rule.Steps, doc.Sizes) is { } error) throw new ArgumentException(error);
        before = ids.Select(id => (id, doc.PointOf(id).Grade, doc.PointRules.TryGetValue(id, out var r) ? r : (int?)null)).ToArray();
        foreach (var id in ids)
        {
            doc.PointOf(id).Grade = rule.Steps.Select(doc.GradeAxisOf(id).Linear).ToArray();
            doc.SetPointRule(id, number);
        }
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, grade, rule) in before)
        {
            doc.PointOf(id).Grade = grade;
            doc.SetPointRule(id, rule);
        }
    }
}

/// <summary>Cambia el número de una regla (0.54); los puntos que la llevan siguen con ella.</summary>
public sealed class RenumberGradeRuleCommand(int from, int to) : ICommand
{
    private IReadOnlyList<GradeRule>? before;
    private int[] points = [];

    public string Description => $"Regla {from}: ahora es la {to}";

    public void Do(PatternDocument doc)
    {
        var rule = doc.GradeRules.FirstOrDefault(r => r.Number == from) ?? throw new ArgumentException($"No hay ninguna regla con el número {from}.");
        if (from == to) throw new ArgumentException("Escribe el número nuevo.");
        GradeRules.Validate(doc, rule with { Number = to });
        if (doc.GradeRules.Any(r => r.Number == to)) throw new ArgumentException($"El número {to} ya lo tiene otra regla.");
        before = doc.GradeRules;
        points = [.. doc.PointRules.Where(x => x.Value == from).Select(x => x.Key)];
        doc.SetGradeRules([.. doc.GradeRules.Select(r => r.Number == from ? r with { Number = to } : r)]);
        foreach (var id in points) doc.SetPointRule(id, to);
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetGradeRules(before!);
        foreach (var id in points) doc.SetPointRule(id, from);
    }
}

/// <summary>El punto se queda con su escalado, pero ya sin número de regla (0.37).</summary>
public sealed class UnlinkGradeRuleCommand(int pointId) : ICommand
{
    private int? before;

    public string Description => "Quitar número de regla";

    public void Do(PatternDocument doc)
    {
        doc.PointOf(pointId);
        before = doc.PointRules.TryGetValue(pointId, out var number) ? number : null;
        doc.SetPointRule(pointId, null);
    }

    public void Undo(PatternDocument doc) => doc.SetPointRule(pointId, before);
}

/// <summary>Biblioteca de reglas: validar, poner una regla en puntos y exportarlas.</summary>
public static class GradeRules
{
    /// <summary>El salto de la regla si es el mismo en todas las tallas (para resumirla en una línea); si no, null.</summary>
    public static Vec2? UniformStep(GradeRule rule) =>
        rule.Steps.Count > 0 && rule.Steps.All(s => s.NearlyEquals(rule.Steps[0], 1e-9)) ? rule.Steps[0] : null;

    /// <summary>Piezas que usan una regla y en cuántos puntos (0.54). Los puntos sueltos, al final, sin pieza.</summary>
    public static IReadOnlyList<(PieceEntity? Piece, int Points)> UsersOf(PatternDocument doc, int number)
    {
        var points = doc.Points.Where(p => doc.RuleNumberOf(p.Id) == number).Select(p => p.Id).ToHashSet();
        var list = new List<(PieceEntity?, int)>();
        var seen = new HashSet<int>();
        foreach (var piece in doc.Pieces)
        {
            var own = piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => doc.FindLine(id)?.PointIds ?? []).Distinct().Where(points.Contains).ToArray();
            if (own.Length > 0) list.Add((piece, own.Length));
            seen.UnionWith(own);
        }
        if (points.Count > seen.Count) list.Add((null, points.Count - seen.Count));
        return list;
    }

    public static void Validate(PatternDocument doc, GradeRule rule)
    {
        if (rule.Number is < 1 or > GradeRule.MaxNumber) throw new ArgumentException($"Número de regla entre 1 y {GradeRule.MaxNumber}.");
        if (rule.Name.Length > GradeRule.MaxNameLength) throw new ArgumentException($"El nombre de la regla puede tener como mucho {GradeRule.MaxNameLength} letras.");
        if (PointEntity.ValidateGrade(rule.Steps, doc.Sizes) is { } error) throw new ArgumentException(error);
    }

    /// <summary>Pone la regla número <paramref name="number"/> en los puntos (se deshace de una vez).</summary>
    public static ICommand Assign(PatternDocument doc, IReadOnlyList<int> pointIds, int number)
    {
        if (doc.GradeRules.All(r => r.Number != number))
            throw new ArgumentException($"No hay ninguna regla con el número {number}. Créala en «Reglas».");
        if (pointIds.Count == 0) throw new ArgumentException("Elige los puntos a los que quieres poner la regla.");
        return new AssignGradeRuleCommand(pointIds, number);
    }

    /// <summary>Lee una tabla de reglas de un CSV como el que se exporta. Las tallas tienen que ser las del proyecto.</summary>
    public static ICommand FromCsv(PatternDocument doc, string csv)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var rows = csv.TrimStart('\uFEFF').Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Skip(1).Select(l => l.Split(';')).ToArray();
        if (rows.Length == 0 || rows.Any(r => r.Length < 5)) throw new ArgumentException("Ese archivo no es una tabla de reglas (Regla; Nombre; Salto; ΔX; ΔY).");
        double Mm(string text) => double.TryParse(text.Trim().Replace('.', ','), NumberStyles.Float, es, out var cm) && double.IsFinite(cm) ? cm * 10
            : throw new ArgumentException($"En la tabla de reglas hay un valor que no es un número: «{text}».");
        var expected = Enumerable.Range(0, doc.Sizes.StepCount).Select(i => $"{doc.Sizes.Names[i]} → {doc.Sizes.Names[i + 1]}").ToArray();
        var rules = new List<GradeRule>();
        foreach (var group in rows.GroupBy(r => r[0].Trim()))
        {
            if (!int.TryParse(group.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException($"«{group.Key}» no es un número de regla.");
            if (!group.Select(r => r[2].Trim()).SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"Las tallas de la tabla no son las del proyecto ({string.Join(", ", doc.Sizes.Names)}). Cámbialas antes en «Tabla de tallas».");
            var rule = new GradeRule(number, group.First()[1].Trim(), [.. group.Select(r => new Vec2(Mm(r[3]), Mm(r[4])))]);
            Validate(doc, rule);
            rules.Add(rule);
        }
        return new SetRuleTableCommand(rules);
    }

    /// <summary>Reglas en CSV (separado por «;», en cm), para abrir en una hoja de cálculo.</summary>
    public static string ToCsv(PatternDocument doc)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        string Cm(double mm) => (mm / 10).ToString("0.##", es);
        var sb = new StringBuilder("Regla;Nombre;Salto;ΔX (cm);ΔY (cm)\n");
        foreach (var r in doc.GradeRules)
            for (var i = 0; i < r.Steps.Count; i++)
                sb.Append($"{r.Number};{r.Name.Replace(';', ',')};{doc.Sizes.Names[i]} → {doc.Sizes.Names[i + 1]};{Cm(r.Steps[i].X)};{Cm(r.Steps[i].Y)}\n");
        return sb.ToString();
    }
}
