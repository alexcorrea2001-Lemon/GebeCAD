using GebeCAD.Core.Commands;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>En qué puntas del lomo se pone piquete al hacer simétrica una pieza: el principio y el final son los de su línea.</summary>
public enum MirrorNotches
{
    None,
    Start,
    End,
    Both,
}

/// <summary>Piezas simétricas (0.49; en AccuMark «Mirror», «Fold Mirror» y «Open Mirror»).</summary>
public static partial class PieceEdits
{
    /// <summary>La pieza pasa a ser media de una simétrica: ese tramo recto de su contorno es el lomo y la otra mitad se hace sola.</summary>
    public static ICommand MakeMirrored(PatternDocument doc, int pieceId, int lineId, MirrorNotches notches)
    {
        var piece = doc.PieceOf(pieceId);
        if (piece.MirrorLineId != 0) throw new ArgumentException($"«{piece.Name}» ya es simétrica.");
        if (!piece.UsesLine(lineId)) throw new ArgumentException("El lomo tiene que ser un tramo del contorno de la pieza.");
        return new ApplyEditCommand("Pieza simétrica", d =>
        {
            var p = d.PieceOf(pieceId);
            var made = p.WithStyle(p.Style with { MirrorLineId = lineId });
            if (d.MirrorProblem(made) is { } problem) throw new ArgumentException(problem.Contains("recta") ? "El lomo tiene que ser un tramo recto." : problem);
            // Se comprueba que se puede abrir: que no toque el lomo en otro sitio.
            Unfold(d, new EditBatch(), made, lineId, (_, id) => -id - 1, graded: false);
            var line = d.LineOf(lineId);
            var fold = d.MirrorEdges(made);
            var ends = Ends(d, p, fold);
            // El principio y el final, como en la línea.
            if (!ends.First.Equals(line.StartPointId) && !ends.Last.Equals(line.EndPointId) && (ends.First == line.EndPointId || ends.Last == line.StartPointId)) ends = (ends.Last, ends.First);
            var list = made.Notches.Where(n => !fold.Any(i => p.Edges[i].LineId == n.LineId)).ToList();
            if (notches is MirrorNotches.Start or MirrorNotches.Both) Add(ends.First);
            if (notches is MirrorNotches.End or MirrorNotches.Both) Add(ends.Last);
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(made.WithNotches(list));
            return batch;

            void Add(int point)
            {
                for (var i = 0; i < p.Edges.Count; i++)
                {
                    if (fold.Contains(i) || d.LineOf(p.Edges[i].LineId) is not { } next || (next.StartPointId != point && next.EndPointId != point)) continue;
                    var along = next.StartPointId == point ? 0 : d.LineLength(next);
                    if (!list.Any(n => n.LineId == next.Id && Math.Abs(n.AlongMm - along) < LineEdits.SameSpotMm)) list.Add(new Notch(next.Id, along, Bisector: true));
                    return;
                }
            }
        });
    }

    private static (int First, int Last) Ends(PatternDocument d, PieceEntity p, IReadOnlyList<int> run)
    {
        var (a, b) = (p.Edges[run[0]], p.Edges[run[^1]]);
        var (first, last) = (d.LineOf(a.LineId), d.LineOf(b.LineId));
        return (a.Reversed ? first.EndPointId : first.StartPointId, b.Reversed ? last.StartPointId : last.EndPointId);
    }

    /// <summary>La saca entera, con cada lado por su cuenta: ya se puede cambiar uno sin el otro.</summary>
    public static ICommand OpenMirrored(PatternDocument doc, int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        if (piece.MirrorLineId == 0) throw new ArgumentException($"«{piece.Name}» no es simétrica.");
        return Unfold(doc, pieceId, piece.MirrorLineId);
    }

    /// <summary>Deja de ser simétrica y se queda en la mitad dibujada. La costura que tenía el lomo vuelve.</summary>
    public static ICommand DropMirrored(PatternDocument doc, int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        if (piece.MirrorLineId == 0) throw new ArgumentException($"«{piece.Name}» no es simétrica.");
        return new ApplyEditCommand("Dejar solo la mitad", d =>
        {
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(d.PieceOf(pieceId) is var p ? p.WithStyle(p.Style with { MirrorLineId = 0, OneSide = [] }) : piece);
            return batch;
        });
    }

    /// <summary>Una línea de dentro de una pieza simétrica, solo en esta mitad (un bolsillo en un lado) o en las dos.</summary>
    public static ICommand OneSide(PatternDocument doc, int pieceId, int lineId, bool only)
    {
        var piece = doc.PieceOf(pieceId);
        if (piece.MirrorLineId == 0) throw new ArgumentException($"«{piece.Name}» no es simétrica.");
        if (!piece.UsesInternal(lineId)) throw new ArgumentException("Esa línea no es de dentro de la pieza.");
        return new ApplyEditCommand(only ? "Línea solo en esta mitad" : "Línea en las dos mitades", d =>
        {
            var p = d.PieceOf(pieceId);
            var rest = p.Style.OneSide.Where(id => id != lineId);
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(p.WithStyle(p.Style with { OneSide = only ? [.. rest, lineId] : [.. rest] }));
            return batch;
        });
    }
}
