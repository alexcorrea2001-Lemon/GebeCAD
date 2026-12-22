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
    /// Ángulo entre dos líneas (0 a 180°): en la punta que comparten o, si no se tocan, donde se cruzarían alargadas, por el lado
    /// donde se ha hecho clic. Si son paralelas, 0.
    /// </summary>
    public static double Angle(PatternDocument doc, int lineA, Vec2 clickA, int lineB, Vec2 clickB)
    {
        if (lineA == lineB) throw new ArgumentException("Elige dos líneas distintas.");
        var (a, b) = (doc.LineOf(lineA), doc.LineOf(lineB));
        var (pa, pb) = (doc.LinePolyline(a), doc.LinePolyline(b));
        // Si comparten las dos puntas, la que está más cerca de los clics.
        var shared = new[] { a.StartPointId, a.EndPointId }.Where(id => id == b.StartPointId || id == b.EndPointId)
            .OrderBy(id => doc.PointOf(id).Position.DistanceTo(clickA) + doc.PointOf(id).Position.DistanceTo(clickB)).Cast<int?>().FirstOrDefault();
        Vec2 u, v;
        if (shared is int corner)
        {
            Vec2 Away(LineEntity l, IReadOnlyList<Vec2> p) => l.StartPointId == corner ? Polyline.AtDistance(p, 0).Tangent : Polyline.AtDistance(p, Polyline.Length(p)).Tangent * -1;
            (u, v) = (Away(a, pa), Away(b, pb));
        }
        else
        {
            var (ha, hb) = (Polyline.Closest(pa, clickA), Polyline.Closest(pb, clickB));
            (u, v) = (Polyline.AtDistance(pa, ha.Along).Tangent.Normalized(), Polyline.AtDistance(pb, hb.Along).Tangent.Normalized());
            var cross = u.X * v.Y - u.Y * v.X;
            if (Math.Abs(cross) < 1e-6) return 0;
            var gap = hb.Point - ha.Point;
            var meet = ha.Point + u * ((gap.X * v.Y - gap.Y * v.X) / cross);
            if (meet.DistanceTo(ha.Point) > 1e-6) u = ha.Point - meet;
            if (meet.DistanceTo(hb.Point) > 1e-6) v = hb.Point - meet;
        }
        return Math.Abs(Math.Atan2(u.X * v.Y - u.Y * v.X, u.Dot(v))) * 180 / Math.PI;
    }

    /// <summary>Medida desde el sitio de una línea hasta otra, en una dirección (hacia el lado donde esté; si está a los dos, la más cercana).</summary>
    public static (Vec2 From, Vec2 To) Across(PatternDocument doc, int fromLine, Vec2 at, int toLine, Vec2 direction)
    {
        if (fromLine == toLine) throw new ArgumentException("Elige dos líneas distintas.");
        var from = Polyline.Closest(doc.LinePolyline(doc.LineOf(fromLine)), at).Point;
        var far = direction.Normalized() * 1e5;
        var hits = Polyline.Intersections([from - far, from + far], doc.LinePolyline(doc.LineOf(toLine)));
        return hits.Count > 0 ? (from, hits.MinBy(h => h.DistanceTo(from)))
            : throw new ArgumentException("Desde ese sitio, en esa dirección, no se llega a la otra línea.");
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
