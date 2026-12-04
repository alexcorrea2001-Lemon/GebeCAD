namespace GebeCAD.Core.Geometry;

/// <summary>
/// Línea de corte de una pieza: cada tramo del contorno (línea de costura) se desplaza hacia fuera
/// su margen; en cada esquina los tramos se recortan donde se cruzan o se prolongan hasta cortarse.
/// </summary>
/// <summary>Pinza en el contorno para el margen: índice de la pata A (la B es la siguiente) y lado de planchado.</summary>
public readonly record struct DartFold(int LegAIndex, bool PressTowardA);

public static class SeamOutline
{
    /// <param name="edges">Tramos del contorno en orden; el final de cada uno es el inicio del siguiente y el último cierra con el primero.</param>
    /// <param name="seams">Margen de cada tramo en mm (0 = sin margen).</param>
    /// <returns>Polígono cerrado de la línea de corte (sin repetir el primer punto).</returns>
    public static IReadOnlyList<Vec2> Build(IReadOnlyList<IReadOnlyList<Vec2>> edges, IReadOnlyList<double> seams, IReadOnlyList<DartFold>? darts = null)
    {
        var n = edges.Count;
        if (n == 0 || seams.Count != n) throw new ArgumentException("Cada tramo necesita su margen.");

        var sew = SewLine(edges);
        var outward = Polygon.SignedArea(sew) >= 0 ? -1.0 : 1.0; // antihorario: el exterior queda a la derecha
        var maxSeam = seams.Max();

        var offsets = new List<Vec2>[n];
        for (var i = 0; i < n; i++)
        {
            var clean = Polyline.Dedupe(edges[i]);
            offsets[i] = seams[i] > 0 && clean.Count >= 2 ? Polyline.Offset(clean, outward * seams[i]).ToList() : clean;
        }

        // Recorte de cada esquina con los tramos sin modificar.
        var endCut = new (Vec2 Point, int KeepUpTo)[n];
        var startCut = new (Vec2 Point, int KeepFrom)[n];
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            var a = offsets[i];
            var b = offsets[j];
            var corner = edges[i][^1];
            if (FindCrossing(a, b, corner, 3 * maxSeam + 1) is { } hit)
            {
                endCut[i] = (hit.Point, hit.SegA);
                startCut[j] = (hit.Point, hit.SegB + 1);
            }
            else if (a[^1].NearlyEquals(b[0]))
            {
                endCut[i] = (a[^1], a.Count - 2);
                startCut[j] = (b[0], 1);
            }
            else
            {
                // esquina en punta; si no se pueden prolongar (paralelos o demasiado lejos), se unen en bisel
                var meet = ExtendToMeet(a, b, corner, 4 * maxSeam + 1);
                endCut[i] = (meet ?? a[^1], a.Count - 1);
                startCut[j] = meet is { } m ? (m, 0) : (b[0], 1);
            }
        }

        var result = new List<Vec2>();
        for (var i = 0; i < n; i++)
        {
            var pts = offsets[i];
            Add(result, startCut[i].Point);
            for (var k = startCut[i].KeepFrom; k <= endCut[i].KeepUpTo && k < pts.Count; k++) Add(result, pts[k]);
            Add(result, endCut[i].Point);
        }
        if (result.Count > 1 && result[^1].NearlyEquals(result[0])) result.RemoveAt(result.Count - 1);
        return RemoveCollinear(result);
    }

    /// <summary>Contorno de costura como polígono cerrado (tramos unidos, sin puntos repetidos).</summary>
    public static IReadOnlyList<Vec2> SewLine(IReadOnlyList<IReadOnlyList<Vec2>> edges)
    {
        var sew = new List<Vec2>();
        foreach (var e in edges)
            foreach (var p in e) Add(sew, p);
        if (sew.Count > 1 && sew[^1].NearlyEquals(sew[0])) sew.RemoveAt(sew.Count - 1);
        return sew;
    }

    private static void Add(List<Vec2> list, Vec2 p)
    {
        if (list.Count == 0 || !list[^1].NearlyEquals(p)) list.Add(p);
    }

    /// <summary>Cruce entre el final de <paramref name="a"/> y el principio de <paramref name="b"/> más cercano a la esquina.</summary>
    private static (Vec2 Point, int SegA, int SegB)? FindCrossing(List<Vec2> a, List<Vec2> b, Vec2 corner, double radius)
    {
        (Vec2 Point, int SegA, int SegB)? best = null;
        var bestDist = radius;
        for (var i = a.Count - 2; i >= 0; i--)
        {
            if (Math.Min(a[i].DistanceTo(corner), a[i + 1].DistanceTo(corner)) > radius * 2) break;
            for (var k = 0; k < b.Count - 1; k++)
            {
                if (Math.Min(b[k].DistanceTo(corner), b[k + 1].DistanceTo(corner)) > radius * 2) break;
                if (Intersect(a[i], a[i + 1], b[k], b[k + 1], out var p) && p.DistanceTo(corner) <= bestDist)
                {
                    // un cruce justo en los extremos compartidos no cuenta como recorte
                    if (i == a.Count - 2 && k == 0 && p.NearlyEquals(a[^1]) && p.NearlyEquals(b[0])) continue;
                    best = (p, i, k);
                    bestDist = p.DistanceTo(corner);
                }
            }
        }
        return best;
    }

    private static Vec2? ExtendToMeet(List<Vec2> a, List<Vec2> b, Vec2 corner, double maxReach)
    {
        var p = a[^2];
        var r = a[^1] - p;
        var q = b[0];
        var s = b[1] - q;
        var denom = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(denom) < 1e-12 * Math.Max(1, r.Length * s.Length)) return null;
        var qp = q - p;
        var t = (qp.X * s.Y - qp.Y * s.X) / denom;
        var hit = p + r * t;
        return hit.DistanceTo(corner) <= maxReach ? hit : null;
    }

    private static bool Intersect(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2, out Vec2 hit)
    {
        hit = default;
        var r = p2 - p;
        var s = q2 - q;
        var denom = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(denom) < 1e-12 * Math.Max(1, r.Length * s.Length)) return false;
        var qp = q - p;
        var t = (qp.X * s.Y - qp.Y * s.X) / denom;
        var u = (qp.X * r.Y - qp.Y * r.X) / denom;
        const double eps = 1e-9;
        if (t < -eps || t > 1 + eps || u < -eps || u > 1 + eps) return false;
        hit = p + r * Math.Clamp(t, 0, 1);
        return true;
    }

    private static List<Vec2> RemoveCollinear(List<Vec2> pts)
    {
        if (pts.Count < 4) return pts;
        var result = new List<Vec2>(pts.Count);
        for (var i = 0; i < pts.Count; i++)
        {
            var prev = pts[(i - 1 + pts.Count) % pts.Count];
            var cur = pts[i];
            var next = pts[(i + 1) % pts.Count];
            var a = cur - prev;
            var b = next - cur;
            var cross = a.X * b.Y - a.Y * b.X;
            var dot = a.X * b.X + a.Y * b.Y;
            if (Math.Abs(cross) <= 1e-9 * Math.Max(1, a.Length * b.Length) && dot > 0) continue;
            result.Add(cur);
        }
        return result;
    }
}
