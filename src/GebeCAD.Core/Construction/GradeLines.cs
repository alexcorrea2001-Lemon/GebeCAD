using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Líneas de hilo de más, para escalar con ellas (0.54: «Alternate Grade Reference Lines»), y mover el punto de una sola talla.</summary>
public static class GradeLines
{
    /// <summary>Dibuja otra línea de hilo dentro de la pieza. Los puntos que escalan con ella se eligen después.</summary>
    public static ICommand Add(PatternDocument doc, int pieceId, Vec2 start, Vec2 end)
    {
        doc.PieceOf(pieceId);
        if (!start.IsWithinLimits || !end.IsWithinLimits) throw new ArgumentException("Posición de la línea de hilo no válida.");
        if (start.DistanceTo(end) < 1) throw new ArgumentException("La línea de hilo es demasiado corta.");
        return new ApplyEditCommand("Otra línea de hilo", d =>
        {
            var batch = new EditBatch();
            AddTo(d, batch, d.PieceOf(pieceId), start, end);
            return batch;
        });
    }

    internal static int AddTo(PatternDocument d, EditBatch batch, PieceEntity piece, Vec2 start, Vec2 end)
    {
        var (a, b) = (batch.NewId(d), batch.NewId(d));
        batch.AddedPoints.Add((a, start, null));
        batch.AddedPoints.Add((b, end, null));
        var line = new LineEntity(batch.NewId(d), [a, b], LineKind.Straight, null, null, LineLabels.Grain);
        batch.AddedLines.Add(line);
        batch.ReplacedPieces.Add(piece.WithInternals([.. piece.Internals, new InternalLine(line.Id, false)]));
        return line.Id;
    }

    /// <summary>
    /// Los puntos pasan a escalar con esa línea (null = en horizontal y en vertical), con los mismos números que tenían: lo que era «a lo largo» lo es
    /// ahora de esa línea.
    /// </summary>
    public static ICommand Use(PatternDocument doc, IReadOnlyList<int> points, int? lineId)
    {
        if (points.Count == 0) throw new ArgumentException("Elige los puntos.");
        if (lineId is int id && doc.FindLine(id) is not { Label: LineLabels.Grain }) throw new ArgumentException("Esa línea no es de hilo.");
        return new ApplyEditCommand("Con qué hilo escala", d =>
        {
            var batch = new EditBatch();
            var axis = lineId is int line ? Affine2.Rotation(Vec2.Zero, d.DirectionOf(d.LineOf(line))) : Affine2.Identity;
            foreach (var p in points.Distinct())
            {
                if (d.GradeNumbersOf(p) is { } numbers) batch.Regraded[p] = [.. numbers.Select(axis.Linear)];
                batch.PointInfos[p] = d.InfoOfPoint(p) with { GrainLineId = lineId };
            }
            return batch;
        });
    }

    /// <summary>Pone esa regla en los puntos; cada uno la cuenta con su línea de hilo.</summary>
    public static ICommand Set(PatternDocument doc, IReadOnlyList<int> points, IReadOnlyList<Vec2>? numbers) =>
        numbers is null || points.All(p => doc.GradeLineOf(p) is null) ? new SetGradesCommand(points, numbers)
        : new SequenceCommand("Regla de escalado", [.. points.Distinct().Select<int, Func<PatternDocument, ICommand>>(p => d => new SetGradeCommand(p, [.. numbers.Select(d.GradeAxisOf(p).Linear)]))]);

    /// <summary>
    /// Lleva el punto a otro sitio en una sola talla; en las demás se queda donde estaba. Con <paramref name="beyond"/>, las que van detrás (más grandes, o
    /// más pequeñas si es una de abajo) se mueven lo mismo.
    /// </summary>
    public static ICommand MoveSize(PatternDocument doc, int pointId, int sizeIndex, Vec2 to, bool beyond)
    {
        var point = doc.PointOf(pointId);
        if (sizeIndex < 0 || sizeIndex >= doc.Sizes.Count) throw new ArgumentException("Esa talla no existe.");
        if (sizeIndex == doc.Sizes.BaseIndex) throw new ArgumentException($"La {doc.Sizes.BaseName} es la talla base: su punto se mueve con «Mover punto».");
        if (!to.IsWithinLimits) throw new ArgumentException("Hay coordenadas no válidas o demasiado lejos.");
        if (doc.LetterTotals(pointId) is not null) throw new ArgumentException($"{point.Name} escala por su letra (A, P o X): quítasela antes en «Datos del punto».");
        var totals = point.Grade is { } g && g.Count == doc.Sizes.StepCount ? Grading.ToTotals(g, doc.Sizes) : new Vec2[doc.Sizes.Count];
        var change = to - point.Position - totals[sizeIndex];
        if (change.Length < 1e-6) throw new ArgumentException("El punto ya está ahí.");
        for (var k = 0; k < totals.Length; k++)
            if (k == sizeIndex || (beyond && (sizeIndex > doc.Sizes.BaseIndex ? k > sizeIndex : k < sizeIndex))) totals[k] += change;
        return new SetGradeCommand(pointId, Grading.FromTotals(totals, doc.Sizes));
    }
}
