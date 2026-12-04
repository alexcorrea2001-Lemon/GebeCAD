namespace GebeCAD.Core.Geometry;

/// <summary>
/// Línea de corte de una pieza: cada tramo del contorno (línea de costura) se desplaza hacia fuera
/// su margen; en cada esquina los tramos se recortan donde se cruzan o se prolongan hasta cortarse.
/// </summary>
/// <summary>
/// Pliegue (o pinza) que se dobla para cortar el margen. Los tramos <c>FirstEdgeIndex</c>..<c>LastEdgeIndex</c> son la
/// tela del pliegue en el borde; el anterior y el siguiente, el borde a cada lado. <c>FoldLines</c>: rectas de doblez
/// (punto interior, punto en el borde) de la 0 a la m − 1, empezando junto al tramo anterior; la última recta del
/// pliegue es <c>Close⁻¹(FoldLines[0])</c>. <c>Close</c> lleva el lado del tramo siguiente a su sitio con el pliegue
/// cerrado. <c>TowardPrev</c>: se plancha hacia el lado del tramo anterior.
/// </summary>
public sealed record SeamFold(int FirstEdgeIndex, int LastEdgeIndex, IReadOnlyList<(Vec2 Inner, Vec2 Outer)> FoldLines, Affine2 Close, bool TowardPrev);

/// <summary>Pinza en el contorno para el margen: índice de la pata A (la B es la siguiente) y lado de planchado.</summary>
public readonly record struct DartFold(int LegAIndex, bool PressTowardA);

public static class SeamOutline
{
    /// <param name="edges">Tramos del contorno en orden; el final de cada uno es el inicio del siguiente y el último cierra con el primero.</param>
    /// <param name="seams">Margen de cada tramo en mm (0 = sin margen).</param>
    /// <returns>Polígono cerrado de la línea de corte (sin repetir el primer punto).</returns>
    public static IReadOnlyList<Vec2> Build(IReadOnlyList<IReadOnlyList<Vec2>> edges, IReadOnlyList<double> seams, IReadOnlyList<DartFold>? darts = null,
        IReadOnlyList<SeamFold>? folds = null)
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

        if (darts is { Count: > 0 }) (edges, offsets) = MergeDarts(edges, seams, offsets, darts, maxSeam);
        return Assemble(edges, offsets, maxSeam);
    }

    private static IReadOnlyList<Vec2> Assemble(IReadOnlyList<IReadOnlyList<Vec2>> edges, List<Vec2>[] offsets, double maxSeam)
    {
        var n = edges.Count;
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

    // ---------- Pinzas: tejado ----------

    /// <summary>
    /// Sustituye cada grupo «tramo anterior, pata A, pata B, tramo siguiente» de una pinza por un solo tramo cuyo
    /// margen es el corte con la pinza plegada (tejado). Si no se puede calcular, la pinza se deja como esquinas.
    /// </summary>
    private static (IReadOnlyList<IReadOnlyList<Vec2>> Edges, List<Vec2>[] Offsets) MergeDarts(
        IReadOnlyList<IReadOnlyList<Vec2>> edges, IReadOnlyList<double> seams, List<Vec2>[] offsets, IReadOnlyList<DartFold> darts, double maxSeam)
    {
        var n = edges.Count;
        if (n < 5) return (edges, offsets);
        var used = new bool[n];
        var groups = new Dictionary<int, List<Vec2>>(); // índice del tramo anterior → margen del grupo
        foreach (var d in darts)
        {
            var ia = d.LegAIndex;
            if (ia < 0 || ia >= n) continue;
            var ib = (ia + 1) % n;
            var ip = (ia - 1 + n) % n;
            var inx = (ia + 2) % n;
            if (inx == ip || used[ip] || used[ia] || used[ib] || used[inx]) continue;
            if (seams[ip] <= 0 || seams[inx] <= 0 || offsets[ip].Count < 2 || offsets[inx].Count < 2) continue;
            var reach = edges[ia][0].DistanceTo(edges[ib][^1]) + 4 * maxSeam + 1;
            var cut = Tejado(offsets[ip], offsets[inx], edges[ia][^1], edges[ia][0], edges[ib][^1], d.PressTowardA, reach);
            if (cut is null) continue;
            used[ip] = used[ia] = used[ib] = used[inx] = true;
            groups[ip] = cut;
        }
        if (groups.Count == 0) return (edges, offsets);

        // Empieza en un tramo que no está en medio de un grupo.
        var interior = new HashSet<int>(groups.Keys.SelectMany(ip => new[] { (ip + 1) % n, (ip + 2) % n, (ip + 3) % n }));
        var start = Enumerable.Range(0, n).First(i => !interior.Contains(i));
        var newEdges = new List<IReadOnlyList<Vec2>>();
        var newOffsets = new List<List<Vec2>>();
        for (var k = 0; k < n; k++)
        {
            var i = (start + k) % n;
            if (groups.TryGetValue(i, out var cut))
            {
                newEdges.Add([.. edges[i], .. edges[(i + 1) % n], .. edges[(i + 2) % n], .. edges[(i + 3) % n]]);
                newOffsets.Add(cut);
                k += 3;
            }
            else
            {
                newEdges.Add(edges[i]);
                newOffsets.Add(offsets[i]);
            }
        }
        return (newEdges, newOffsets.ToArray());
    }

    /// <summary>
    /// Margen del borde que rodea una pinza, cortado con la pinza cerrada y planchada hacia un lado, y desplegado.
    /// <paramref name="prev"/> y <paramref name="next"/> son los márgenes de los tramos de borde de cada lado.
    /// </summary>
    private static List<Vec2>? Tejado(List<Vec2> prev, List<Vec2> next, Vec2 apex, Vec2 mouthA, Vec2 mouthB, bool towardA, double reach)
    {
        if (!towardA)
        {
            // Planchada hacia B = planchada hacia A recorriendo el borde al revés.
            var r = Tejado(next.AsEnumerable().Reverse().ToList(), prev.AsEnumerable().Reverse().ToList(), apex, mouthB, mouthA, true, reach);
            r?.Reverse();
            return r;
        }
        var va = mouthA - apex;
        var vb = mouthB - apex;
        if (va.Length < 1e-9 || vb.Length < 1e-9) return null;
        var close = Math.Atan2(vb.X * va.Y - vb.Y * va.X, vb.X * va.X + vb.Y * va.Y); // lleva la pata B sobre la A
        Vec2 Rotate(Vec2 p, double a)
        {
            var (c, sn) = (Math.Cos(a), Math.Sin(a));
            var v = p - apex;
            return apex + new Vec2(v.X * c - v.Y * sn, v.X * sn + v.Y * c);
        }
        var ua = va * (1 / va.Length);
        Vec2 ReflectA(Vec2 p)
        {
            var v = p - apex;
            var k = v.X * ua.X + v.Y * ua.Y;
            return apex + ua * (2 * k) - v;
        }

        // Margen con la pinza cerrada (lado A quieto).
        var rotated = next.Select(p => Rotate(p, close)).ToList();
        List<Vec2> closed;
        if (FindCrossing(prev, rotated, mouthA, reach) is { } hit)
            closed = [.. prev.Take(hit.SegA + 1), hit.Point, .. rotated.Skip(hit.SegB + 1)];
        else if (prev[^1].NearlyEquals(rotated[0]))
            closed = [.. prev, .. rotated.Skip(1)];
        else if (ExtendToMeet(prev, rotated, mouthA, reach) is { } meet)
            closed = [.. prev.Take(prev.Count - 1), meet, .. rotated.Skip(1)];
        else
            return null;

        // K: donde ese margen cruza la prolongación de la pata A. J: donde cruza el pliegue (la bisectriz reflejada).
        var bis = ua + vb * (1 / vb.Length);
        var fold = ReflectA(apex + bis) - apex;
        if (RayHit(closed, mouthA, va, 0, closed.Count - 2, first: true) is not { } k) return null;
        if (RayHit(closed, apex, fold, 0, k.Seg, first: false) is not { } j) return null;
        if (j.Seg == k.Seg && j.T > k.T) return null;

        var result = new List<Vec2>();
        void Put(Vec2 p)
        {
            if (result.Count == 0 || !result[^1].NearlyEquals(p)) result.Add(p);
        }
        // Lado A: tal cual hasta K.
        for (var i = 0; i <= k.Seg; i++) Put(closed[i]);
        Put(k.Point);
        // Capa de la mitad A: de K a J, reflejada sobre la pata A (llega a la punta, sobre la bisectriz).
        for (var i = k.Seg; i > j.Seg; i--) Put(ReflectA(closed[i]));
        Put(ReflectA(j.Point));
        // Capa de la mitad B y lado B: de J en adelante, deshaciendo el cierre.
        Put(Rotate(j.Point, -close));
        for (var i = j.Seg + 1; i <= k.Seg; i++) Put(Rotate(closed[i], -close));
        Put(Rotate(k.Point, -close));
        for (var i = k.Seg + 1; i < closed.Count; i++) Put(Rotate(closed[i], -close));
        return result;
    }

    /// <summary>Cruce de la polilínea (segmentos <paramref name="from"/>..<paramref name="to"/>) con un rayo; el primero o el último.</summary>
    private static (Vec2 Point, int Seg, double T)? RayHit(List<Vec2> pts, Vec2 origin, Vec2 dir, int from, int to, bool first)
    {
        (Vec2, int, double)? found = null;
        for (var i = from; i <= to && i < pts.Count - 1; i++)
        {
            var r = pts[i + 1] - pts[i];
            var den = r.X * dir.Y - r.Y * dir.X;
            if (Math.Abs(den) < 1e-12 * Math.Max(1, r.Length * dir.Length)) continue;
            var q = origin - pts[i];
            var t = (q.X * dir.Y - q.Y * dir.X) / den;
            var u = (q.X * r.Y - q.Y * r.X) / den;
            if (t < -1e-9 || t > 1 + 1e-9 || u < 0) continue;
            found = (pts[i] + r * Math.Clamp(t, 0, 1), i, t);
            if (first) return found;
        }
        return found;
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
