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
    /// <param name="inward">El margen va hacia dentro: es el borde de un hueco (0.54).</param>
    /// <returns>Polígono cerrado de la línea de corte (sin repetir el primer punto).</returns>
    public static IReadOnlyList<Vec2> Build(IReadOnlyList<IReadOnlyList<Vec2>> edges, IReadOnlyList<double> seams, IReadOnlyList<DartFold>? darts = null,
        IReadOnlyList<SeamFold>? folds = null, IReadOnlyList<(double Start, double End)?>? tapers = null, IReadOnlyList<CornerShape>? corners = null,
        bool inward = false)
    {
        var n = edges.Count;
        if (n == 0 || seams.Count != n) throw new ArgumentException("Cada tramo necesita su margen.");

        var sew = SewLine(edges);
        var outward = Polygon.SignedArea(sew) >= 0 != inward ? -1.0 : 1.0; // antihorario: el exterior queda a la derecha
        var maxSeam = seams.Max();

        var offsets = Offsets(edges, seams, tapers, outward);

        var all = new List<SeamFold>();
        if (darts is not null) all.AddRange(darts.Select(d => DartToFold(edges, d)).OfType<SeamFold>());
        if (folds is not null) all.AddRange(folds);
        if (all.Count > 0) (edges, offsets) = MergeFolds(edges, seams, offsets, all, maxSeam);
        return Assemble(edges, offsets, maxSeam, outward, corners ?? []);
    }

    /// <summary>El corte de cada tramo sin recortar en las esquinas. En cuña, el margen va cambiando de un extremo a otro.</summary>
    internal static List<Vec2>[] Offsets(IReadOnlyList<IReadOnlyList<Vec2>> edges, IReadOnlyList<double> seams, IReadOnlyList<(double Start, double End)?>? tapers, double outward)
    {
        var offsets = new List<Vec2>[edges.Count];
        for (var i = 0; i < edges.Count; i++)
        {
            var clean = Polyline.Dedupe(edges[i]);
            if (seams[i] > 0) clean = WithoutHooks(clean);
            if (seams[i] <= 0 || clean.Count < 2) offsets[i] = clean;
            else if (tapers?[i] is { } taper) offsets[i] = Tapered(clean, taper.Start, taper.End, outward);
            else offsets[i] = Polyline.Offset(clean, outward * seams[i]).ToList();
            if (seams[i] > 0) TrimBack(offsets[i], clean);
        }
        return offsets;
    }

    /// <summary>Quita de las puntas del margen las décimas que vuelven hacia atrás (1.0.0): pasa por dentro de una curva que empieza girando muy de golpe.</summary>
    private static void TrimBack(List<Vec2> offset, List<Vec2> sew)
    {
        if (offset.Count < 3) return;
        var length = Polyline.Length(sew);
        for (var end = 0; end < 2; end++)
        {
            offset.Reverse();
            var tip = end == 0 ? sew[^1] : sew[0];
            var way = Polyline.AtDistance(sew, end == 0 ? Math.Max(length - 3, 0) : Math.Min(3, length)).Point - tip;
            var back = 0;
            for (var k = 1; k < offset.Count - 1 && offset[k].DistanceTo(offset[0]) < 1; k++)
                if (way.Dot(offset[k] - offset[k - 1]) <= 0) back = k;
            offset.RemoveRange(back > 0 ? 1 : 0, back);
            while (offset.Count > 2 && offset[1].DistanceTo(offset[0]) < 1 && way.Dot(offset[1] - offset[0]) <= 0) offset.RemoveAt(1);
        }
    }

    /// <summary>
    /// El tramo sin el gancho que puede hacer una curva en sus últimos milímetros (1.0.0): a la vista no se nota, pero el margen, que va a escuadra con la punta,
    /// saldría torcido. Un gancho gira mucho más en el último trecho que en el de al lado; una esquina redonda gira igual en los dos y no se toca.
    /// </summary>
    private static List<Vec2> WithoutHooks(List<Vec2> pts)
    {
        const double reach = 3, turnDeg = 8;
        if (pts.Count < 4 || Polyline.Length(pts) < 4 * reach) return pts;
        for (var end = 0; end < 2; end++)
        {
            pts.Reverse();
            double Way(double along)
            {
                var t = Polyline.AtDistance(pts, along).Tangent;
                return Math.Atan2(t.Y, t.X);
            }
            double Turn(double from, double to) => Math.Abs(Math.IEEERemainder(Way(to) - Way(from), 2 * Math.PI)) * 180 / Math.PI;
            if (Turn(0, reach) < turnDeg || Turn(0, reach) < 3 * Turn(reach, 2 * reach)) continue;
            var walked = 0.0;
            var keep = 1;
            while (keep < pts.Count - 1 && (walked += pts[keep - 1].DistanceTo(pts[keep])) < reach) keep++;
            // La punta sigue en recto hacia donde iba la curva antes del gancho, y las décimas que le falten para acabar en su sitio se reparten por los
            // primeros centímetros, donde ni se notan ni tuercen nada.
            var tip = pts[0];
            var way = pts[keep] - pts[keep + 1];
            pts[0] = pts[keep] + way * (tip.DistanceTo(pts[keep]) / way.Length);
            pts.RemoveRange(1, keep - 1);
            var miss = tip - pts[0];
            var spread = Math.Min(10 * reach, Polyline.Length(pts) / 2);
            var from = 0.0;
            var last = pts[0];
            for (var k = 0; k < pts.Count && (from += pts[k].DistanceTo(last)) < spread; k++)
            {
                last = pts[k];
                pts[k] += miss * (1 - from / spread);
            }
        }
        return pts;
    }

    private static List<Vec2> Tapered(List<Vec2> pts, double start, double end, double outward)
    {
        // El desplazamiento de 1 mm da hacia dónde va cada vértice (con su inglete); se escala con el margen de ese sitio.
        var unit = Polyline.Offset(pts, outward);
        var length = Polyline.Length(pts);
        var walked = 0.0;
        var result = new List<Vec2>(pts.Count);
        for (var i = 0; i < pts.Count; i++)
        {
            if (i > 0) walked += pts[i - 1].DistanceTo(pts[i]);
            result.Add(pts[i] + (unit[i] - pts[i]) * (start + (end - start) * (length > 0 ? walked / length : 0)));
        }
        return result;
    }

    internal static IReadOnlyList<Vec2> Assemble(IReadOnlyList<IReadOnlyList<Vec2>> edges, List<Vec2>[] offsets, double maxSeam,
        double outward, IReadOnlyList<CornerShape> corners)
    {
        var n = edges.Count;
        var middle = new IReadOnlyList<Vec2>?[n];
        // Recorte de cada esquina con los tramos sin modificar.
        var endCut = new (Vec2 Point, int KeepUpTo)[n];
        var startCut = new (Vec2 Point, int KeepFrom)[n];
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            var a = offsets[i];
            var b = offsets[j];
            var corner = edges[i][^1];
            if (corners.FirstOrDefault(c => c.At.NearlyEquals(corner, 1e-6)) is { } shape && CornerCut.Build(edges[i], edges[j], a, b, outward, shape) is { } cut)
            {
                endCut[i] = (cut.P1, cut.KeepUpTo);
                startCut[j] = (cut.P2, cut.KeepFrom);
                middle[i] = cut.Middle;
                continue;
            }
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
            foreach (var p in middle[i] ?? []) Add(result, p);
        }
        if (result.Count > 1 && result[^1].NearlyEquals(result[0])) result.RemoveAt(result.Count - 1);
        return RemoveCollinear(result);
    }

    // ---------- Pinzas y pliegues: tejado ----------

    /// <summary>Una pinza como pliegue de dos rectas: la pata A y la bisectriz; cerrarla lleva la pata B sobre la A.</summary>
    private static SeamFold? DartToFold(IReadOnlyList<IReadOnlyList<Vec2>> edges, DartFold d)
    {
        var n = edges.Count;
        if (d.LegAIndex < 0 || d.LegAIndex >= n) return null;
        var ib = (d.LegAIndex + 1) % n;
        var apex = edges[d.LegAIndex][^1];
        var (mouthA, mouthB) = (edges[d.LegAIndex][0], edges[ib][^1]);
        var (va, vb) = (mouthA - apex, mouthB - apex);
        if (va.Length < 1e-9 || vb.Length < 1e-9) return null;
        var close = Math.Atan2(vb.X * va.Y - vb.Y * va.X, vb.X * va.X + vb.Y * va.Y);
        var bisector = apex + va * (1 / va.Length) + vb * (1 / vb.Length);
        return new SeamFold(d.LegAIndex, ib, [(apex, mouthA), (apex, bisector)], Affine2.Rotation(apex, close), d.PressTowardA);
    }

    /// <summary>
    /// Sustituye cada grupo «tramo anterior, tela del pliegue, tramo siguiente» por un solo tramo cuyo margen es el
    /// corte con el pliegue doblado (tejado). Si no se puede calcular, el pliegue se deja con las esquinas normales.
    /// </summary>
    private static (IReadOnlyList<IReadOnlyList<Vec2>> Edges, List<Vec2>[] Offsets) MergeFolds(
        IReadOnlyList<IReadOnlyList<Vec2>> edges, IReadOnlyList<double> seams, List<Vec2>[] offsets, IReadOnlyList<SeamFold> folds, double maxSeam)
    {
        // Se juntan de uno en uno: el tramo entre dos pinzas seguidas es el «siguiente» de una y el «anterior» de la
        // otra, así que la segunda trabaja sobre el tramo ya juntado (con el tejado de la primera).
        var curEdges = edges.ToList();
        var curOffsets = offsets.ToList();
        var curSeams = seams.ToList();
        var map = Enumerable.Range(0, edges.Count).ToArray(); // tramo original → tramo actual (−1: dentro de un grupo)
        foreach (var f in folds)
        {
            var n = curEdges.Count;
            if (f.FirstEdgeIndex < 0 || f.FirstEdgeIndex >= map.Length || f.LastEdgeIndex < 0 || f.LastEdgeIndex >= map.Length || f.FoldLines.Count == 0) continue;
            var first = map[f.FirstEdgeIndex];
            var last = map[f.LastEdgeIndex];
            if (first < 0 || last < 0) continue;
            var ip = (first - 1 + n) % n;
            var inx = (last + 1) % n;
            var count = (inx - ip + n) % n + 1;
            if (count < 3 || count >= n) continue;
            if (curSeams[ip] <= 0 || curSeams[inx] <= 0 || curOffsets[ip].Count < 2 || curOffsets[inx].Count < 2) continue;
            var corner = curEdges[first][0];
            var reach = corner.DistanceTo(curEdges[last][^1]) + 4 * maxSeam + 1;
            var cut = f.TowardPrev
                ? Accordion(curOffsets[ip], curOffsets[inx], corner, f.FoldLines, f.Close, reach)
                : Reversed(Accordion(Reverse(curOffsets[inx]), Reverse(curOffsets[ip]), curEdges[last][^1],
                    [(f.Close.Inverse().Apply(f.FoldLines[0].Inner), f.Close.Inverse().Apply(f.FoldLines[0].Outer)), .. f.FoldLines.Skip(1).Reverse()],
                    f.Close.Inverse(), reach));
            if (cut is null) continue;

            // El grupo «anterior … siguiente» pasa a ser un solo tramo, en la posición del anterior; la lista empieza en él.
            IReadOnlyList<Vec2> merged = [.. Enumerable.Range(0, count).SelectMany(k => curEdges[(ip + k) % n])];
            var seam = Math.Min(curSeams[ip], curSeams[inx]);
            List<T> Rotated<T>(List<T> list) => [.. list.Skip(ip), .. list.Take(ip)];
            curEdges = Rotated(curEdges);
            curOffsets = Rotated(curOffsets);
            curSeams = Rotated(curSeams);
            curEdges.RemoveRange(1, count - 1);
            curOffsets.RemoveRange(1, count - 1);
            curSeams.RemoveRange(1, count - 1);
            curEdges[0] = merged;
            curOffsets[0] = cut;
            curSeams[0] = seam;
            for (var o = 0; o < map.Length; o++)
            {
                if (map[o] < 0) continue;
                var r = (map[o] - ip + n) % n;
                // El anterior y el siguiente forman el tramo juntado (pueden ser anterior o siguiente de otra pinza);
                // lo de en medio ya no se puede usar.
                map[o] = r == 0 || r == count - 1 ? 0 : r < count ? -1 : r - (count - 1);
            }
        }
        return (curEdges, curOffsets.ToArray());
    }

    private static List<Vec2> Reverse(List<Vec2> pts) => pts.AsEnumerable().Reverse().ToList();

    private static List<Vec2>? Reversed(List<Vec2>? pts)
    {
        pts?.Reverse();
        return pts;
    }

    /// <summary>
    /// Margen del borde de un pliegue (o pinza) doblado en acordeón hacia el lado del tramo anterior, y desplegado.
    /// Las capas j = 1..m se doblan con M_j = R_0 ∘ … ∘ R_{j−1} (R_k: reflejo sobre la recta k); M_m tiene que ser Close.
    /// </summary>
    private static List<Vec2>? Accordion(List<Vec2> prev, List<Vec2> next, Vec2 corner, IReadOnlyList<(Vec2 Inner, Vec2 Outer)> lines,
        Affine2 close, double reach)
    {
        var m = lines.Count;
        var fold = new Affine2[m + 1];
        fold[0] = Affine2.Identity;
        for (var j = 1; j <= m; j++)
        {
            var (a, b) = lines[j - 1];
            if (a.DistanceTo(b) < 1e-9) return null;
            fold[j] = Affine2.Reflection(a, b).Then(fold[j - 1]);
        }
        if (!fold[m].NearlyEquals(close)) return null;

        // Margen con el pliegue cerrado (lado del tramo anterior quieto).
        var closedNext = next.Select(close.Apply).ToList();
        List<Vec2> closed;
        if (FindCrossing(prev, closedNext, corner, reach) is { } hit)
            closed = [.. prev.Take(hit.SegA + 1), hit.Point, .. closedNext.Skip(hit.SegB + 1)];
        else if (prev[^1].NearlyEquals(closedNext[0]))
            closed = [.. prev, .. closedNext.Skip(1)];
        else if (ExtendToMeet(prev, closedNext, corner, reach) is { } near
            && near.DistanceTo(prev[^1]) + near.DistanceTo(closedNext[0]) <= 2.5 * prev[^1].DistanceTo(closedNext[0])
            && (prev[^1] - prev[^2]).Dot(near - prev[^1]) >= 0 && (closedNext[1] - closedNext[0]).Dot(near - closedNext[0]) <= 0)
            closed = [.. prev.Take(prev.Count - 1), near, .. closedNext.Skip(1)];
        else if (Follow(prev, closedNext, reach) is { } smooth)
            closed = smooth;
        else if (EndInto(prev, closedNext, corner, reach) is { } into)
            // Patas desiguales (1.0.0): al cerrar, un lado queda más adentro que el otro. Se alarga hasta dar con él, y lo que asoma por detrás se quita.
            closed = [.. prev, into.Point, .. closedNext.Skip(into.Seg + 1)];
        else if (EndInto(Reverse(closedNext), Reverse(prev), corner, reach) is { } back)
            closed = [.. prev.Take(prev.Count - 1 - back.Seg), back.Point, .. closedNext];
        else if (ExtendToMeet(prev, closedNext, corner, reach) is { } meet)
            closed = [.. prev.Take(prev.Count - 1), meet, .. closedNext.Skip(1)];
        else
            return null;

        // K: cruce con la primera recta. c_k: cruce con la recta k ya doblada, antes de K (capas sobre el lado anterior).
        double? Hit(int k, double? before)
        {
            var (inner, outer) = (fold[k].Apply(lines[k].Inner), fold[k].Apply(lines[k].Outer));
            var hits = RayHits(closed, inner, outer - inner);
            return before is double limit ? hits.Where(h => h < limit - 1e-12).Cast<double?>().DefaultIfEmpty(null).Max() : hits.Cast<double?>().DefaultIfEmpty(null).Min();
        }
        if (Hit(0, null) is not double k0) return null;
        var cuts = new double[m + 1];
        cuts[0] = cuts[m] = k0;
        for (var k = 1; k < m; k++)
        {
            if (Hit(k, k0) is not double c) return null;
            cuts[k] = c;
        }

        var result = new List<Vec2>();
        void Put(Vec2 p)
        {
            if (result.Count == 0 || !result[^1].NearlyEquals(p)) result.Add(p);
        }
        foreach (var p in Between(closed, 0, k0)) Put(p);
        for (var j = 1; j <= m; j++)
        {
            var back = fold[j].Inverse();
            foreach (var p in Between(closed, cuts[j - 1], cuts[j])) Put(back.Apply(p));
        }
        var open = close.Inverse();
        foreach (var p in Between(closed, k0, closed.Count - 1)) Put(open.Apply(p));
        return result;
    }

    /// <summary>Cruces de la polilínea con un rayo, como posición a lo largo de ella (índice del tramo + fracción).</summary>
    private static List<double> RayHits(List<Vec2> pts, Vec2 origin, Vec2 dir)
    {
        var hits = new List<double>();
        for (var i = 0; i < pts.Count - 1; i++)
        {
            var r = pts[i + 1] - pts[i];
            var den = r.X * dir.Y - r.Y * dir.X;
            if (Math.Abs(den) < 1e-12 * Math.Max(1, r.Length * dir.Length)) continue;
            var q = origin - pts[i];
            var t = (q.X * dir.Y - q.Y * dir.X) / den;
            var u = (q.X * r.Y - q.Y * r.X) / den;
            if (t < -1e-9 || t > 1 + 1e-9 || u < 0) continue;
            hits.Add(i + Math.Clamp(t, 0, 1));
        }
        return hits;
    }

    private static Vec2 At(List<Vec2> pts, double s)
    {
        var i = Math.Min((int)Math.Floor(s), pts.Count - 2);
        return pts[i] + (pts[i + 1] - pts[i]) * (s - i);
    }

    /// <summary>Trozo de la polilínea entre dos posiciones, en el sentido de <paramref name="from"/> a <paramref name="to"/>.</summary>
    private static List<Vec2> Between(List<Vec2> pts, double from, double to)
    {
        var list = new List<Vec2> { At(pts, from) };
        if (from < to)
            for (var i = (int)Math.Floor(from) + 1; i < to; i++) list.Add(pts[i]);
        else
            for (var i = (int)Math.Ceiling(from) - 1; i > to; i--) list.Add(pts[i]);
        list.Add(At(pts, to));
        return list;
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

    /// <summary>
    /// Las dos seguidas, si acaban cerca y <paramref name="b"/> sigue hacia donde iba <paramref name="a"/> (1.0.0): alargarlas no sirve, porque van a la par y
    /// se cortarían muy lejos o nunca. Lo de <paramref name="b"/> que quede por detrás del final de la otra se quita.
    /// </summary>
    private static List<Vec2>? Follow(List<Vec2> a, List<Vec2> b, double maxGap)
    {
        if (a.Count < 2 || b.Count < 2 || a[^1].DistanceTo(b[0]) > maxGap) return null;
        var way = a[^1] - a[^2];
        if (Math.Abs(Math.Atan2(way.Cross(b[1] - b[0]), way.Dot(b[1] - b[0]))) > 60 * Math.PI / 180) return null;
        way *= 1 / way.Length;
        double Ahead(Vec2 p) => way.Dot(p - a[^1]);
        // Si una va por fuera de la otra, se pasa de una a otra en diagonal, sin escalón.
        var from = Math.Abs(way.Cross(b[0] - a[^1]));
        var k = b.FindIndex(p => Ahead(p) > from);
        if (k < 0) return null;
        if (k == 0) return [.. a, .. b];
        var t = (from - Ahead(b[k - 1])) / (Ahead(b[k]) - Ahead(b[k - 1]));
        return [.. a, b[k - 1] + (b[k] - b[k - 1]) * t, .. b.Skip(k)];
    }

    /// <summary>Dónde da con <paramref name="b"/> el final de <paramref name="a"/> alargado en recto, y en qué tramo de ella.</summary>
    private static (Vec2 Point, int Seg)? EndInto(List<Vec2> a, List<Vec2> b, Vec2 corner, double maxReach)
    {
        if (a.Count < 2 || b.Count < 2) return null;
        var hits = RayHits(b, a[^1], a[^1] - a[^2]);
        if (hits.Count == 0) return null;
        var s = hits.Min();
        var at = At(b, s);
        return at.DistanceTo(corner) <= maxReach ? (at, Math.Min((int)Math.Floor(s), b.Count - 2)) : null;
    }

    private static Vec2? ExtendToMeet(List<Vec2> a, List<Vec2> b, Vec2 corner, double maxReach)
    {
        if (a.Count < 2 || b.Count < 2) return null; // un tramo que no mide nada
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
