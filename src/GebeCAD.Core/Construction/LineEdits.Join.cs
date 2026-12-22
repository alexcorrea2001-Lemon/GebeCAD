using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class LineEdits
{
    /// <summary>
    /// Une líneas seguidas (en el orden dado, cada una dibujada en cualquier sentido) en una sola,
    /// que conserva el id de la primera. Las uniones quedan como esquina: la forma no cambia.
    /// </summary>
    public static ApplyEditCommand Join(PatternDocument doc, IReadOnlyList<int> lineIds)
    {
        Chain(doc, lineIds);
        return new ApplyEditCommand("Unir líneas", d =>
        {
            var (lines, reversed) = Chain(d, lineIds);
            var ids = new List<int>();
            var corners = new HashSet<int>();
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                var n = l.PointIds.Count;
                var pts = reversed[i] ? l.PointIds.Reverse().ToArray() : l.PointIds.ToArray();
                var cs = reversed[i] ? l.Corners.Select(c => n - 1 - c) : l.Corners;
                var offset = ids.Count == 0 ? 0 : ids.Count - 1;
                if (ids.Count > 0) corners.Add(offset);
                ids.AddRange(ids.Count == 0 ? pts : pts.Skip(1));
                foreach (var c in cs) corners.Add(offset + c);
            }
            var batch = new EditBatch();
            var first = lines[0];
            batch.ReplacedLines.Add(first.WithPoints(ids, corners));
            foreach (var l in lines.Skip(1)) batch.RemovedLines.Add(l.Id);
            var lengths = lines.Select(d.LineLength).ToArray();
            var differed = false;
            foreach (var piece in d.Pieces)
            {
                var inside = lineIds.Count(piece.UsesInternal);
                var used = lineIds.Count(piece.UsesLine);
                if (inside > 0 && used > 0)
                    throw new ArgumentException($"En la pieza «{piece.Name}» unas líneas son del contorno y otras internas; no se pueden unir.");
                if (inside > 0)
                {
                    if (inside < lineIds.Count)
                        throw new ArgumentException($"La pieza «{piece.Name}» tiene como interna solo parte de esas líneas; no se pueden unir.");
                    batch.ReplacedPieces.Add(LineParts.MergeInternals(piece, lineIds, first.Id));
                    continue;
                }
                if (used == 0) continue;
                if (used < lineIds.Count)
                    throw new ArgumentException($"La pieza «{piece.Name}» usa solo parte de esas líneas; no se pueden unir.");
                batch.ReplacedPieces.Add(LineParts.MergeEdges(piece, lineIds, first.Id, lengths, reversed, out var diff));
                differed |= diff;
            }
            if (differed) batch.Note = "Las costuras eran distintas; se ha usado la de la primera línea.";
            return batch;
        });
    }

    /// <summary>Comprueba que las líneas van seguidas y dice cuáles hay que recorrer al revés.</summary>
    internal static (LineEntity[] Lines, bool[] Reversed) Chain(PatternDocument doc, IReadOnlyList<int> lineIds)
    {
        if (lineIds.Count < 2) throw new ArgumentException("Elige al menos dos líneas para unir.");
        if (lineIds.Distinct().Count() != lineIds.Count) throw new ArgumentException("Has elegido la misma línea dos veces.");
        var lines = lineIds.Select(doc.LineOf).ToArray();
        var reversed = new bool[lines.Length];
        var second = lines[1];
        if (lines[0].EndPointId == second.StartPointId || lines[0].EndPointId == second.EndPointId) reversed[0] = false;
        else if (lines[0].StartPointId == second.StartPointId || lines[0].StartPointId == second.EndPointId) reversed[0] = true;
        else throw NotFollowing(2);
        var current = reversed[0] ? lines[0].StartPointId : lines[0].EndPointId;
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].StartPointId == current) reversed[i] = false;
            else if (lines[i].EndPointId == current) reversed[i] = true;
            else throw NotFollowing(i + 1);
            current = reversed[i] ? lines[i].StartPointId : lines[i].EndPointId;
        }
        var start = reversed[0] ? lines[0].EndPointId : lines[0].StartPointId;
        if (current == start) throw new ArgumentException("Unir no puede cerrar la línea sobre sí misma.");
        return (lines, reversed);
    }

    private static ArgumentException NotFollowing(int ordinal) =>
        new($"Las líneas no están seguidas (la {ordinal}.ª no empieza donde acaba la {ordinal - 1}.ª).");
}
