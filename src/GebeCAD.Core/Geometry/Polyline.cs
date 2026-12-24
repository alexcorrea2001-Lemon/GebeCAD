namespace GebeCAD.Core.Geometry;

/// <summary>Operaciones sobre polilíneas (lista ordenada de vértices, en mm).</summary>
public static class Polyline
{
    public static double Length(IReadOnlyList<Vec2> pts)
    {
        double total = 0;
        for (var i = 1; i < pts.Count; i++) total += pts[i - 1].DistanceTo(pts[i]);
        return total;
    }

    /// <summary>Punto y tangente unitaria a una distancia medida desde el inicio (se limita a [0, longitud]).</summary>
    public static (Vec2 Point, Vec2 Tangent) AtDistance(IReadOnlyList<Vec2> pts, double distance)
    {
        if (pts.Count == 0) throw new ArgumentException("La línea no tiene puntos.");
        if (pts.Count == 1) return (pts[0], new Vec2(1, 0));
        var remaining = Math.Max(0, distance);
        Vec2 lastTangent = new(1, 0);
        for (var i = 1; i < pts.Count; i++)
        {
            var seg = pts[i] - pts[i - 1];
            var len = seg.Length;
            if (len <= Vec2.Tolerance) continue;
            lastTangent = seg * (1 / len);
            if (remaining <= len) return (pts[i - 1] + lastTangent * remaining, lastTangent);
            remaining -= len;
        }
        return (pts[^1], lastTangent);
    }

    /// <summary>Parte la polilínea a una distancia del inicio (limitada a [0, longitud]). Las dos partes comparten el punto de corte.</summary>
    public static (IReadOnlyList<Vec2> First, IReadOnlyList<Vec2> Second) Split(IReadOnlyList<Vec2> pts, double distance)
    {
        if (pts.Count < 2) throw new ArgumentException("La línea es demasiado corta.");
        var first = new List<Vec2> { pts[0] };
        var remaining = Math.Max(0, distance);
        for (var i = 1; i < pts.Count; i++)
        {
            var len = pts[i - 1].DistanceTo(pts[i]);
            if (remaining <= len)
            {
                var cut = len <= Vec2.Tolerance ? pts[i] : pts[i - 1] + (pts[i] - pts[i - 1]) * (remaining / len);
                if (!first[^1].NearlyEquals(cut)) first.Add(cut);
                var second = new List<Vec2> { cut };
                for (var j = i; j < pts.Count; j++) if (!second[^1].NearlyEquals(pts[j])) second.Add(pts[j]);
                return (first, second);
            }
            remaining -= len;
            first.Add(pts[i]);
        }
        return (first, [pts[^1]]);
    }

    /// <summary>Los puntos seguidos en memoria (sin copiarlos si se puede), para recorrerlos deprisa.</summary>
    internal static ReadOnlySpan<Vec2> AsSpan(IReadOnlyList<Vec2> pts) => pts switch
    {
        Vec2[] array => array,
        List<Vec2> list => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list),
        _ => pts.ToArray(),
    };

    /// <summary>El trozo entre dos distancias.</summary>
    public static IReadOnlyList<Vec2> Between(IReadOnlyList<Vec2> pts, double from, double to)
    {
        var length = Length(pts);
        if (to < length - 1e-6) pts = Split(pts, to).First;
        return from > 1e-6 ? Split(pts, from).Second : pts;
    }

    /// <summary>Punto de la polilínea más cercano a <paramref name="p"/>: distancia a lo largo, punto y separación.</summary>
    public static (double Along, Vec2 Point, double Distance) Closest(IReadOnlyList<Vec2> pts, Vec2 p) => Closest(AsSpan(pts), p);

    private static (double Along, Vec2 Point, double Distance) Closest(ReadOnlySpan<Vec2> pts, Vec2 p)
    {
        if (pts.Length == 0) throw new ArgumentException("La línea no tiene puntos.");
        (double Along, Vec2 Point, double Distance) best = (0, pts[0], pts[0].DistanceTo(p));
        double walked = 0;
        for (var i = 1; i < pts.Length; i++)
        {
            var a = pts[i - 1];
            var seg = pts[i] - a;
            var len2 = Dot(seg, seg);
            var t = len2 <= 0 ? 0 : Math.Clamp(Dot(p - a, seg) / len2, 0, 1);
            var q = a + seg * t;
            var d = q.DistanceTo(p);
            var len = Math.Sqrt(len2);
            if (d < best.Distance) best = (walked + t * len, q, d);
            walked += len;
        }
        return best;
    }

    /// <summary>Puntos de cruce entre dos polilíneas (sin repetir los que coinciden en un vértice).</summary>
    public static IReadOnlyList<Vec2> Intersections(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var hits = new List<Vec2>();
        for (var i = 1; i < a.Count; i++)
        for (var j = 1; j < b.Count; j++)
        {
            if (SegmentIntersection(a[i - 1], a[i], b[j - 1], b[j]) is { } h && !hits.Exists(x => x.NearlyEquals(h)))
                hits.Add(h);
        }
        return hits;
    }

    /// <summary>
    /// Desplaza la polilínea una distancia perpendicular: positiva a la izquierda según el sentido
    /// de la línea, negativa a la derecha. Las esquinas se resuelven en inglete (con límite).
    /// </summary>
    public static IReadOnlyList<Vec2> Offset(IReadOnlyList<Vec2> pts, double distance)
    {
        var clean = Dedupe(pts);
        if (clean.Count < 2) throw new ArgumentException("La línea es demasiado corta para hacer una paralela.");
        var normals = new Vec2[clean.Count - 1];
        for (var i = 1; i < clean.Count; i++) normals[i - 1] = LeftNormal(clean[i] - clean[i - 1]);

        var result = new Vec2[clean.Count];
        result[0] = clean[0] + normals[0] * distance;
        result[^1] = clean[^1] + normals[^1] * distance;
        for (var i = 1; i < clean.Count - 1; i++)
        {
            var n1 = normals[i - 1];
            var n2 = normals[i];
            var denom = Math.Max(1 + Dot(n1, n2), 0.25); // limita el inglete en ángulos muy cerrados
            result[i] = clean[i] + (n1 + n2) * (distance / denom);
        }
        return result;
    }

    internal static List<Vec2> Dedupe(IReadOnlyList<Vec2> pts)
    {
        var list = new List<Vec2>(pts.Count);
        foreach (var p in pts)
        {
            if (list.Count > 0 && list[^1].NearlyEquals(p)) continue;
            list.Add(p);
        }
        if (pts.Count > 0 && list.Count > 0) list[^1] = pts[^1];
        return list;
    }

    private static Vec2 LeftNormal(Vec2 dir)
    {
        var len = dir.Length;
        return new Vec2(-dir.Y / len, dir.X / len);
    }

    private static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

    private static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;

    internal static Vec2? SegmentIntersection(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2)
    {
        var r = p2 - p;
        var s = q2 - q;
        var denom = Cross(r, s);
        if (Math.Abs(denom) < 1e-12 * Math.Max(1, r.Length * s.Length)) return null;
        var t = Cross(q - p, s) / denom;
        var u = Cross(q - p, r) / denom;
        const double eps = 1e-9;
        if (t < -eps || t > 1 + eps || u < -eps || u > 1 + eps) return null;
        return p + r * Math.Clamp(t, 0, 1);
    }
}
