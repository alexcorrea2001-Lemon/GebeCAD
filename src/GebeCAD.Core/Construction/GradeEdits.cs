using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Qué parte de una regla se copia.</summary>
public enum GradePart
{
    Both,
    X,
    Y,
}

/// <summary>0.36: copiar reglas (enteras, solo en horizontal o solo en vertical, o de pieza a pieza), darles la vuelta, girarlas y guardarlas.</summary>
public static class GradeEdits
{
    private static SequenceCommand All(string text, IEnumerable<(int Point, IReadOnlyList<Vec2>? Steps)> grades) =>
        new(text, [.. grades.Select<(int Point, IReadOnlyList<Vec2>? Steps), Func<PatternDocument, ICommand>>(g => _ => new SetGradeCommand(g.Point, g.Steps))]);

    private static IReadOnlyList<Vec2> GradeOf(PatternDocument doc, int pointId) =>
        doc.PointOf(pointId).Grade ?? throw new ArgumentException("Ese punto no tiene regla de escalado.");

    /// <summary>Copia la regla de un punto a otros: entera, o solo su parte horizontal o vertical (la otra se queda como estaba).</summary>
    public static ICommand Copy(PatternDocument doc, int from, IReadOnlyList<int> to, GradePart part, bool flipX, bool flipY)
    {
        var source = GradeOf(doc, from);
        var targets = to.Distinct().Where(id => id != from).ToArray();
        if (targets.Length == 0) throw new ArgumentException("Elige un punto distinto al de origen.");
        return All("Copiar escalado", targets.Select(id => (id, (IReadOnlyList<Vec2>?)Mixed(source, doc.PointOf(id).Grade, part, flipX, flipY))));
    }

    private static Vec2[] Mixed(IReadOnlyList<Vec2> source, IReadOnlyList<Vec2>? old, GradePart part, bool flipX, bool flipY) =>
        [.. source.Select((s, i) =>
        {
            var keep = old is not null && i < old.Count ? old[i] : Vec2.Zero;
            return new Vec2(part == GradePart.Y ? keep.X : flipX ? -s.X : s.X, part == GradePart.X ? keep.Y : flipY ? -s.Y : s.Y);
        })];

    /// <summary>Cambia el signo de la parte horizontal o vertical de la regla.</summary>
    public static ICommand Flip(PatternDocument doc, IReadOnlyList<int> points, bool x, bool y) =>
        Turned(doc, "Cambiar signo de la regla", points, s => new Vec2(x ? -s.X : s.X, y ? -s.Y : s.Y));

    /// <summary>Gira la regla 90° en el sentido del reloj.</summary>
    public static ICommand Rotate90(PatternDocument doc, IReadOnlyList<int> points) => Turned(doc, "Girar regla 90°", points, s => new Vec2(s.Y, -s.X));

    private static SequenceCommand Turned(PatternDocument doc, string text, IReadOnlyList<int> points, Func<Vec2, Vec2> turn)
    {
        if (points.Count == 0) throw new ArgumentException("Elige el punto.");
        // «+ 0» para no dejar ceros negativos.
        return All(text, points.Distinct().Select(id => (id, (IReadOnlyList<Vec2>?)GradeOf(doc, id).Select(turn).Select(s => new Vec2(s.X + 0.0, s.Y + 0.0)).ToArray())).ToArray());
    }

    /// <summary>
    /// Copia las reglas de las esquinas de una pieza a las de otra, en orden desde los dos puntos de salida (los que no tienen
    /// regla en la primera se quedan sin ella en la segunda). Las dos tienen que tener las mismas esquinas.
    /// </summary>
    public static ICommand CopyPiece(PatternDocument doc, int fromPiece, int fromPoint, int toPiece, int toPoint, bool flipX, bool flipY)
    {
        if (fromPiece == toPiece) throw new ArgumentException("Elige otra pieza.");
        var (a, b) = (Corners(doc, fromPiece, fromPoint), Corners(doc, toPiece, toPoint));
        if (a.Count != b.Count) throw new ArgumentException($"Las dos piezas no tienen las mismas esquinas ({a.Count} y {b.Count}): copia las reglas punto a punto.");
        // Volteando en una sola dirección, la otra pieza es su reflejo y se recorre al revés.
        if (flipX != flipY) b = [b[0], .. b.Skip(1).Reverse()];
        return All("Copiar escalado de la pieza", a.Zip(b).Select(p => (p.Second, doc.PointOf(p.First).Grade is { } g ? Mixed(g, null, GradePart.Both, flipX, flipY) : (IReadOnlyList<Vec2>?)null)).ToArray());
    }

    /// <summary>Esquinas de la pieza (donde se juntan sus líneas), en sentido antihorario desde una.</summary>
    private static List<int> Corners(PatternDocument doc, int pieceId, int start)
    {
        var piece = doc.PieceOf(pieceId);
        var ring = piece.Edges.Select(e => doc.LineOf(e.LineId) is var l && e.Reversed ? l.EndPointId : l.StartPointId).ToList();
        if (Polygon.SignedArea(doc.PieceSewLine(piece)) < 0) ring.Reverse();
        var first = ring.IndexOf(start);
        if (first < 0) throw new ArgumentException($"El punto de salida tiene que ser una esquina de «{piece.Name}».");
        return [.. ring.Skip(first), .. ring.Take(first)];
    }

    /// <summary>Da regla a un punto de en medio de una línea según lo que crecen los de sus lados: la forma se mantiene en todas las tallas.</summary>
    public static ICommand AddGradePoint(PatternDocument doc, int lineId, int pointId) =>
        new SetGradeCommand(pointId, Between(doc, doc.LineOf(lineId), pointId) ?? throw new ArgumentException("Los puntos de los lados no tienen escalado: no hay nada que repartir."));

    /// <summary>Regla que le toca a un punto de la línea por su sitio entre los dos más cercanos que escalan (o las puntas).</summary>
    internal static IReadOnlyList<Vec2>? Between(PatternDocument doc, LineEntity line, int pointId)
    {
        var ids = line.PointIds;
        var at = ids.ToList().IndexOf(pointId);
        if (at <= 0 || at >= ids.Count - 1) throw new ArgumentException("Elige un punto de en medio de la línea.");
        var (a, b) = (at - 1, at + 1);
        while (a > 0 && doc.PointOf(ids[a]).Grade is null) a--;
        while (b < ids.Count - 1 && doc.PointOf(ids[b]).Grade is null) b++;
        var poly = doc.LinePolyline(line);
        double Along(int i) => i == 0 ? 0 : i == ids.Count - 1 ? Polyline.Length(poly) : Polyline.Closest(poly, doc.PointOf(ids[i]).Position).Along;
        var (from, to) = (Along(a), Along(b));
        return LineParts.InterpolateGrade(doc.PointOf(ids[a]), doc.PointOf(ids[b]), to - from > 1e-9 ? (Along(at) - from) / (to - from) : 0.5);
    }

    /// <summary>
    /// Guarda en la biblioteca las reglas de esos puntos (la misma regla, una sola vez) y los enlaza a su número. Las que ya están
    /// guardadas no se repiten.
    /// </summary>
    public static ICommand SaveRules(PatternDocument doc, IReadOnlyList<int> points)
    {
        var graded = points.Distinct().Select(doc.PointOf).Where(p => p.Grade is not null).ToArray();
        if (graded.Length == 0) throw new ArgumentException("Esos puntos no tienen regla de escalado.");
        var rules = doc.GradeRules.ToList();
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var point in graded)
        {
            var numbers = doc.GradeNumbersOf(point.Id)!;
            if (rules.FirstOrDefault(r => Same(r.Steps, numbers)) is not { } rule)
            {
                var made = new GradeRule(rules.Count == 0 ? 1 : rules.Max(r => r.Number) + 1, "", numbers.ToArray());
                rules.Add(made);
                steps.Add(_ => new SaveGradeRuleCommand(made));
                rule = made;
            }
            var number = rule.Number;
            if (doc.RuleNumberOf(point.Id) != number) steps.Add(_ => new AssignGradeRuleCommand([point.Id], number));
        }
        if (steps.Count == 0) throw new ArgumentException("Las reglas de esos puntos ya están guardadas.");
        return new SequenceCommand("Guardar reglas", [.. steps]);
    }

    private static bool Same(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b) => a.Count == b.Count && a.Zip(b).All(p => p.First.NearlyEquals(p.Second, 1e-6));
}
