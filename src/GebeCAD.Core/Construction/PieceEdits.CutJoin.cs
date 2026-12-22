using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class PieceEdits
{
    private const double Near = LineEdits.SameSpotMm;

    /// <summary>Una parte con menos tela que esto no es una parte (mm²).</summary>
    private const double MinPartMm2 = 25;

    /// <summary>
    /// Corta la pieza en dos por una línea que la atraviesa de lado a lado. Las líneas del contorno y la
    /// de corte se parten en los cruces; el tramo de corte lleva el margen <paramref name="seamMm"/>.
    /// </summary>
    public static SequenceCommand Cut(PatternDocument doc, int pieceId, int cutLineId, double seamMm)
    {
        var piece = doc.PieceOf(pieceId);
        if (PieceEntity.ValidateSeam(seamMm) is { } seamError) throw new ArgumentException(seamError);
        if (piece.UsesLine(cutLineId)) throw new ArgumentException("La línea de corte no puede ser del contorno de la pieza.");
        var cutPoly = doc.LinePolyline(doc.LineOf(cutLineId));
        var sew = doc.PieceSewLine(piece).ToList();
        if (!sew[0].NearlyEquals(sew[^1])) sew.Add(sew[0]);
        var hits = new List<Vec2>();
        foreach (var h in Polyline.Intersections(cutPoly, sew))
            if (!hits.Any(x => x.DistanceTo(h) <= Near)) hits.Add(h);
        if (hits.Count != 2) throw new ArgumentException("La línea tiene que atravesar la pieza de lado a lado (cortar el contorno en dos sitios).");
        hits = hits.OrderBy(h => Polyline.Closest(cutPoly, h).Along).ToList();
        var (p1, p2) = (hits[0], hits[1]);

        ICommand? cutAtFirst = null;
        return new SequenceCommand("Cortar pieza",
            d => SplitContourAt(d, pieceId, p1),
            d => SplitContourAt(d, pieceId, p2),
            d => cutAtFirst = SplitLineAt(d, cutLineId, p1),
            d => SplitLineAt(d, LineContaining(d, CutParts(cutLineId, cutAtFirst), p2), p2),
            d => BuildCut(d, pieceId, p1, p2, seamMm));
    }

    private static IEnumerable<int> CutParts(int cutLineId, ICommand? split) =>
        split is ApplyEditCommand { Batch: { } b } ? [cutLineId, .. b.AddedLines.Select(l => l.Id)] : [cutLineId];

    private static int LineContaining(PatternDocument doc, IEnumerable<int> candidates, Vec2 p) =>
        candidates.Where(id => doc.FindLine(id) is not null)
            .MinBy(id => Polyline.Closest(doc.LinePolyline(doc.LineOf(id)), p).Distance);

    private static ICommand Nothing() => new ApplyEditCommand("", _ => new EditBatch());

    /// <summary>Parte la línea del contorno que pasa por <paramref name="p"/> (si no hay ya un punto ahí).</summary>
    internal static ICommand SplitContourAt(PatternDocument doc, int pieceId, Vec2 p)
    {
        var piece = doc.PieceOf(pieceId);
        var lineId = LineContaining(doc, piece.Edges.Select(e => e.LineId), p);
        return SplitLineAt(doc, lineId, p);
    }

    internal static ICommand SplitLineAt(PatternDocument doc, int lineId, Vec2 p)
    {
        var line = doc.LineOf(lineId);
        var poly = doc.LinePolyline(line);
        var along = Polyline.Closest(poly, p).Along;
        var length = Polyline.Length(poly);
        if (along <= Near || along >= length - Near) return Nothing();
        // Si ya hay un punto intermedio justo ahí, se corta por él.
        var existing = line.PointIds.Skip(1).Take(line.PointIds.Count - 2).FirstOrDefault(id => doc.PointOf(id).Position.DistanceTo(p) <= Near);
        return existing != 0 ? LineEdits.SplitAtPoint(doc, lineId, existing) : LineEdits.Split(doc, lineId, true, along);
    }

    internal static ApplyEditCommand BuildCut(PatternDocument doc, int pieceId, Vec2 p1, Vec2 p2, double seamMm, int? cutLineId = null) =>
        new("Cortar pieza", d =>
        {
            var piece = d.PieceOf(pieceId);
            var directed = piece.Edges.Select(e =>
            {
                var l = d.LineOf(e.LineId);
                return (Edge: e, From: e.Reversed ? l.EndPointId : l.StartPointId, To: e.Reversed ? l.StartPointId : l.EndPointId);
            }).ToArray();
            int PointAt(Vec2 p) => directed.Select(x => x.From).First(id => d.PointOf(id).Position.DistanceTo(p) <= Near);
            var a = PointAt(p1);
            var b = PointAt(p2);
            bool At(int pointId, Vec2 p) => d.PointOf(pointId).Position.DistanceTo(p) <= Near;
            var found = (cutLineId is int known ? d.LineOf(known) : null) ?? d.Lines.FirstOrDefault(l => !piece.UsesLine(l.Id)
                && ((At(l.StartPointId, p1) && At(l.EndPointId, p2)) || (At(l.StartPointId, p2) && At(l.EndPointId, p1))))
                ?? throw new ArgumentException("No se ha encontrado el tramo de corte dentro de la pieza.");
            var batch = new EditBatch();
            // El tramo de corte tiene que usar los mismos puntos que el contorno en los cruces.
            var startIsA = At(found.StartPointId, p1);
            var ids = found.PointIds.ToArray();
            var (oldStart, oldEnd) = (ids[0], ids[^1]);
            ids[0] = startIsA ? a : b;
            ids[^1] = startIsA ? b : a;
            var segment = found;
            if (ids[0] != oldStart || ids[^1] != oldEnd)
            {
                segment = found.WithPoints(ids, found.Corners);
                batch.ReplacedLines.Add(segment);
                foreach (var old in new[] { oldStart, oldEnd }.Distinct())
                    if (!ids.Contains(old) && !d.Lines.Any(l => l.Id != found.Id && l.Uses(old))) batch.RemovedPoints.Add(old);
            }
            var n = directed.Length;
            var ia = Array.FindIndex(directed, x => x.From == a);
            var ib = Array.FindIndex(directed, x => x.From == b);

            PieceEntity Part(int from, int to, int closeFrom, int id, string suffix)
            {
                var edges = new List<PieceEdge>();
                var seams = new List<double>();
                for (var i = from; i != to; i = (i + 1) % n)
                {
                    edges.Add(directed[i].Edge);
                    seams.Add(piece.SeamMm[i]);
                }
                edges.Add(new PieceEdge(segment.Id, segment.StartPointId != closeFrom));
                seams.Add(seamMm);
                var lines = edges.Select(e => e.LineId).ToHashSet();
                var name = piece.Name + suffix;
                if (name.Length > PieceEntity.MaxNameLength) name = piece.Name;
                var draft = new PieceEntity(id, name, edges, seams, piece.Notches.Where(nt => lines.Contains(nt.LineId)).ToArray(),
                    piece.GrainStart, piece.GrainEnd);
                var sew = d.PieceSewLine(draft);
                // Un corte que va por encima del borde no parte nada: dejaba una pieza sin tela y un archivo que no se volvía a abrir.
                if (sew.Count < 3 || Math.Abs(Polygon.SignedArea(sew)) < MinPartMm2) throw new ArgumentException("El corte va por el borde de la pieza: tiene que pasar por dentro.");
                var internals = piece.Internals.Where(i =>
                {
                    if (i.LineId == segment.Id) return false;
                    var poly = d.LinePolyline(d.LineOf(i.LineId));
                    return Polygon.Contains(sew, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point);
                }).ToArray();
                // El hilo conserva su dirección y se centra en la parte.
                var center = new Vec2((sew.Min(p => p.X) + sew.Max(p => p.X)) / 2, (sew.Min(p => p.Y) + sew.Max(p => p.Y)) / 2);
                var half = (piece.GrainEnd - piece.GrainStart) * 0.5;
                // Taladros y textos van a la parte en la que caen.
                var drills = piece.Drills.Where(x => Polygon.Contains(sew, x.Position)).ToArray();
                var notes = piece.Annotations.Where(x => Polygon.Contains(sew, x.Position)).ToArray();
                return draft.WithInternals(internals).WithGrain(center - half, center + half).WithDrills(drills).WithAnnotations(notes).WithDarts(piece.Darts).WithPleats(piece.Pleats).WithGathers(piece.Gathers).WithStyle(piece.Style);
            }

            batch.RemovedPieces.Add(piece.Id);
            batch.AddedPieces.Add(Part(ia, ib, b, batch.NewId(d), "-1"));
            batch.AddedPieces.Add(Part(ib, ia, a, batch.NewId(d), "-2"));
            return batch;
        });

    /// <summary>
    /// Une dos piezas que comparten una o varias líneas seguidas del contorno. La pieza resultante
    /// conserva el nombre y el hilo de la primera; las líneas compartidas quedan como internas.
    /// </summary>
    public static ICommand Join(PatternDocument doc, int firstPieceId, int secondPieceId, bool keepLine = true)
    {
        if (firstPieceId == secondPieceId) throw new ArgumentException("Elige dos piezas distintas.");
        var a = doc.PieceOf(firstPieceId);
        var b = doc.PieceOf(secondPieceId);
        if (a.Edges.Any(e => b.UsesLine(e.LineId)))
        {
            JoinBatch(doc, firstPieceId, secondPieceId);
            return new ApplyEditCommand("Unir piezas", d => JoinBatch(d, firstPieceId, secondPieceId, keepLine));
        }
        // No comparten línea, pero un lado puede coincidir en el sitio (piezas cortadas y movidas): se suelda primero.
        WeldBatch(doc, firstPieceId, secondPieceId);
        return new SequenceCommand("Unir piezas",
            _ => new ApplyEditCommand("Unir piezas", d => WeldBatch(d, firstPieceId, secondPieceId)),
            _ => new ApplyEditCommand("Unir piezas", d => JoinBatch(d, firstPieceId, secondPieceId, keepLine)));
    }

    /// <summary>Distancia hasta la que dos lados se consideran el mismo (mm).</summary>
    private const double WeldMm = 0.5;

    /// <summary>
    /// Los tramos de la segunda pieza que coinciden en el sitio con uno de la primera pasan a usar la línea y los
    /// puntos de la primera; los suyos se borran.
    /// </summary>
    internal static EditBatch WeldBatch(PatternDocument doc, int firstPieceId, int secondPieceId, (int First, int Second)? only = null)
    {
        var a = doc.PieceOf(firstPieceId);
        var b = doc.PieceOf(secondPieceId);
        var pointMap = new Dictionary<int, int>();
        var lineMap = new Dictionary<int, (int LineId, bool Flip)>();
        foreach (var eb in b.Edges)
        {
            var lb = doc.LineOf(eb.LineId);
            if (only is { } pair && pair.Second != lb.Id) continue;
            if (doc.Pieces.Any(p => p.Id != b.Id && (p.UsesLine(lb.Id) || p.UsesInternal(lb.Id)))) continue;
            var pb = doc.LinePolyline(lb);
            var lengthB = Polyline.Length(pb);
            var midB = Polyline.AtDistance(pb, lengthB / 2).Point;
            foreach (var ea in a.Edges)
            {
                var la = doc.LineOf(ea.LineId);
                if (only is { } wanted && wanted.First != la.Id) continue;
                var pa = doc.LinePolyline(la);
                var same = pa[0].DistanceTo(pb[0]) <= WeldMm && pa[^1].DistanceTo(pb[^1]) <= WeldMm;
                var flip = pa[0].DistanceTo(pb[^1]) <= WeldMm && pa[^1].DistanceTo(pb[0]) <= WeldMm;
                // Elegidas a mano: se unen aunque su forma no sea la misma (manda la de la primera).
                if (only is not null) same = pa[0].DistanceTo(pb[0]) + pa[^1].DistanceTo(pb[^1]) <= pa[0].DistanceTo(pb[^1]) + pa[^1].DistanceTo(pb[0]);
                else if (!same && !flip) continue;
                if (only is null && (Math.Abs(Polyline.Length(pa) - lengthB) > WeldMm || Polyline.Closest(pa, midB).Distance > WeldMm)) continue;
                lineMap[lb.Id] = (la.Id, !same);
                pointMap[lb.StartPointId] = same ? la.StartPointId : la.EndPointId;
                pointMap[lb.EndPointId] = same ? la.EndPointId : la.StartPointId;
                break;
            }
        }
        if (lineMap.Count == 0)
            throw new ArgumentException("Las piezas no comparten ningún lado. Colócalas con «Colocar y girar» (punto con punto y línea con línea) para que un lado coincida, y vuelve a unirlas.");

        var batch = new EditBatch();
        foreach (var l in doc.Lines)
        {
            if (lineMap.ContainsKey(l.Id) || !l.PointIds.Any(pointMap.ContainsKey)) continue;
            batch.ReplacedLines.Add(l.WithPoints(l.PointIds.Select(x => pointMap.GetValueOrDefault(x, x)).ToArray(), l.Corners));
        }
        foreach (var id in lineMap.Keys) batch.RemovedLines.Add(id);
        foreach (var (from, to) in pointMap)
            if (from != to && !batch.RemovedPoints.Contains(from)) batch.RemovedPoints.Add(from);
        int L(int id) => lineMap.TryGetValue(id, out var m) ? m.LineId : id;
        int P(int id) => pointMap.GetValueOrDefault(id, id);
        batch.ReplacedPieces.Add(new PieceEntity(b.Id, b.Name,
            b.Edges.Select(e => lineMap.TryGetValue(e.LineId, out var m) ? new PieceEdge(m.LineId, e.Reversed != m.Flip) : e).ToArray(),
            b.SeamMm,
            b.Notches.Select(nt => lineMap.TryGetValue(nt.LineId, out var m)
                ? nt with { LineId = m.LineId, AlongMm = m.Flip ? doc.LineLength(doc.LineOf(nt.LineId)) - nt.AlongMm : nt.AlongMm }
                : nt).ToArray(),
            b.GrainStart, b.GrainEnd, b.Internals, b.Drills, b.Annotations,
            b.Darts.Select(dt => dt with { ApexPointId = P(dt.ApexPointId), LegALineId = L(dt.LegALineId), LegBLineId = L(dt.LegBLineId) }).ToArray(),
            b.Pleats,
            b.Gathers.Select(g => g with { StartPointId = P(g.StartPointId), EndPointId = P(g.EndPointId) }).ToArray(), b.Style.Mapped(P, L)));
        return batch;
    }

    internal static EditBatch JoinBatch(PatternDocument doc, int firstPieceId, int secondPieceId, bool keepLine = true)
    {
        var a = doc.PieceOf(firstPieceId);
        var b = doc.PieceOf(secondPieceId);
        var shared = a.Edges.Select(e => e.LineId).Where(b.UsesLine).ToHashSet();
        if (shared.Count == 0) throw new ArgumentException("Las piezas no comparten ninguna línea del contorno; colócalas para que compartan un lado.");
        var restA = Rest(doc, a, shared);
        var restB = Rest(doc, b, shared);
        if (restA.Count == 0 || restB.Count == 0) throw new ArgumentException("Una de las piezas quedaría sin contorno.");
        var (fromA, toA) = (restA[0].From, restA[^1].To);
        if (restB[0].From == fromA && restB[^1].To == toA)
            restB = restB.AsEnumerable().Reverse().Select(x => (x.Index, x.Edge with { Reversed = !x.Edge.Reversed }, x.To, x.From)).ToList();
        if (restB[0].From != toA || restB[^1].To != fromA)
            throw new ArgumentException("Las líneas que comparten las piezas no están seguidas.");

        var edges = restA.Select(x => x.Edge).Concat(restB.Select(x => x.Edge)).ToArray();
        var seams = restA.Select(x => a.SeamMm[x.Index]).Concat(restB.Select(x => b.SeamMm[x.Index])).ToArray();
        var notches = a.Notches.Concat(b.Notches).Where(nt => !shared.Contains(nt.LineId)).ToArray();
        var internals = a.Internals.Concat(b.Internals).Concat(keepLine ? shared.Select(id => new InternalLine(id, false)) : [])
            .DistinctBy(i => i.LineId).ToArray();
        var batch = new EditBatch();
        if (!keepLine)
        {
            // La línea de unión desaparece, con los puntos que solo usaba ella.
            var gone = shared.Where(id => !doc.Pieces.Any(p => p.Id != a.Id && p.Id != b.Id && (p.UsesLine(id) || p.UsesInternal(id)))).ToHashSet();
            foreach (var id in gone) batch.RemovedLines.Add(id);
            foreach (var id in gone.SelectMany(id => doc.LineOf(id).PointIds).Distinct())
                if (!doc.Lines.Any(l => !gone.Contains(l.Id) && l.Uses(id))) batch.RemovedPoints.Add(id);
        }
        batch.ReplacedPieces.Add(new PieceEntity(a.Id, a.Name, edges, seams, notches, a.GrainStart, a.GrainEnd, internals,
            [.. a.Drills, .. b.Drills], [.. a.Annotations, .. b.Annotations], [.. a.Darts, .. b.Darts], [.. a.Pleats, .. b.Pleats], [.. a.Gathers, .. b.Gathers], a.Style.Merged(b.Style)));
        batch.RemovedPieces.Add(b.Id);
        return batch;
    }

    /// <summary>Tramos del contorno que no son compartidos, en orden, empezando justo después de los compartidos.</summary>
    private static List<(int Index, PieceEdge Edge, int From, int To)> Rest(PatternDocument doc, PieceEntity piece, HashSet<int> shared)
    {
        var n = piece.Edges.Count;
        var isShared = piece.Edges.Select(e => shared.Contains(e.LineId)).ToArray();
        // Los compartidos tienen que formar un solo bloque seguido.
        var blocks = Enumerable.Range(0, n).Count(i => isShared[i] && !isShared[(i - 1 + n) % n]);
        if (blocks != 1) throw new ArgumentException($"En la pieza «{piece.Name}» las líneas comunes no están seguidas.");
        var start = Enumerable.Range(0, n).First(i => !isShared[i] && isShared[(i - 1 + n) % n]);
        var result = new List<(int, PieceEdge, int, int)>();
        for (var k = 0; k < n; k++)
        {
            var i = (start + k) % n;
            if (isShared[i]) break;
            var e = piece.Edges[i];
            var l = doc.LineOf(e.LineId);
            result.Add((i, e, e.Reversed ? l.EndPointId : l.StartPointId, e.Reversed ? l.StartPointId : l.EndPointId));
        }
        return result;
    }
}
