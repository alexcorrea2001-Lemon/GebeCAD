using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.48: piquete doble y piquete a la vez en las piezas que se tocan.</summary>
public static class NotchPlacing
{
    private const double TouchMm = 1;

    /// <summary>
    /// Pone el piquete. Con <paramref name="doubleGapMm"/>, dos, separados eso y repartidos a los dos lados del sitio. Con <paramref name="touching"/>, también en
    /// las otras piezas cuyo contorno pasa justo por ahí (al colocarlas como se cosen), si no lo tienen ya.
    /// </summary>
    public static ICommand Add(PatternDocument doc, int pieceId, Notch notch, double doubleGapMm, bool touching)
    {
        var piece = doc.PieceOf(pieceId);
        var poly = doc.LinePolyline(doc.LineOf(notch.LineId));
        var length = Polyline.Length(poly);
        double[] places = [notch.AlongMm];
        if (doubleGapMm != 0)
        {
            if (!double.IsFinite(doubleGapMm) || doubleGapMm < 1) throw new ArgumentException("La separación del piquete doble tiene que ser de 0,1 cm como poco.");
            if (notch.Bisector) throw new ArgumentException("En una esquina no se puede poner un piquete doble.");
            places = [notch.AlongMm - doubleGapMm / 2, notch.AlongMm + doubleGapMm / 2];
            if (places[0] < 0 || places[1] > length) throw new ArgumentException("El piquete doble no cabe tan cerca de la punta de la línea.");
        }
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var at in places)
        {
            steps.Add(_ => new AddNotchCommand(pieceId, notch.LineId, at, notch.Bisector, notch.Type, notch.AngleDeg));
            if (!touching) continue;
            var spot = Polyline.AtDistance(poly, at).Point;
            foreach (var other in doc.PiecesOnTable.Where(p => p.Id != piece.Id && !doc.IsOutOfFocus(p.Id)))
            {
                var (line, along) = PiecePlacing.EdgeAt(doc, other, spot);
                var own = doc.LinePolyline(doc.LineOf(line));
                if (Polyline.AtDistance(own, along).Point.DistanceTo(spot) > TouchMm || other.Notches.Any(n => n.LineId == line && Math.Abs(doc.NotchPosition(n) - along) < 0.5)) continue;
                steps.Add(_ => new AddNotchCommand(other.Id, line, along, false, notch.Type, -notch.AngleDeg));
            }
        }
        return steps.Count == 1 ? steps[0](doc) : new SequenceCommand(places.Length > 1 ? "Piquete doble" : "Piquete", [.. steps]);
    }
}
