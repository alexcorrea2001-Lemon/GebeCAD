using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class PiecePlacing
{
    /// <summary>Lo que queda entre una pieza y otra al separarlas.</summary>
    public const double SeparateGapMm = 30;

    /// <summary>
    /// Separar piezas (0.48: «Zoom - Separate Pieces»): las reparte en filas, sin girarlas, para que no se monten. Las de un grupo van juntas como
    /// están, y las ancladas no se tocan. <paramref name="pieceIds"/>: solo esas (null = todas las de la mesa).
    /// </summary>
    public static ICommand Separate(PatternDocument doc, IReadOnlyList<int>? pieceIds)
    {
        var wanted = (pieceIds is null ? doc.PiecesShown : PieceGroups.WithMates(doc, pieceIds).Select(doc.PieceOf)).Where(p => !doc.IsStored(p.Id)).ToArray();
        (Vec2 Min, Vec2 Max) Box(IEnumerable<int> ids)
        {
            var all = ids.SelectMany(id => Outline(doc, doc.PieceOf(id))).ToArray();
            return (new Vec2(all.Min(p => p.X), all.Min(p => p.Y)), new Vec2(all.Max(p => p.X), all.Max(p => p.Y)));
        }
        // Cada bloque, una pieza o un grupo entero; siempre en el mismo orden, para que repetirlo no cambie nada.
        var blocks = new List<(int[] Pieces, Vec2 Min, Vec2 Max)>();
        foreach (var p in wanted.OrderBy(p => p.Id))
        {
            if (blocks.Any(b => b.Pieces.Contains(p.Id))) continue;
            int[] ids = [.. (doc.GroupOf(p.Id)?.Pieces ?? [p.Id]).Where(id => !doc.IsStored(id))];
            if (ids.Any(doc.IsAnchored)) continue;
            var (min, max) = Box(ids);
            blocks.Add((ids, min, max));
        }
        if (blocks.Count == 0) throw new ArgumentException(wanted.Length == 0 ? "No hay piezas que separar." : "Esas piezas están ancladas: suéltalas con «Anclar pieza» para moverlas.");
        // Lo que no se mueve se queda a la izquierda.
        var moving = blocks.SelectMany(b => b.Pieces).ToHashSet();
        int[] still = [.. doc.PiecesOnTable.Select(p => p.Id).Where(id => !moving.Contains(id))];
        var start = new Vec2(blocks.Min(b => b.Min.X), blocks.Max(b => b.Max.Y));
        if (still.Length > 0) start = Box(still) is var (min, max) ? new Vec2(max.X + SeparateGapMm, max.Y) : start;
        var area = blocks.Sum(b => (b.Max.X - b.Min.X + SeparateGapMm) * (b.Max.Y - b.Min.Y + SeparateGapMm));
        var width = Math.Max(blocks.Max(b => b.Max.X - b.Min.X), Math.Sqrt(area * 1.8));
        var moves = new List<(int Id, Vec2 By)>();
        var row = new List<(int[] Pieces, Vec2 Min, Vec2 Max)>();
        var top = start.Y;
        void Close()
        {
            // Apoyadas por abajo, como se dejan en la mesa.
            var height = row.Max(b => b.Max.Y - b.Min.Y);
            var x = start.X;
            foreach (var b in row)
            {
                var by = new Vec2(x, top - height) - b.Min;
                moves.AddRange(b.Pieces.Select(id => (id, by)));
                x += b.Max.X - b.Min.X + SeparateGapMm;
            }
            top -= height + SeparateGapMm;
            row.Clear();
        }
        foreach (var b in blocks)
        {
            if (row.Count > 0 && row.Sum(r => r.Max.X - r.Min.X + SeparateGapMm) + b.Max.X - b.Min.X > width) Close();
            row.Add(b);
        }
        Close();
        moves.RemoveAll(m => m.By.Length <= 0.02);
        if (moves.Count == 0) throw new ArgumentException("Las piezas ya están separadas.");
        return new SequenceCommand("Separar piezas", [.. moves.Select<(int Id, Vec2 By), Func<PatternDocument, ICommand>>(m => d => PieceMoves.Move(d, m.Id, m.By))]);
    }

    /// <summary>El corte de la pieza o, si no se puede dibujar, su costura; con lo que tenga plegado, también lo plegado.</summary>
    private static IEnumerable<Vec2> Outline(PatternDocument doc, PieceEntity piece)
    {
        IReadOnlyList<Vec2> outline;
        try
        {
            outline = doc.PieceCutLine(piece);
        }
        catch (ArgumentException)
        {
            outline = doc.PieceSewLine(piece);
        }
        return FoldedView.Of(doc, piece) is { } folded ? outline.Concat(folded.Panels.SelectMany(p => p.Seen)) : outline;
    }
}
