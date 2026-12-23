using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Reemplazar o intercambiar una parte del contorno por líneas de dentro, y recortar lo que se sale (0.30).</summary>
public static class ContourSwap
{
    /// <summary>
    /// Las líneas elegidas (seguidas) pasan a ser el contorno en lugar de la parte más cercana a <paramref name="replaceAt"/>.
    /// Si no llegan al contorno, se alargan; si se pasan, se recortan. Las viejas se borran o, con
    /// <paramref name="keepOld"/>, se quedan como líneas internas.
    /// </summary>
    public static ICommand Replace(PatternDocument doc, int pieceId, IReadOnlyList<int> lineIds, Vec2 replaceAt, bool keepOld)
    {
        var piece = doc.PieceOf(pieceId);
        if (lineIds.Count == 0) throw new ArgumentException("Elige la línea de dentro que será el contorno.");
        if (lineIds.Any(piece.UsesLine)) throw new ArgumentException("Esa línea ya es del contorno: elige una de dentro.");
        if (doc.Pieces.FirstOrDefault(p => lineIds.Any(p.UsesLine)) is { } other) throw new ArgumentException($"Esa línea es del contorno de «{other.Name}».");
        var (lines, reversed) = lineIds.Count == 1 ? ([doc.LineOf(lineIds[0])], [false]) : LineEdits.Chain(doc, lineIds);

        var polys = lines.Select((l, i) => reversed[i] ? doc.LinePolyline(l).Reverse().ToArray() : doc.LinePolyline(l)).ToArray();
        var lengths = polys.Select(Polyline.Length).ToArray();
        var chain = polys.SelectMany((p, i) => i == 0 ? p : p.Skip(1)).ToArray();
        var contour = Closed(doc, piece);
        var (a, b) = Reach(chain, contour);
        var (start, end) = (PointAt(chain, a), PointAt(chain, b));
        if (start.DistanceTo(end) <= LineEdits.SameSpotMm) throw new ArgumentException("La línea tiene que llegar al contorno por dos sitios distintos.");
        if (a > lengths[0] - LineEdits.SameSpotMm || b < lengths.Sum() - lengths[^1] + LineEdits.SameSpotMm)
            throw new ArgumentException("Alguna de esas líneas queda entera fuera de la pieza: no la elijas.");

        return new SequenceCommand(keepOld ? "Intercambiar línea" : "Reemplazar línea",
            d => SplitContour(d, pieceId, start),
            d => SplitContour(d, pieceId, end),
            d => new ApplyEditCommand("", dd => SwapBatch(dd, pieceId, lines, reversed, lengths, a, b, start, end, replaceAt, keepOld)));
    }

    private static EditBatch SwapBatch(PatternDocument d, int pieceId, LineEntity[] lines, bool[] reversed, double[] lengths,
        double a, double b, Vec2 start, Vec2 end, Vec2 replaceAt, bool keepOld)
    {
        var p = d.PieceOf(pieceId);
        var n = p.Edges.Count;
        int From(PieceEdge e) => e.Reversed ? d.LineOf(e.LineId).EndPointId : d.LineOf(e.LineId).StartPointId;
        int At(Vec2 at) => Enumerable.Range(0, n).MinBy(i => d.PointOf(From(p.Edges[i])).Position.DistanceTo(at));
        var (iStart, iEnd) = (At(start), At(end));
        if (iStart == iEnd) throw new ArgumentException("La línea tiene que llegar al contorno por dos sitios distintos.");
        var (startId, endId) = (From(p.Edges[iStart]), From(p.Edges[iEnd]));

        var batch = new EditBatch();
        var before = lengths.Sum() - lengths[^1];
        for (var i = 0; i < lines.Length; i++)
        {
            var isFirst = i == 0;
            var isLast = i == lines.Length - 1;
            if (!isFirst && !isLast) continue;
            var (from, to) = (isFirst ? a : 0, isLast ? b - before : lengths[i]);
            var (s, e) = (isFirst ? startId : (int?)null, isLast ? endId : (int?)null);
            if (reversed[i]) LineRecut.Between(d, batch, lines[i], lengths[i] - to, lengths[i] - from, e, s);
            else LineRecut.Between(d, batch, lines[i], from, to, s, e);
        }

        int[] Arc(int first, int stop) => [.. Enumerable.Range(0, (stop - first + n) % n).Select(k => (first + k) % n)];
        double Near(int[] arc) => arc.Min(i => Polyline.Closest(d.LinePolyline(d.LineOf(p.Edges[i].LineId)), replaceAt).Distance);
        var (forward, back) = (Arc(iStart, iEnd), Arc(iEnd, iStart));
        var replacesForward = Near(forward) <= Near(back);
        var (old, kept) = replacesForward ? (forward, back) : (back, forward);
        var fresh = lines.Select((l, i) => new PieceEdge(l.Id, reversed[i])).ToArray();
        if (!replacesForward) fresh = [.. fresh.Reverse().Select(x => x with { Reversed = !x.Reversed })];
        var seam = p.SeamMm[old[0]];
        var gone = old.Select(i => p.Edges[i].LineId).ToHashSet();
        var mine = lines.Select(l => l.Id).ToHashSet();
        var internals = p.Internals.Where(x => !mine.Contains(x.LineId)).ToList();
        if (keepOld) internals.AddRange(gone.Select(id => new InternalLine(id, false)));
        else
            foreach (var id in gone)
                if (!d.Pieces.Any(o => o.Id != pieceId && (o.UsesLine(id) || o.UsesInternal(id)))) batch.RemovedLines.Add(id);
        var lost = p.Notches.Count(x => gone.Contains(x.LineId));
        LineRecut.Put(batch, LineRecut.WithContour(p, [.. fresh, .. kept.Select(i => p.Edges[i])], [.. fresh.Select(_ => seam), .. kept.Select(i => p.SeamMm[i])],
            [.. p.Notches.Where(x => !gone.Contains(x.LineId))], internals));
        LineRecut.DropUnused(d, batch, lines.SelectMany(l => l.PointIds).Concat(gone.SelectMany(id => d.LineOf(id).PointIds)).Distinct());
        if (lost > 0) batch.Note = lost == 1 ? "El piquete de la línea vieja se ha quitado." : $"Los {lost} piquetes de la línea vieja se han quitado.";
        return batch;
    }

    private static IReadOnlyList<Vec2> Closed(PatternDocument doc, PieceEntity piece)
    {
        var sew = doc.PieceSewLine(piece);
        return sew[0].NearlyEquals(sew[^1]) ? sew : [.. sew, sew[0]];
    }

    private static Vec2 PointAt(IReadOnlyList<Vec2> poly, double along)
    {
        var length = Polyline.Length(poly);
        return along < 0 ? poly[0] + Polyline.AtDistance(poly, 0).Tangent * along
            : along > length ? poly[^1] + Polyline.AtDistance(poly, length).Tangent * (along - length)
            : Polyline.AtDistance(poly, along).Point;
    }

    /// <summary>Desde dónde y hasta dónde va la cadena para que sus dos extremos caigan justo en el contorno.</summary>
    private static (double A, double B) Reach(IReadOnlyList<Vec2> chain, IReadOnlyList<Vec2> contour)
    {
        const double touch = 0.05;
        var length = Polyline.Length(chain);
        var crossings = Polyline.Intersections(chain, contour).Select(h => Polyline.Closest(chain, h).Along).Order().ToArray();
        double End(Vec2 tip, Vec2 outward, bool atStart)
        {
            if (Polyline.Closest(contour, tip).Distance <= touch) return atStart ? 0 : length;
            if (Polygon.Contains(contour, tip))
            {
                Vec2[] ray = [tip, tip + outward * LineRecut.Far];
                var hits = Polyline.Intersections(ray, contour);
                if (hits.Count == 0) throw new ArgumentException("Esa línea no llega al contorno ni alargándola.");
                var d = hits.Min(h => h.DistanceTo(tip));
                return atStart ? -d : length + d;
            }
            if (crossings.Length == 0) throw new ArgumentException("Esa línea no toca la pieza.");
            return atStart ? crossings[0] : crossings[^1];
        }
        var a = End(chain[0], Polyline.AtDistance(chain, 0).Tangent * -1, true);
        var b = End(chain[^1], Polyline.AtDistance(chain, length).Tangent, false);
        if (b - a <= LineEdits.SameSpotMm) throw new ArgumentException("La línea tiene que cruzar la pieza de un lado a otro.");
        return (a, b);
    }

    /// <summary>Parte el tramo del contorno que pasa por ahí (nada si ya hay una unión de tramos).</summary>
    private static ICommand SplitContour(PatternDocument d, int pieceId, Vec2 at)
    {
        var lineId = d.PieceOf(pieceId).Edges.Select(e => e.LineId).MinBy(id => Polyline.Closest(d.LinePolyline(d.LineOf(id)), at).Distance);
        var poly = d.LinePolyline(d.LineOf(lineId));
        var along = Polyline.Closest(poly, at).Along;
        return along <= 0.05 || along >= Polyline.Length(poly) - 0.05 ? new ApplyEditCommand("", _ => new EditBatch()) : LineEdits.Split(d, lineId, true, along);
    }

    /// <summary>Recorta de una vez todas las líneas de dentro de la pieza que se salen de ella (0.49). De cada una se queda el trozo de dentro más largo.</summary>
    public static ICommand ClipAll(PatternDocument doc, int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        var ring = doc.PieceSewLine(piece);
        var contour = Closed(doc, piece);
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var inner in piece.Internals)
        {
            var poly = doc.LinePolyline(doc.LineOf(inner.LineId));
            var length = Polyline.Length(poly);
            double[] cuts = [0, .. Polyline.Intersections(poly, contour).Select(h => Polyline.Closest(poly, h).Along).Where(x => x > LineEdits.SameSpotMm && x < length - LineEdits.SameSpotMm).Order(), length];
            if (cuts.Length == 2) continue;
            var parts = cuts.Zip(cuts.Skip(1)).Where(p => p.Second - p.First > LineEdits.SameSpotMm).Select(p => (Length: p.Second - p.First, Middle: Polyline.AtDistance(poly, (p.First + p.Second) / 2).Point)).ToArray();
            // Si por los dos lados del cruce está dentro, solo toca el borde.
            var inside = parts.Where(p => Polygon.Contains(ring, p.Middle)).ToArray();
            if (inside.Length == 0 || inside.Length == parts.Length) continue;
            var keep = inside.MaxBy(p => p.Length).Middle;
            steps.Add(d => Clip(d, inner.LineId, keep));
        }
        if (steps.Count == 0) throw new ArgumentException($"Ninguna línea de dentro se sale de «{piece.Name}».");
        return new SequenceCommand("Recortar líneas", [.. steps]);
    }

    /// <summary>Recorta una línea de dentro por donde cruza el contorno y se queda con el trozo de <paramref name="keep"/>.</summary>
    public static ApplyEditCommand Clip(PatternDocument doc, int lineId, Vec2 keep)
    {
        doc.LineOf(lineId);
        if (doc.Pieces.FirstOrDefault(p => p.UsesLine(lineId)) is { } owner)
            throw new ArgumentException($"Esa línea es del contorno de «{owner.Name}»: solo se recortan las de dentro.");
        return new ApplyEditCommand("Recortar línea", d =>
        {
            var line = d.LineOf(lineId);
            var poly = d.LinePolyline(line);
            var length = Polyline.Length(poly);
            double[] Cuts(PieceEntity p) => [.. Polyline.Intersections(poly, Closed(d, p)).Select(h => Polyline.Closest(poly, h).Along)
                .Where(x => x > LineEdits.SameSpotMm && x < length - LineEdits.SameSpotMm)];
            var own = d.PiecesOnTable.Where(p => p.UsesInternal(lineId)).ToArray();
            var cuts = (own.Length > 0 ? own : d.PiecesOnTable).Select(Cuts).FirstOrDefault(c => c.Length > 0)
                ?? throw new ArgumentException("Esa línea no se sale de ninguna pieza: no hay nada que recortar.");
            var at = Polyline.Closest(poly, keep).Along;
            var batch = new EditBatch();
            LineRecut.Between(d, batch, line, cuts.Where(c => c <= at).DefaultIfEmpty(0).Max(), cuts.Where(c => c > at).DefaultIfEmpty(length).Min());
            LineRecut.DropUnused(d, batch, line.PointIds);
            return batch;
        });
    }
}
