using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class Darts
{
    /// <summary>
    /// Copia una pinza en otro sitio de su pieza o en otra pieza (0.49): el mismo ancho, el mismo largo y la misma inclinación respecto al borde, hacia
    /// dentro. Con <paramref name="mirrored"/>, inclinada hacia el otro lado.
    /// </summary>
    public static ICommand Copy(PatternDocument doc, int pieceId, int dartIndex, int targetPieceId, int lineId, Vec2 at, bool mirrored)
    {
        var piece = doc.PieceOf(pieceId);
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Esa pinza ya no existe.");
        var dart = piece.Darts[dartIndex];
        if (DartGeometry.Problem(doc, piece, dart) is { } problem) throw new ArgumentException(problem);
        var target = doc.PieceOf(targetPieceId);
        if (!target.UsesLine(lineId)) throw new ArgumentException("Haz clic en el borde de una pieza.");

        var shape = DartGeometry.Shape(doc, piece, dart);
        // Se recorre el borde dejando la pieza a la izquierda.
        var ccw = Polygon.SignedArea(doc.PieceSewLine(piece)) >= 0;
        var along = (shape.MouthB - shape.MouthA).Normalized() * (ccw ? 1 : -1);
        var axis = (shape.Apex - shape.MouthCenter).Normalized();
        var (lean, depth) = (axis.Dot(along), axis.Dot(new Vec2(-along.Y, along.X)));
        if (mirrored) lean = -lean;

        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var place = Polyline.AtDistance(poly, Polyline.Closest(poly, at).Along);
        var targetCcw = Polygon.SignedArea(doc.PieceSewLine(target)) >= 0;
        var tangent = place.Tangent.Normalized() * (target.Edges[target.EdgeIndexOf(lineId)].Reversed == targetCcw ? -1 : 1);
        var to = tangent * lean + new Vec2(-tangent.Y, tangent.X) * depth;

        var press = (ccw == targetCcw) == mirrored ? dart.Press == DartPress.TowardA ? DartPress.TowardB : DartPress.TowardA : dart.Press;
        var marks = piece.Drills.Any(d => d.Position.DistanceTo(shape.Apex) < 0.5);
        return Create(doc, targetPieceId, lineId, place.Point, place.Point + to * shape.LengthMm, shape.MouthMm, shape.LengthMm, 0, press, marks,
            Math.Abs(lean) < 0.01 ? DartAxis.Square : DartAxis.Free);
    }
}
