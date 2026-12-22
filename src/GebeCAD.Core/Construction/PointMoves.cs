using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Hacia dónde se deja mover un punto.</summary>
public enum MoveDirection { Free, AlongLine, Horizontal, Vertical }

/// <summary>Formas de mover un punto (0.29): por la línea, en horizontal o vertical, suave, y separando los extremos unidos.</summary>
public static class PointMoves
{
    /// <summary>Lo que un punto intermedio se queda separado de sus vecinos al deslizarlo (mm).</summary>
    private const double Gap = 0.5;

    private const double Far = 100_000;

    public static Vec2 Constrain(MoveDirection direction, Vec2 from, Vec2 to) => direction switch
    {
        MoveDirection.Horizontal => new Vec2(to.X, from.Y),
        MoveDirection.Vertical => new Vec2(from.X, to.Y),
        _ => to,
    };

    /// <summary>
    /// Sitio al que va el punto por una de sus líneas: la más cercana al ratón. <c>Along</c> se mide desde el inicio de la
    /// línea tal como está ahora; en un extremo puede salirse (menos de 0 o más del largo): la alarga. Null si el punto
    /// no es de ninguna línea.
    /// </summary>
    public static (int LineId, double Along, Vec2 Position)? SlideTarget(PatternDocument doc, int pointId, Vec2 mouse)
    {
        (int LineId, double Along, Vec2 Position, double Distance)? best = null;
        foreach (var line in doc.Lines.Where(l => l.Uses(pointId)))
        {
            var (along, position) = Slid(doc, line, pointId, mouse);
            var distance = position.DistanceTo(mouse);
            if (best is null || distance < best.Value.Distance) best = (line.Id, along, position, distance);
        }
        return best is { } b ? (b.LineId, b.Along, b.Position) : null;
    }

    private static (double Along, Vec2 Position) Slid(PatternDocument doc, LineEntity line, int pointId, Vec2 mouse)
    {
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        if (pointId == line.StartPointId || pointId == line.EndPointId)
        {
            var extended = poly.ToList();
            var atStart = pointId == line.StartPointId;
            if (atStart) extended.Insert(0, poly[0] - Polyline.AtDistance(poly, 0).Tangent.Normalized() * Far);
            else extended.Add(poly[^1] + Polyline.AtDistance(poly, length).Tangent.Normalized() * Far);
            var hit = Polyline.Closest(extended, mouse);
            return (atStart ? hit.Along - Far : hit.Along, hit.Point);
        }
        var (low, high) = Room(doc, line, pointId);
        var along = Math.Clamp(Polyline.Closest(poly, mouse).Along, low, high);
        return (along, Polyline.AtDistance(poly, along).Point);
    }

    /// <summary>Sitio a esa distancia del inicio de la línea; fuera de ella, siguiendo su dirección en el extremo.</summary>
    public static Vec2 PositionAt(PatternDocument doc, int lineId, double along)
    {
        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var length = Polyline.Length(poly);
        if (along < 0) return poly[0] + Polyline.AtDistance(poly, 0).Tangent.Normalized() * along;
        if (along > length) return poly[^1] + Polyline.AtDistance(poly, length).Tangent.Normalized() * (along - length);
        return Polyline.AtDistance(poly, along).Point;
    }

    /// <summary>
    /// Distancia desde el inicio a la que queda el punto al moverlo <paramref name="mm"/> por la línea. En un extremo,
    /// positivo entra en la línea (la acorta) y negativo la alarga; en medio, positivo va hacia el final.
    /// </summary>
    public static double AlongAfter(PatternDocument doc, int pointId, int lineId, double mm)
    {
        var line = doc.LineOf(lineId);
        if (pointId == line.StartPointId) return mm;
        if (pointId == line.EndPointId) return doc.LineLength(line) - mm;
        return Alongs(doc, line)[line.PointIds.ToList().IndexOf(pointId)] + mm;
    }

    /// <summary>Entre qué distancias puede ir un punto intermedio sin saltarse a sus vecinos.</summary>
    private static (double Low, double High) Room(PatternDocument doc, LineEntity line, int pointId)
    {
        var alongs = Alongs(doc, line);
        var i = line.PointIds.ToList().IndexOf(pointId);
        var (low, high) = (alongs[i - 1] + Gap, alongs[i + 1] - Gap);
        return low <= high ? (low, high) : (alongs[i], alongs[i]);
    }

    private static double[] Alongs(PatternDocument doc, LineEntity line) =>
        LineGeometry.VertexAlongs(line.PointIds.Select(id => doc.PointOf(id).Position).ToArray(), line.Corners.ToHashSet());

    /// <summary>
    /// Desliza el punto por su línea hasta esa distancia de su inicio. Un extremo acorta o alarga la línea, y las que se
    /// unen en él lo siguen; un punto intermedio no pasa de sus vecinos.
    /// </summary>
    public static ICommand Slide(PatternDocument doc, int pointId, int lineId, double along)
    {
        var line = doc.LineOf(lineId);
        if (!line.Uses(pointId)) throw new ArgumentException("Ese punto no es de esa línea.");
        if (!double.IsFinite(along)) throw new ArgumentException("El valor no es válido.");
        var length = doc.LineLength(line);
        if (pointId == line.StartPointId) return LineEdits.ChangeLength(doc, lineId, true, LengthMode.Total, length - along);
        if (pointId == line.EndPointId) return LineEdits.ChangeLength(doc, lineId, false, LengthMode.Total, along);
        var (low, high) = Room(doc, line, pointId);
        if (along < low - LineEdits.SameSpotMm || along > high + LineEdits.SameSpotMm)
            throw new ArgumentException("Un punto de en medio no puede pasar de los puntos que tiene a los lados.");
        var to = Polyline.AtDistance(doc.LinePolyline(line), along).Point;
        return new ApplyEditCommand("Mover punto por la línea", _ =>
        {
            var batch = new EditBatch();
            batch.MovedPoints[pointId] = to;
            return batch;
        });
    }

    /// <summary>
    /// Mueve el punto y sus líneas lo acompañan: cada punto se mueve menos cuanto más lejos está, hasta 0 en el otro
    /// extremo, así la curva conserva su forma. <paramref name="fromIni"/> y <paramref name="fromFin"/> dejan quieto lo que
    /// queda antes o después de esa distancia (null = toda la línea).
    /// </summary>
    public static ApplyEditCommand Smooth(PatternDocument doc, int pointId, Vec2 delta, double? fromIni, double? fromFin)
    {
        doc.PointOf(pointId);
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto se mueve el punto.");
        if (fromIni is < 0 || fromFin is < 0) throw new ArgumentException("El tramo que cambia no puede empezar fuera de la línea.");
        return new ApplyEditCommand("Mover suave", d =>
        {
            var weights = new Dictionary<int, double> { [pointId] = 1 };
            foreach (var line in d.Lines.Where(l => l.Uses(pointId)))
            {
                var alongs = Alongs(d, line);
                var at = line.PointIds.ToList().IndexOf(pointId);
                var s = alongs[at];
                var (low, high) = (fromIni ?? 0, alongs[^1] - (fromFin ?? 0));
                // Desde un extremo solo cuenta el límite del otro lado.
                if (at == 0) low = 0;
                if (at == alongs.Length - 1) high = alongs[^1];
                if (low > s + LineEdits.SameSpotMm || high < s - LineEdits.SameSpotMm)
                    throw new ArgumentException("El punto queda fuera del tramo que cambia: acorta esas distancias.");
                for (var i = 0; i < alongs.Length; i++)
                {
                    if (i == at) continue;
                    var a = alongs[i];
                    var weight = i < at ? (s - low < 1e-9 ? 0 : (a - low) / (s - low)) : (high - s < 1e-9 ? 0 : (high - a) / (high - s));
                    weight = Math.Clamp(weight, 0, 1);
                    if (weight > 1e-9 && weight > weights.GetValueOrDefault(line.PointIds[i])) weights[line.PointIds[i]] = weight;
                }
            }
            var batch = new EditBatch();
            foreach (var (id, w) in weights) batch.MovedPoints[id] = d.PointOf(id).Position + delta * w;
            return batch;
        });
    }

    /// <summary>Mueve el extremo de una sola línea: las que estaban unidas a él se quedan donde estaban.</summary>
    public static ApplyEditCommand Detach(PatternDocument doc, int pointId, int lineId, Vec2 delta)
    {
        var line = doc.LineOf(lineId);
        if (!line.Uses(pointId)) throw new ArgumentException("Ese punto no es de esa línea.");
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto se mueve el punto.");
        if (doc.Pieces.Any(p => p.UsesLine(lineId)))
            throw new ArgumentException("En el contorno de una pieza los extremos tienen que ir juntos: si se separan, el contorno se abre. Marca «Mover juntos los extremos unidos».");
        return new ApplyEditCommand("Mover punto", d =>
        {
            var batch = new EditBatch();
            var p = d.PointOf(pointId);
            if (d.Lines.Count(l => l.Uses(pointId)) < 2)
            {
                batch.MovedPoints[pointId] = p.Position + delta;
                return batch;
            }
            var l = d.LineOf(lineId);
            var id = batch.NewId(d);
            batch.AddedPoints.Add((id, p.Position + delta, p.Grade));
            batch.ReplacedLines.Add(l.WithPoints(l.PointIds.Select(x => x == pointId ? id : x).ToArray(), l.Corners));
            return batch;
        });
    }
}
