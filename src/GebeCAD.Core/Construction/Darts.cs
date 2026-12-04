using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pinzas: crear, trasladar y ajustar. Cada operación es un comando deshacible.</summary>
public static class Darts
{
    /// <summary>Largo mínimo de una pinza (mm).</summary>
    public const double MinLengthMm = 10;

    /// <summary>Distancia del taladro de pinza al ápice (mm) y su diámetro.</summary>
    public const double DrillFromApexMm = 10;
    public const double DrillDiameterMm = 3;

    /// <summary>
    /// Pinza nueva: la boca centrada en el sitio del borde más cercano a <paramref name="mouthClick"/> (medida a lo
    /// largo de la línea) y el ápice hacia <paramref name="apexClick"/>, a <paramref name="lengthMm"/> del centro de
    /// la boca (o hasta el clic) menos el retroceso. El tramo de borde de la boca sale del contorno.
    /// </summary>
    public static ICommand Create(PatternDocument doc, int pieceId, int lineId, Vec2 mouthClick, Vec2 apexClick,
        double mouthMm, double? lengthMm, double backoffMm, DartPress press, bool marks)
    {
        var piece = doc.PieceOf(pieceId);
        if (!(mouthMm > 0) || !double.IsFinite(mouthMm)) throw new ArgumentException("Escribe la boca de la pinza (cm).");
        if (!double.IsFinite(backoffMm) || backoffMm < 0) throw new ArgumentException("El retroceso no puede ser negativo.");
        if (!piece.UsesLine(lineId)) throw new ArgumentException("Haz clic en el borde de la pieza.");
        if (doc.Pieces.Any(p => p.Id != pieceId && (p.UsesLine(lineId) || p.UsesInternal(lineId))))
            throw new ArgumentException("Ese borde es de dos piezas: sepáralas antes de poner la pinza.");

        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var length = Polyline.Length(poly);
        var s = Polyline.Closest(poly, mouthClick).Along;
        var (s1, s2) = (s - mouthMm / 2, s + mouthMm / 2);
        if (s1 <= LineEdits.SameSpotMm || s2 >= length - LineEdits.SameSpotMm) throw new ArgumentException("La boca no cabe en ese tramo.");

        var center = Polyline.AtDistance(poly, s).Point;
        var toward = apexClick - center;
        if (toward.Length < 1) throw new ArgumentException("Haz clic en el ápice, dentro de la pieza.");
        var reach = lengthMm ?? toward.Length;
        var final = reach - backoffMm;
        if (!double.IsFinite(final) || final <= MinLengthMm) throw new ArgumentException("La pinza es demasiado corta.");
        var apex = center + toward * (final / toward.Length);

        ICommand? first = null;
        ICommand? second = null;
        int Middle() => ((ApplyEditCommand)first!).Batch!.AddedLines[0].Id;
        return new SequenceCommand("Pinza",
            d => first = LineEdits.Split(d, lineId, true, s1),
            d => second = LineEdits.Split(d, Middle(), true, s2 - s1),
            d => new ApplyEditCommand("Pinza", dd => Open(dd, pieceId, Middle(), apex, press, marks)),
            d => new CheckDart(pieceId));
    }

    public static ICommand Transfer(PatternDocument doc, int pieceId, int dartIndex, int lineId, Vec2 target, double percent) =>
        throw new NotImplementedException();

    /// <summary>Quita del contorno la línea de la boca y pone las dos patas, el ápice y la marca.</summary>
    private static EditBatch Open(PatternDocument d, int pieceId, int mouthLineId, Vec2 apex, DartPress press, bool marks)
    {
        var piece = d.PieceOf(pieceId);
        var mouth = d.LineOf(mouthLineId);
        var index = piece.EdgeIndexOf(mouthLineId);
        var reversed = piece.Edges[index].Reversed;
        var (a, b) = reversed ? (mouth.EndPointId, mouth.StartPointId) : (mouth.StartPointId, mouth.EndPointId);

        var batch = new EditBatch();
        var apexId = batch.NewId(d);
        batch.AddedPoints.Add((apexId, apex, null));
        var legA = new LineEntity(batch.NewId(d), [a, apexId], LineKind.Straight, null);
        var legB = new LineEntity(batch.NewId(d), [apexId, b], LineKind.Straight, null);
        batch.AddedLines.Add(legA);
        batch.AddedLines.Add(legB);
        batch.RemovedLines.Add(mouthLineId);

        var edges = piece.Edges.ToList();
        var seams = piece.SeamMm.ToList();
        edges.RemoveAt(index);
        edges.InsertRange(index, [new PieceEdge(legA.Id, false), new PieceEdge(legB.Id, false)]);
        seams.Insert(index, seams[index]);
        var notches = piece.Notches.Where(n => n.LineId != mouthLineId).ToList();
        var drills = piece.Drills.ToList();
        if (marks)
        {
            var (pa, pb) = (d.PointOf(a).Position, d.PointOf(b).Position);
            notches.Add(new Notch(legA.Id, 0));
            notches.Add(new Notch(legB.Id, apex.DistanceTo(pb)));
            var toMouth = (pa + pb) * 0.5 - apex;
            drills.Add(new Drill(apex + toMouth * (DrillFromApexMm / toMouth.Length), DrillDiameterMm));
        }
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, seams, notches, piece.GrainStart, piece.GrainEnd,
            piece.Internals, drills, piece.Annotations, [.. piece.Darts, new Dart(apexId, legA.Id, legB.Id, press)]));
        return batch;
    }

    /// <summary>Comprueba que la última pinza de la pieza es válida; si no, falla y la operación se deshace.</summary>
    private sealed class CheckDart(int pieceId) : ICommand
    {
        public string Description => "Pinza";

        public void Do(PatternDocument doc)
        {
            var piece = doc.PieceOf(pieceId);
            if (piece.Darts.Count == 0) throw new ArgumentException("No se pudo crear la pinza.");
            if (DartGeometry.Problem(doc, piece, piece.Darts[^1]) is { } problem) throw new ArgumentException(problem);
        }

        public void Undo(PatternDocument doc)
        {
        }
    }
}
