using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.32: cerrar (doblar) una pinza y volver a abrirla.</summary>
public static partial class Darts
{
    /// <summary>
    /// Cierra la pinza: sale del contorno y queda dibujada por dentro. En su lugar, el contorno lleva el pico que deja la tela
    /// doblada hacia la pata <paramref name="press"/>. Si se piden, se ponen la línea de doblez, el taladro y los piquetes.
    /// </summary>
    public static ICommand Fold(PatternDocument doc, int pieceId, int dartIndex, DartPress press, bool foldLine, bool drill, bool notches, int notchType)
    {
        if (Uneven(doc, doc.PieceOf(pieceId), DartAt(doc, doc.PieceOf(pieceId), dartIndex)))
            return new SequenceCommand("Cerrar pinza", d => Even(d, pieceId, dartIndex), d => Fold(d, pieceId, dartIndex, press, foldLine, drill, notches, notchType));
        CapPeak(doc, pieceId, dartIndex, press);
        return new ApplyEditCommand("Cerrar pinza", d =>
        {
            var (piece, dart, peak) = CapPeak(d, pieceId, dartIndex, press);
            var batch = new EditBatch();
            var clean = DropCap(batch, d, piece, dart);
            var apex = d.PointOf(dart.ApexPointId).Position;
            var mouthA = d.LineOf(dart.LegALineId).PointIds.Single(q => q != dart.ApexPointId);
            var mouthB = d.LineOf(dart.LegBLineId).PointIds.Single(q => q != dart.ApexPointId);
            var peakId = batch.NewId(d);
            batch.AddedPoints.Add((peakId, peak, AverageGrade(d.PointOf(mouthA).Grade, d.PointOf(mouthB).Grade)));
            var toPeak = new LineEntity(batch.NewId(d), [mouthA, peakId], LineKind.Straight, null);
            var fromPeak = new LineEntity(batch.NewId(d), [peakId, mouthB], LineKind.Straight, null);
            batch.AddedLines.Add(toPeak);
            batch.AddedLines.Add(fromPeak);

            var edges = piece.Edges.ToArray();
            edges[piece.EdgeIndexOf(dart.LegALineId)] = new PieceEdge(toPeak.Id, false);
            edges[piece.EdgeIndexOf(dart.LegBLineId)] = new PieceEdge(fromPeak.Id, false);

            // La pata hacia la que se dobla va la primera: así al abrirla se sabe cuál era.
            var (first, second) = press == DartPress.TowardA ? (dart.LegALineId, dart.LegBLineId) : (dart.LegBLineId, dart.LegALineId);
            var internals = new List<InternalLine>(clean.Internals) { new(first, false), new(second, false) };
            if (foldLine)
            {
                var fold = new LineEntity(batch.NewId(d), [dart.ApexPointId, peakId], LineKind.Straight, null);
                batch.AddedLines.Add(fold);
                internals.Add(new InternalLine(fold.Id, false));
            }

            var legs = new[] { dart.LegALineId, dart.LegBLineId };
            var marks = piece.Notches.Where(x => !legs.Contains(x.LineId)).ToList();
            if (notches)
            {
                marks.Add(new Notch(toPeak.Id, 0, Type: notchType));
                marks.Add(new Notch(fromPeak.Id, peak.DistanceTo(d.PointOf(mouthB).Position), Type: notchType));
            }
            var own = piece.Drills.Where(x => x.Position.DistanceTo(apex) <= OwnDrillMm).ToArray();
            Drill[] drills = drill
                ? own.Length > 0 ? [.. piece.Drills] : [.. piece.Drills, new Drill(apex, DrillDiameterMm)]
                : piece.Drills.Except(own).ToArray();
            batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, piece.SeamMm, marks, piece.GrainStart, piece.GrainEnd,
                internals, drills, piece.Annotations, piece.Darts.Where(x => x != dart).ToArray(), piece.Pleats, piece.Gathers));
            return batch;
        });
    }

    /// <summary>Pinza cerrada: el pico del contorno (sus dos tramos), sus patas por dentro y la línea de doblez si la tiene.</summary>
    public sealed record FoldedDart(int EdgeIndex, int PeakPointId, int ApexPointId, int LegALineId, int LegBLineId, int? FoldLineId, DartPress Press);

    /// <summary>Pinzas cerradas de la pieza.</summary>
    public static IReadOnlyList<FoldedDart> FoldedDarts(PatternDocument doc, PieceEntity piece)
    {
        var list = new List<FoldedDart>();
        var directed = PieceOpen.Directed(doc, piece);
        var inside = piece.Internals.Select(x => doc.LineOf(x.LineId)).ToArray();
        bool Simple(LineEntity l) => l.Kind == LineKind.Straight && l.PointIds.Count == 2;
        int Other(LineEntity l, int id) => l.StartPointId == id ? l.EndPointId : l.StartPointId;
        for (var i = 0; i < directed.Length; i++)
        {
            var (a, b) = (directed[i], directed[(i + 1) % directed.Length]);
            if (!Simple(doc.LineOf(a.Edge.LineId)) || !Simple(doc.LineOf(b.Edge.LineId))) continue;
            // Las patas de una pinza abierta con su salida dibujada se parecen, pero esa ya está abierta.
            if (piece.Darts.Any(x => x.LegALineId == a.Edge.LineId)) continue;
            foreach (var legA in inside.Where(l => Simple(l) && l.Uses(a.From)))
            {
                var apex = Other(legA, a.From);
                if (apex == a.To || apex == b.To) continue;
                if (inside.FirstOrDefault(l => Simple(l) && l.Uses(b.To) && l.Uses(apex)) is not { } legB) continue;
                var fold = inside.FirstOrDefault(l => Simple(l) && l.Uses(apex) && l.Uses(a.To));
                list.Add(new FoldedDart(i, a.To, apex, legA.Id, legB.Id, fold?.Id,
                    Array.IndexOf(inside, legA) < Array.IndexOf(inside, legB) ? DartPress.TowardA : DartPress.TowardB));
                break;
            }
        }
        return list;
    }

    /// <summary>La pinza cerrada más cercana a ese sitio y a qué distancia está, o null.</summary>
    public static (FoldedDart Dart, double Distance)? FoldedNear(PatternDocument doc, PieceEntity piece, Vec2 near)
    {
        (FoldedDart, double)? best = null;
        foreach (var f in FoldedDarts(doc, piece))
        {
            var n = piece.Edges.Count;
            var distance = new[] { f.LegALineId, f.LegBLineId, piece.Edges[f.EdgeIndex].LineId, piece.Edges[(f.EdgeIndex + 1) % n].LineId }
                .Min(id => Polyline.Closest(doc.LinePolyline(doc.LineOf(id)), near).Distance);
            if (best is null || distance < best.Value.Item2) best = (f, distance);
        }
        return best;
    }

    /// <summary>
    /// Abre la pinza cerrada más cercana a <paramref name="near"/>: sus patas vuelven al contorno y se quitan el pico, el doblez y,
    /// si se pide, el taladro.
    /// </summary>
    public static ICommand Unfold(PatternDocument doc, int pieceId, Vec2 near, bool dropDrill = false)
    {
        const string none = "Ahí no hay ninguna pinza cerrada.";
        if (FoldedNear(doc, doc.PieceOf(pieceId), near) is null) throw new ArgumentException(none);
        return new SequenceCommand("Abrir pinza",
            _ => new ApplyEditCommand("Abrir pinza", d =>
            {
                var piece = d.PieceOf(pieceId);
                var f = FoldedNear(d, piece, near)?.Dart ?? throw new ArgumentException(none);
                var second = (f.EdgeIndex + 1) % piece.Edges.Count;
                var gone = new[] { piece.Edges[f.EdgeIndex].LineId, piece.Edges[second].LineId };
                var (legA, legB) = (d.LineOf(f.LegALineId), d.LineOf(f.LegBLineId));
                var batch = new EditBatch();
                foreach (var id in gone) batch.RemovedLines.Add(id);
                if (f.FoldLineId is int fold) batch.RemovedLines.Add(fold);
                if (!d.Lines.Any(l => !batch.RemovedLines.Contains(l.Id) && l.Uses(f.PeakPointId))) batch.RemovedPoints.Add(f.PeakPointId);

                var edges = piece.Edges.ToArray();
                edges[f.EdgeIndex] = new PieceEdge(legA.Id, legA.StartPointId == f.ApexPointId);
                edges[second] = new PieceEdge(legB.Id, legB.StartPointId != f.ApexPointId);
                var notches = piece.Notches.Where(x => !gone.Contains(x.LineId)).ToList();
                foreach (var (leg, old) in new[] { (legA, gone[0]), (legB, gone[1]) })
                    if (piece.Notches.Where(x => x.LineId == old).Take(1).ToArray() is [var mark])
                        notches.Add(new Notch(leg.Id, leg.StartPointId == f.ApexPointId ? d.LineLength(leg) : 0, Type: mark.Type));
                var apex = d.PointOf(f.ApexPointId).Position;
                var inner = new[] { legA.Id, legB.Id, f.FoldLineId ?? 0 };
                batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, piece.SeamMm, notches, piece.GrainStart, piece.GrainEnd,
                    piece.Internals.Where(x => !inner.Contains(x.LineId)).ToArray(),
                    dropDrill ? piece.Drills.Where(x => x.Position.DistanceTo(apex) > OwnDrillMm).ToArray() : piece.Drills,
                    piece.Annotations, [.. piece.Darts, new Dart(f.ApexPointId, legA.Id, legB.Id, f.Press)], piece.Pleats, piece.Gathers));
                return batch;
            }),
            _ => new CheckDart(pieceId));
    }
}
