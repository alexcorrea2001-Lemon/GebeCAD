using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class PieceEdits
{
    /// <summary>Hilo al bies: el hilo de la pieza pasa a 45° de la horizontal, con el mismo centro y largo.</summary>
    public static SetGrainCommand BiasGrain(PatternDocument doc, int pieceId)
    {
        var p = doc.PieceOf(pieceId);
        var center = (p.GrainStart + p.GrainEnd) * 0.5;
        var half = Math.Max(p.GrainStart.DistanceTo(p.GrainEnd), 10) / 2;
        var dir = new Vec2(Math.Sqrt(0.5), Math.Sqrt(0.5));
        return new SetGrainCommand(pieceId, center - dir * half, center + dir * half);
    }

    /// <summary>
    /// Margen distinto en un tramo de una línea del contorno: la línea se parte en <paramref name="fromMm"/> y
    /// <paramref name="toMm"/> (medidos desde su inicio) y el tramo del medio recibe <paramref name="seamMm"/>.
    /// Todo en un solo paso de deshacer.
    /// </summary>
    public static SequenceCommand SeamOnSpan(PatternDocument doc, int pieceId, int lineId, double fromMm, double toMm, double seamMm)
    {
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(lineId)) throw new ArgumentException("Elige una línea del contorno de la pieza.");
        if (PieceEntity.ValidateSeam(seamMm) is { } error) throw new ArgumentException(error);
        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var length = Polyline.Length(poly);
        var lo = Math.Clamp(Math.Min(fromMm, toMm), 0, length);
        var hi = Math.Clamp(Math.Max(fromMm, toMm), 0, length);
        if (!double.IsFinite(lo) || !double.IsFinite(hi) || hi - lo < 1) throw new ArgumentException("El tramo es demasiado corto: haz clic en dos sitios distintos de la línea.");
        var middle = Polyline.AtDistance(poly, (lo + hi) / 2).Point;

        var steps = new List<Func<PatternDocument, ICommand>>();
        if (hi < length - LineEdits.SameSpotMm) steps.Add(d => LineEdits.Split(d, lineId, true, hi));
        if (lo > LineEdits.SameSpotMm) steps.Add(d => LineEdits.Split(d, lineId, true, lo));
        steps.Add(d =>
        {
            var p = d.PieceOf(pieceId);
            var target = p.Edges.Select((e, i) => (i, dist: Polyline.Closest(d.LinePolyline(d.LineOf(e.LineId)), middle).Distance)).MinBy(x => x.dist);
            return new SetSeamCommand(pieceId, target.i, seamMm);
        });
        return new SequenceCommand("Margen en un tramo", [.. steps]);
    }
}
