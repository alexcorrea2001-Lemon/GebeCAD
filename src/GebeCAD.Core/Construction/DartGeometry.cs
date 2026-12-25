using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Medidas de una pinza calculadas de sus puntos. A y B siguen el recorrido de la pieza: <c>MouthA</c> es el
/// extremo de boca de la pata A (la que llega al ápice) y <c>MouthB</c> el de la pata B (la que sale de él).
/// </summary>
public readonly record struct DartShape(Vec2 Apex, Vec2 MouthA, Vec2 MouthB, Vec2 MouthCenter, double MouthMm, double LengthMm, double AngleRad, int LegAIndex);

public static class DartGeometry
{
    private const double Near = 0.01;

    /// <summary>Medidas de la pinza (que debe tener sus patas en el contorno de la pieza).</summary>
    public static DartShape Shape(PatternDocument doc, PieceEntity piece, Dart dart)
    {
        var a = piece.EdgeIndexOf(dart.LegALineId);
        var b = piece.EdgeIndexOf(dart.LegBLineId);
        if (a < 0 || b < 0) throw new ArgumentException("Esa pinza no es de la pieza.");
        var polys = doc.PieceEdgePolylines(piece);
        var mouthA = polys[a][0];
        var mouthB = polys[b][^1];
        var apex = polys[a][^1];
        var center = (mouthA + mouthB) * 0.5;
        var u = mouthA - apex;
        var v = mouthB - apex;
        var angle = Math.Abs(Math.Atan2(u.X * v.Y - u.Y * v.X, u.X * v.X + u.Y * v.Y));
        return new DartShape(apex, mouthA, mouthB, center, mouthA.DistanceTo(mouthB), apex.DistanceTo(center), angle, a);
    }

    /// <summary>Por qué la pinza no es válida, o null si lo es.</summary>
    public static string? Problem(PatternDocument doc, PieceEntity piece, Dart dart)
    {
        var a = piece.EdgeIndexOf(dart.LegALineId);
        var b = piece.EdgeIndexOf(dart.LegBLineId);
        if (a < 0 || b < 0) return "Pinza no válida: sus patas ya no están en el contorno.";
        if (doc.FindLine(dart.LegALineId)?.Kind != LineKind.Straight || doc.FindLine(dart.LegBLineId)?.Kind != LineKind.Straight)
            return "Pinza no válida: las patas tienen que ser rectas.";

        int End(int edge, bool last)
        {
            var l = doc.LineOf(piece.Edges[edge].LineId);
            return piece.Edges[edge].Reversed == last ? l.StartPointId : l.EndPointId;
        }
        if (End(a, true) != dart.ApexPointId || End(b, false) != dart.ApexPointId)
            return "Pinza no válida: las patas no se juntan en la punta.";

        var polys = doc.PieceEdgePolylines(piece);
        foreach (var leg in new[] { a, b })
        {
            var legPoly = polys[leg];
            for (var i = 0; i < polys.Count; i++)
            {
                if (i == a || i == b) continue;
                // Pegado a la boca, una curva puede cruzar la pata por centésimas de milímetro (1.0.0): eso no es cruzar el contorno.
                var (mouth, apex) = leg == a ? (legPoly[0], legPoly[^1]) : (legPoly[^1], legPoly[0]);
                foreach (var hit in Polyline.Intersections(legPoly, polys[i]))
                    if (!hit.NearlyEquals(mouth, 0.5) && !hit.NearlyEquals(apex, Near))
                        return "Pinza no válida: una pata cruza el contorno.";
            }
        }

        var s = Shape(doc, piece, dart);
        var turn = Cross(s.Apex - s.MouthA, s.MouthB - s.Apex);
        var area = Polygon.SignedArea(doc.PieceSewLine(piece));
        if (s.MouthMm <= Near || turn * Math.Sign(area) >= 0) return "Pinza no válida: la pinza no abre hacia el borde.";
        return null;
    }

    private static double Cross(Vec2 u, Vec2 v) => u.X * v.Y - u.Y * v.X;
}
