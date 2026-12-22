using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Envuelve un comando (0.37.2): si cambia la forma o el largo de una línea del contorno y no dice nada de sus piquetes, los deja donde estaban sobre
/// la línea nueva. El piquete se guarda como distancia desde el principio de la línea: sin esto, al alargar una línea por un lado el piquete se iba o se
/// quedaba según el sentido en que se dibujó. Si la línea entera se ha movido, el piquete va con ella.
/// </summary>
public sealed class KeepNotches(ICommand inner) : ICommand
{
    /// <summary>Más cerca que esto de una punta de la línea, el piquete es de esa punta (mm).</summary>
    private const double AtEndMm = 0.01;

    private readonly List<(int PieceId, IReadOnlyList<Notch> Notches)> before = [];

    public string Description => inner.Description;

    private sealed record Was(LineEntity Line, IReadOnlyList<Vec2> Polyline, Vec2[] Vertices);

    public void Do(PatternDocument doc)
    {
        var lines = doc.Pieces.SelectMany(p => p.Notches).Select(n => n.LineId).Distinct().Select(doc.FindLine).OfType<LineEntity>()
            .ToDictionary(l => l.Id, l => new Was(l, doc.LinePolyline(l), [.. doc.LineVertices(l)]));
        var notches = doc.Pieces.ToDictionary(p => p.Id, p => p.Notches);
        inner.Do(doc);
        before.Clear();
        foreach (var piece in doc.Pieces.ToArray())
        {
            if (piece.Notches.Count == 0 || !notches.TryGetValue(piece.Id, out var old)) continue;
            var moved = piece.Notches.Select(n => old.Contains(n) && lines.TryGetValue(n.LineId, out var was) ? Settle(doc, n, was) : n).ToArray();
            if (moved.SequenceEqual(piece.Notches)) continue;
            before.Add((piece.Id, piece.Notches));
            doc.ReplacePiece(piece.WithNotches(moved));
        }
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, notches) in before)
            if (doc.FindPiece(id) is { } piece) doc.ReplacePiece(piece.WithNotches(notches));
        inner.Undo(doc);
    }

    private static Notch Settle(PatternDocument doc, Notch n, Was was)
    {
        if (n.CrossLineId != 0 || doc.FindLine(n.LineId) is not { } line) return n;
        var now = doc.LinePolyline(line);
        if (ReferenceEquals(now, was.Polyline)) return n;
        var (length, newLength) = (Polyline.Length(was.Polyline), Polyline.Length(now));
        // El de una punta (o el de la esquina) sigue siendo de esa punta.
        if (n.Bisector || n.AlongMm <= AtEndMm || n.AlongMm >= length - AtEndMm)
            return n.AlongMm < length / 2 ? n : n with { AlongMm = n.AlongMm >= length - AtEndMm ? newLength : Math.Min(n.AlongMm, newLength) };
        if (Rigid(was.Vertices, doc.LineVertices(line))) return n;
        var at = Polyline.AtDistance(was.Polyline, n.AlongMm).Point + Shift(doc, n.AlongMm, was);
        return n with { AlongMm = Polyline.Closest(now, at).Along };
    }

    /// <summary>¿Es la misma línea, solo movida, girada o volteada?</summary>
    private static bool Rigid(Vec2[] a, IReadOnlyList<Vec2> b)
    {
        if (a.Length != b.Count) return false;
        for (var i = 1; i < a.Length; i++)
            if (Math.Abs(a[i].DistanceTo(a[i - 1]) - b[i].DistanceTo(b[i - 1])) > 1e-6 || Math.Abs(a[i].DistanceTo(a[0]) - b[i].DistanceTo(b[0])) > 1e-6) return false;
        return true;
    }

    /// <summary>Lo que se ha movido el trozo de línea del piquete: lo que menos se haya movido de los dos puntos que tiene a los lados.</summary>
    private static Vec2 Shift(PatternDocument doc, double along, Was was)
    {
        var alongs = LineGeometry.VertexAlongs(was.Vertices, was.Line.Corners);
        var i = 0;
        while (i < alongs.Length - 2 && alongs[i + 1] <= along) i++;
        Vec2? Move(int k) => doc.FindPoint(was.Line.PointIds[k]) is { } p ? p.Position - was.Vertices[k] : null;
        return (Move(i), Move(i + 1)) switch
        {
            ({ } a, { } b) => a.Length <= b.Length ? a : b,
            _ => Vec2.Zero,
        };
    }
}
