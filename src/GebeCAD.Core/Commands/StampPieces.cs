using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Envuelve un comando (0.54) y apunta el día y la hora en las piezas que cambian de verdad: su forma, su margen, su escalado o lo que llevan dentro.</summary>
public sealed class StampPieces(ICommand inner) : ICommand
{
    /// <summary>El reloj. Las pruebas ponen uno fijo.</summary>
    public static Func<DateTime> Now { get; set; } = () => DateTime.Now;

    private readonly List<(int Id, PieceInfo Info)> before = [];
    private DateTime? when;

    private readonly record struct Look(PieceEntity Piece, LineEntity?[] Lines, Vec2[] Places, IReadOnlyList<Vec2>?[] Grades);

    public string Description => inner.Description;

    public void Do(PatternDocument doc)
    {
        var was = doc.Pieces.ToDictionary(p => p.Id, p => LookAt(doc, p));
        inner.Do(doc);
        before.Clear();
        // Al rehacer, la misma hora: el patrón queda exactamente como estaba.
        when ??= Now() is var now ? new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0) : default;
        foreach (var piece in doc.Pieces.ToArray())
        {
            if (was.TryGetValue(piece.Id, out var old) && Same(old, LookAt(doc, piece))) continue;
            var info = doc.InfoOfPiece(piece.Id);
            before.Add((piece.Id, info));
            doc.SetInfo(piece.Id, info with { Touched = when });
        }
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var (id, info) in before)
            if (doc.FindPiece(id) is not null) doc.SetInfo(id, info);
        inner.Undo(doc);
    }

    private static Look LookAt(PatternDocument doc, PieceEntity piece)
    {
        LineEntity?[] lines = [.. piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).Select(doc.FindLine)];
        PointEntity?[] points = [.. lines.SelectMany(l => l?.PointIds ?? []).Select(doc.FindPoint)];
        return new Look(piece, lines, [.. points.Select(p => p?.Position ?? Vec2.Zero)], [.. points.Select(p => p?.Grade)]);
    }

    private static bool Same(Look a, Look b) => a.Piece.Equals(b.Piece) && a.Lines.Length == b.Lines.Length && a.Lines.Zip(b.Lines).All(l => Equals(l.First, l.Second)) && a.Places.SequenceEqual(b.Places)
        && a.Grades.Zip(b.Grades).All(g => ReferenceEquals(g.First, g.Second) || (g.First is not null && g.Second is not null && g.First.SequenceEqual(g.Second))) && a.Grades.Length == b.Grades.Length;
}
