using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Medidas que no crean nada: pieza a pieza y entre dos líneas (la distancia más corta).</summary>
public static class Measurements
{
    /// <summary>Distancia más corta entre dos líneas de corte (el contorno exterior real); 0 si se tocan o se montan.</summary>
    public static (double Distance, Vec2 OnA, Vec2 OnB) PieceToPiece(PatternDocument doc, int pieceA, int pieceB)
    {
        if (pieceA == pieceB) throw new ArgumentException("Elige dos piezas distintas.");
        var a = doc.PieceCutLine(doc.PieceOf(pieceA));
        var b = doc.PieceCutLine(doc.PieceOf(pieceB));
        return Closest(a, true, b, true);
    }

    /// <summary>Distancia más corta entre dos líneas o curvas; 0 si se cruzan.</summary>
    public static (double Distance, Vec2 OnA, Vec2 OnB) LineToLine(PatternDocument doc, int lineA, int lineB)
    {
        if (lineA == lineB) throw new ArgumentException("Elige dos líneas distintas.");
        return Closest(doc.LinePolyline(doc.LineOf(lineA)), false, doc.LinePolyline(doc.LineOf(lineB)), false);
    }

    /// <summary>
    /// Distancia más corta entre dos polilíneas (cerradas o no). Si se cruzan, o una cerrada contiene a la otra, 0.
    /// Entre tramos rectos que no se cruzan, lo más corto siempre sale de un vértice de uno de los dos.
    /// </summary>
    public static (double Distance, Vec2 OnA, Vec2 OnB) Closest(IReadOnlyList<Vec2> a, bool aClosed, IReadOnlyList<Vec2> b, bool bClosed)
    {
        IReadOnlyList<Vec2> ra = aClosed ? [.. a, a[0]] : a;
        IReadOnlyList<Vec2> rb = bClosed ? [.. b, b[0]] : b;
        var hits = Polyline.Intersections(ra, rb);
        if (hits.Count > 0) return (0, hits[0], hits[0]);
        if (bClosed && Polygon.Contains(b, a[0])) return (0, a[0], a[0]);
        if (aClosed && Polygon.Contains(a, b[0])) return (0, b[0], b[0]);
        var best = (Distance: double.MaxValue, OnA: a[0], OnB: b[0]);
        foreach (var p in a)
        {
            var c = Polyline.Closest(rb, p);
            if (c.Distance < best.Distance) best = (c.Distance, p, c.Point);
        }
        foreach (var p in b)
        {
            var c = Polyline.Closest(ra, p);
            if (c.Distance < best.Distance) best = (c.Distance, c.Point, p);
        }
        return best;
    }
}
