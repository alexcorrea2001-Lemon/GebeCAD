using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Crea una pieza a partir de las líneas de su contorno, elegidas en cualquier orden.
/// Las encadena por sus puntos; deben cerrar un único contorno sin sobrar ninguna.
/// </summary>
public sealed class CreatePieceCommand(IReadOnlyList<int> lineIds, string? name = null, double seamMm = PieceEntity.DefaultSeamMm) : ICommand
{
    private PieceEntity? created;

    public int CreatedId => created?.Id ?? 0;

    public string Description => "Crear pieza";

    public void Do(PatternDocument doc)
    {
        if (created is null)
        {
            if (PieceEntity.ValidateSeam(seamMm) is { } seamError) throw new ArgumentException(seamError);
            var edges = Chain(doc, lineIds);
            var lines = edges.Select(e => e.LineId).ToHashSet();
            if (doc.Pieces.Any(p => p.Edges.Select(e => e.LineId).ToHashSet().SetEquals(lines)))
                throw new ArgumentException("Ya hay una pieza con ese contorno.");
            var id = doc.AllocateId();
            var seams = Enumerable.Repeat(seamMm, edges.Count).ToArray();
            var draft = new PieceEntity(id, name ?? $"Pieza {doc.Pieces.Count + 1}", edges, seams, [], Vec2.Zero, new Vec2(0, 1));
            var sew = doc.PieceSewLine(draft);
            if (Math.Abs(Polygon.SignedArea(sew)) < 1)
                throw new ArgumentException("El contorno no encierra ninguna superficie.");
            var (start, end) = DefaultGrain(sew);
            created = draft.WithGrain(start, end);
        }
        doc.InsertPiece(created);
    }

    public void Undo(PatternDocument doc) => doc.RemovePiece(created!.Id);

    /// <summary>Línea de hilo horizontal por el centro, del 60 % del ancho (0.27; antes vertical).</summary>
    public static (Vec2 Start, Vec2 End) DefaultGrain(IReadOnlyList<Vec2> sew)
    {
        double minX = sew.Min(p => p.X), maxX = sew.Max(p => p.X), minY = sew.Min(p => p.Y), maxY = sew.Max(p => p.Y);
        var cy = (minY + maxY) / 2;
        var w = maxX - minX;
        return (new Vec2(minX + 0.2 * w, cy), new Vec2(maxX - 0.2 * w, cy));
    }

    /// <summary>
    /// Puntos de las líneas elegidas que todavía no se unen con otra (o que se unen con más de una): en un contorno
    /// cerrado no hay ninguno.
    /// </summary>
    public static IReadOnlyList<int> LooseEnds(PatternDocument doc, IReadOnlyList<int> lineIds) =>
        lineIds.Distinct().Select(doc.LineOf).SelectMany(l => new[] { l.StartPointId, l.EndPointId })
            .GroupBy(id => id).Where(g => g.Count() % 2 == 1).Select(g => g.Key).ToArray();

    /// <summary>Por qué esas líneas no forman un contorno cerrado, o null si lo forman.</summary>
    public static string? ContourProblem(PatternDocument doc, IReadOnlyList<int> lineIds)
    {
        try
        {
            Chain(doc, lineIds);
            return null;
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }

    private static IReadOnlyList<PieceEdge> Chain(PatternDocument doc, IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) throw new ArgumentException("Elige las líneas del contorno de la pieza.");
        if (ids.Distinct().Count() != ids.Count) throw new ArgumentException("Has elegido una línea dos veces.");
        var remaining = ids.Select(doc.LineOf).ToList();

        var first = remaining[0];
        remaining.RemoveAt(0);
        var edges = new List<PieceEdge> { new(first.Id, false) };
        var startPoint = first.StartPointId;
        var current = first.EndPointId;

        while (remaining.Count > 0)
        {
            if (current == startPoint)
                throw new ArgumentException("El contorno se cierra antes de usar todas las líneas: sobran líneas.");
            var next = remaining.FindIndex(l => l.StartPointId == current || l.EndPointId == current);
            if (next < 0) throw new ArgumentException("Las líneas elegidas no forman un contorno cerrado: hay un hueco entre ellas.");
            var line = remaining[next];
            remaining.RemoveAt(next);
            var reversed = line.StartPointId != current;
            edges.Add(new PieceEdge(line.Id, reversed));
            current = reversed ? line.StartPointId : line.EndPointId;
        }
        if (current != startPoint)
            throw new ArgumentException("Las líneas elegidas no cierran el contorno: falta la última línea.");
        return edges;
    }
}
