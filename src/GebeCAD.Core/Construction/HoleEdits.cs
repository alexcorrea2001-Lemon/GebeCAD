using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Huecos de dentro de una pieza con su margen (0.54).</summary>
public static class HoleEdits
{
    /// <summary>
    /// Las líneas cerradas que rodean ese sitio dentro de la pieza (las más pequeñas): de dentro de ella o sueltas. En una pieza simétrica vale también
    /// media vuelta que acaba en el lomo. Null si no hay ninguna.
    /// </summary>
    public static IReadOnlyList<int>? LoopAt(PatternDocument doc, int pieceId, Vec2 at)
    {
        var piece = doc.PieceOf(pieceId);
        if (!Polygon.Contains(doc.PieceSewLine(piece), at)) return null;
        var taken = doc.Pieces.SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))).ToHashSet();
        var candidates = piece.Internals.Where(i => !i.Fold).Select(i => i.LineId).Concat(doc.Lines.Where(l => !taken.Contains(l.Id)).Select(l => l.Id)).ToHashSet();
        (IReadOnlyList<int> Lines, double Area)? best = null;
        void Take(IReadOnlyList<int> lines, double area)
        {
            if (area > 1 && (best is null || area < best.Value.Area)) best = (lines, area);
        }
        foreach (var id in candidates)
            if (doc.LineOf(id) is var line && Closed(doc, line) && Polygon.Contains(doc.LinePolyline(line), at)) Take([id], Math.Abs(Polygon.SignedArea(doc.LinePolyline(line))));
        if (Contours.FindAt(doc, at, candidates) is { } loop) Take(loop, Math.Abs(Polygon.SignedArea(Ring(doc, loop))));
        // Media vuelta que sale del lomo y vuelve a él: la otra media se hace sola.
        if (doc.MirrorAxis(piece) is { } axis)
        {
            var u = (axis.B - axis.A).Normalized();
            bool OnFold(int point) => Math.Abs(u.Cross(doc.PointOf(point).Position - axis.A)) < 0.05;
            foreach (var first in candidates)
                foreach (var start in new[] { doc.LineOf(first).StartPointId, doc.LineOf(first).EndPointId }.Where(OnFold))
                {
                    var (chain, end) = (new List<int> { first }, doc.LineOf(first).StartPointId == start ? doc.LineOf(first).EndPointId : doc.LineOf(first).StartPointId);
                    while (!OnFold(end) && candidates.Where(id => !chain.Contains(id) && (doc.LineOf(id).StartPointId == end || doc.LineOf(id).EndPointId == end)).ToArray() is [var next])
                    {
                        chain.Add(next);
                        end = doc.LineOf(next).StartPointId == end ? doc.LineOf(next).EndPointId : doc.LineOf(next).StartPointId;
                    }
                    if (OnFold(end) && end != start && Ring(doc, chain) is var half && Polygon.Contains(half, at)) Take(chain, Math.Abs(Polygon.SignedArea(half)));
                }
        }
        return best?.Lines;
    }

    /// <summary>Las líneas seguidas, como un solo contorno.</summary>
    private static List<Vec2> Ring(PatternDocument doc, IReadOnlyList<int> lines)
    {
        var ring = doc.LinePolyline(doc.LineOf(lines[0])).ToList();
        if (lines.Count > 1 && doc.LinePolyline(doc.LineOf(lines[1])) is var second
            && Math.Min(ring[0].DistanceTo(second[0]), ring[0].DistanceTo(second[^1])) < Math.Min(ring[^1].DistanceTo(second[0]), ring[^1].DistanceTo(second[^1]))) ring.Reverse();
        foreach (var id in lines.Skip(1))
        {
            var next = doc.LinePolyline(doc.LineOf(id));
            ring.AddRange((next[0].DistanceTo(ring[^1]) <= next[^1].DistanceTo(ring[^1]) ? next : next.Reverse()).Skip(1));
        }
        return ring;
    }

    private static bool Closed(PatternDocument doc, LineEntity line) =>
        line.PointIds.Count > 2 && (line.StartPointId == line.EndPointId || doc.PointOf(line.StartPointId).Position.DistanceTo(doc.PointOf(line.EndPointId).Position) < 0.05);

    /// <summary>El hueco de la pieza donde está ese punto, o null.</summary>
    public static Hole? At(PatternDocument doc, int pieceId, Vec2 at) => doc.WholeHolesOf(doc.PieceOf(pieceId)).Where(h => Polygon.Contains(h.Sew, at)).MinBy(h => Math.Abs(Polygon.SignedArea(h.Sew)));

    /// <summary>Hace un hueco con las líneas que rodean ese sitio, o le cambia el margen si ya lo es.</summary>
    public static ICommand Make(PatternDocument doc, int pieceId, Vec2 at, double seamMm)
    {
        if (PieceEntity.ValidateSeam(seamMm) is { } error) throw new ArgumentException(error);
        if (LoopAt(doc, pieceId, at) is not { } lines)
            throw new ArgumentException("Ahí no hay una línea cerrada: dibuja dentro de la pieza el borde del hueco, sin dejar puntas sueltas.");
        return new ApplyEditCommand("Hueco", d => Batch(d, pieceId, lines, seamMm));
    }

    /// <summary>Las mismas líneas, con otro margen.</summary>
    public static ICommand SetSeam(PatternDocument doc, int pieceId, int lineId, double seamMm)
    {
        if (PieceEntity.ValidateSeam(seamMm) is { } error) throw new ArgumentException(error);
        if (doc.WholeHolesOf(doc.PieceOf(pieceId)).FirstOrDefault(h => h.LineIds.Contains(lineId)) is not { } hole) throw new ArgumentException("Esa línea no cierra ningún hueco.");
        return new ApplyEditCommand("Margen del hueco", d => Batch(d, pieceId, [.. hole.LineIds.Where(d.PieceOf(pieceId).UsesInternal)], seamMm));
    }

    /// <summary>Deja de ser un hueco: sus líneas se quedan como líneas de dentro normales.</summary>
    public static ICommand Remove(PatternDocument doc, int pieceId, Vec2 at)
    {
        if (At(doc, pieceId, at) is not { } hole) throw new ArgumentException("Ahí no hay ningún hueco.");
        return new ApplyEditCommand("Quitar hueco", d =>
        {
            var piece = d.PieceOf(pieceId);
            var own = hole.LineIds.Where(piece.UsesInternal).ToHashSet();
            var batch = new EditBatch();
            foreach (var id in own) batch.ReplacedLines.Add(d.LineOf(id).WithLabel(null));
            batch.ReplacedPieces.Add(piece.WithStyle(piece.Style with { HoleSeams = [.. piece.Style.HoleSeams.Where(s => !own.Contains(s.LineId))] }));
            return batch;
        });
    }

    private static EditBatch Batch(PatternDocument d, int pieceId, IReadOnlyList<int> lines, double seamMm)
    {
        var piece = d.PieceOf(pieceId);
        var batch = new EditBatch();
        foreach (var id in lines)
            if (d.LineOf(id) is var line && line.Label != LineLabels.Hole) batch.ReplacedLines.Add(line.WithLabel(LineLabels.Hole));
        var internals = piece.Internals.Concat(lines.Where(id => !piece.UsesInternal(id)).Select(id => new InternalLine(id, false))).ToArray();
        batch.ReplacedPieces.Add(piece.WithInternals(internals).WithStyle(piece.Style with
        {
            HoleSeams = [.. piece.Style.HoleSeams.Where(s => !lines.Contains(s.LineId)), .. seamMm > 0 ? lines.Select(id => new HoleSeam(id, seamMm)) : []],
        }));
        // Se prueba antes: en todas las tallas tiene que caber.
        var copy = d.CloneForPreview();
        new ApplyEditCommand("", _ => batch).Do(copy);
        for (var k = 0; k < copy.Sizes.Count; k++)
        {
            var sized = copy.ForSize(k);
            if (sized.WholeHolesOf(sized.PieceOf(pieceId)).FirstOrDefault(h => h.LineIds.Contains(lines[0])) is not { } hole)
                throw new ArgumentException("Esas líneas no cierran un hueco.");
            if (hole.Problem is { } why) throw new ArgumentException(copy.Sizes.Count > 1 && k != copy.Sizes.BaseIndex ? $"{why.TrimEnd('.')} en la talla {copy.Sizes.Names[k]}." : why);
        }
        return batch;
    }
}
