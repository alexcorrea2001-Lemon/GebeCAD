using GebeCAD.Core.Model;

namespace GebeCAD.Core.Geometry;

/// <summary>
/// Esquina especial que hay que dibujar en el margen: dónde está en la costura, su tipo y sus medidas. <c>OnPrevious</c>: se
/// refiere a la línea que llega a la esquina (si no, a la que sale). <c>Profile</c>: final del margen de la otra pieza, en
/// distancias por la línea desde la esquina (X) y hacia fuera (Y).
/// </summary>
public sealed record CornerShape(Vec2 At, CornerKind Kind, double Size, double Size2, bool OnPrevious, IReadOnlyList<Vec2>? Profile = null);

/// <summary>Calcula el corte del margen en una esquina especial (0.31).</summary>
internal static class CornerCut
{
    /// <summary>
    /// Resultado: se recorre el corte del tramo que llega hasta <c>P1</c> (tras su vértice <c>KeepUpTo</c>), los puntos de
    /// en medio, y desde <c>P2</c> el del tramo que sale (desde su vértice <c>KeepFrom</c>).
    /// </summary>
    public readonly record struct Result(Vec2 P1, int KeepUpTo, IReadOnlyList<Vec2> Middle, Vec2 P2, int KeepFrom);

    private readonly record struct Hit(Vec2 Point, int Segment);

    /// <param name="outward">−1 si el contorno va en sentido antihorario (fuera queda a la derecha), 1 si no.</param>
    public static Result? Build(IReadOnlyList<Vec2> sewA, IReadOnlyList<Vec2> sewB, List<Vec2> cutA, List<Vec2> cutB, double outward, CornerShape shape)
    {
        if (cutA.Count < 2 || cutB.Count < 2) return null;
        var (a, b) = (Polyline.Dedupe(sewA), Polyline.Dedupe(sewB));
        if (a.Count < 2 || b.Count < 2) return null;
        var p = a[^1];
        var (ta, tb) = ((a[^1] - a[^2]).Normalized(), (b[1] - b[0]).Normalized());
        Vec2 Out(Vec2 t) => new Vec2(-t.Y, t.X) * outward;
        var (na, nb) = (Out(ta), Out(tb));
        var (sa, sb) = ((cutA[^1] - p).Dot(na), (cutB[0] - p).Dot(nb));
        if (sa < 1e-6 && sb < 1e-6) return null;
        var step = shape.Kind is CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.SlantStep;
        // Las demás son para esquinas que salen hacia fuera.
        if (!step && ta.Cross(tb) * -outward < 0.02) return null;

        const double far = 100_000;
        var dirA = (cutA[^1] - cutA[^2]).Normalized();
        var dirB = (cutB[1] - cutB[0]).Normalized();
        Vec2[] ea = [.. cutA, cutA[^1] + dirA * far];
        Vec2[] eb = [cutB[0] - dirB * far, .. cutB];
        var u = (na + nb).Length < 1e-9 ? na : (na + nb).Normalized();
        var reach = 12 * Math.Max(sa, sb) + Math.Abs(shape.Size) + Math.Abs(shape.Size2) + (shape.Profile?.Max(q => q.Length) ?? 0) + 1;

        // Cruces de cada corte con una recta: el más cercano a la esquina.
        Hit? OnA(Vec2 origin, Vec2 dir) => Line(ea, origin, dir, p, reach);
        Hit? OnB(Vec2 origin, Vec2 dir) => Line(eb, origin, dir, p, reach);
        Hit? Meet() => Cross(ea, eb, p, reach)?.OnA;
        Hit AlongFrom(Vec2[] line, Vec2 from, double distance)
        {
            var at = Polyline.Closest(line, from).Along + distance;
            var walked = 0.0;
            for (var i = 0; i < line.Length - 1; i++)
            {
                var length = line[i].DistanceTo(line[i + 1]);
                if (at <= walked + length || i == line.Length - 2) return new Hit(line[i] + (line[i + 1] - line[i]) * (length > 0 ? (at - walked) / length : 0), i);
                walked += length;
            }
            return new Hit(line[^1], line.Length - 2);
        }
        Result? Make(Hit? first, IReadOnlyList<Vec2> middle, Hit? last) =>
            first is { } f && last is { } l ? new Result(f.Point, f.Segment, middle, l.Point, l.Segment) : null;

        var prev = shape.OnPrevious;
        // Línea de referencia: su dirección al salirse por la esquina y su lado de fuera.
        var (t, n, s) = prev ? (ta, na, sa) : (tb * -1, nb, sb);
        switch (shape.Kind)
        {
            case CornerKind.Slant:
                return Make(OnA(p, tb), [], OnB(p, ta));

            case CornerKind.Miter:
                if (Meet() is not { } tip || (tip.Point - p).Dot(u) <= shape.Size + 1e-6) return null;
                var across = new Vec2(-u.Y, u.X);
                return Make(OnA(p + u * shape.Size, across), [], OnB(p + u * shape.Size, across));

            case CornerKind.DoubleMiter:
                if (Meet() is not { } corner) return null;
                return Make(AlongFrom(ea, corner.Point, -shape.Size), [p + u * Math.Min(sa, sb)], AlongFrom(eb, corner.Point, shape.Size2));

            case CornerKind.Tab:
            case CornerKind.Extension:
            {
                if (s < 1e-6 || Cross(ea, eb, p, reach) is not { } x) return null;
                var end = x.OnA.Point + t * shape.Size;
                var width = shape.Size2 > 0 ? shape.Size2 : s;
                // La pestaña vuelve por su otro lado; la prolongación, en diagonal hasta donde llega la costura.
                var inner = shape.Kind == CornerKind.Tab ? end - n * width : p;
                Vec2[] ear = shape.Kind == CornerKind.Tab ? [end, inner] : [end];
                return prev ? Make(x.OnA, ear, OnB(inner, t)) : Make(OnA(inner, t), [.. ear.Reverse()], x.OnB);
            }

            case CornerKind.TrimmedMirror:
            {
                // El espejo, sin lo que se sale por la prolongación de la línea más que en el doblez (o más de lo escrito).
                if (Build(sewA, sewB, cutA, cutB, outward, shape with { Kind = CornerKind.Mirrored }) is not { } whole) return null;
                // Desde el doblez hasta el corte de la propia línea.
                List<Vec2> ear = prev ? [whole.P2, .. whole.Middle.Reverse(), whole.P1] : [whole.P1, .. whole.Middle, whole.P2];
                var limit = shape.Size > 0 ? shape.Size : (ear[0] - p).Dot(t);
                double X(Vec2 q) => (q - p).Dot(t);
                if (ear.All(q => X(q) <= limit + 1e-6)) return whole;
                if (X(ear[^1]) > limit + 1e-6 && (prev ? OnA(p + t * limit, n) : OnB(p + t * limit, n)) is null) return null;
                var kept = new List<Vec2>();
                if (X(ear[0]) > limit + 1e-6) kept.Add(p + t * limit);
                for (var i = 0; i < ear.Count - 1; i++)
                {
                    var (q, r) = (ear[i], ear[i + 1]);
                    if (i > 0 && X(q) <= limit + 1e-6) kept.Add(q);
                    if (X(q) <= limit - 1e-6 != X(r) <= limit - 1e-6 && Math.Abs(X(r) - X(q)) > 1e-9) kept.Add(q + (r - q) * ((limit - X(q)) / (X(r) - X(q))));
                }
                var end = X(ear[^1]) > limit + 1e-6 ? (prev ? OnA(p + t * limit, n) : OnB(p + t * limit, n))!.Value
                    : new Hit(ear[^1], prev ? whole.KeepUpTo : whole.KeepFrom);
                return prev ? new Result(end.Point, end.Segment, [.. kept.AsEnumerable().Reverse()], whole.P2, whole.KeepFrom)
                    : new Result(whole.P1, whole.KeepUpTo, kept, end.Point, end.Segment);
            }

            case CornerKind.Mirrored:
            {
                // Se dobla por la línea: el corte del otro lado, reflejado, es la forma del extremo.
                var fold = Affine2.Reflection(p, p + t);
                if (prev)
                {
                    if (OnB(p, t) is not { } knee) return null;
                    Vec2[] mirrored = [knee.Point, .. eb.Skip(knee.Segment + 1).Select(fold.Apply)];
                    if (FirstCross(mirrored, ea, reach) is not { } on) return null;
                    return Make(new Hit(on.Point, on.OnOther), [.. mirrored.Skip(1).Take(on.OnMirror).Reverse()], knee);
                }
                if (OnA(p, t) is not { } turn) return null;
                Vec2[] reflected = [turn.Point, .. ea.Take(turn.Segment + 1).Reverse().Select(fold.Apply)];
                if (FirstCross(reflected, eb, reach) is not { } hit) return null;
                return Make(turn, [.. reflected.Skip(1).Take(hit.OnMirror)], new Hit(hit.Point, hit.OnOther));
            }

            case CornerKind.Frame:
            {
                // Doblados los dos márgenes, sus bordes tienen que caer en la mitad del ángulo, por dentro.
                Vec2 Reflect(Vec2 v, Vec2 axis) => axis * (2 * v.Dot(axis)) - v;
                var (la, lb) = (Reflect(u * -1, ta), Reflect(u * -1, tb));
                var sin = Math.Abs(la.Cross(u));
                var vertex = p + u * (sin > 1e-6 ? shape.Size / sin : 0);
                return Make(OnA(vertex, la), [vertex], OnB(vertex, lb));
            }

            case CornerKind.Envelope:
            {
                // Doblados los dos márgenes, sus cortes se juntan en un sitio de dentro: la unión va de la esquina a él.
                var cross = na.Cross(nb);
                if (sa < 1e-6 || sb < 1e-6 || Math.Abs(cross) < 1e-6) return null;
                var inner = new Vec2((-sa * nb.Y + sb * na.Y) / cross, (-sb * na.X + sa * nb.X) / cross).Normalized();
                Vec2 Reflect(Vec2 v, Vec2 axis) => axis * (2 * v.Dot(axis)) - v;
                var (la, lb) = (Reflect(inner, ta), Reflect(inner, tb));
                // Cada corte se separa de la esquina lo que se deja para coser la unión, hacia la punta.
                Vec2 Aside(Vec2 dir) => new Vec2(-dir.Y, dir.X) is var side && side.Dot(u) >= 0 ? side : side * -1;
                var (pa, pb) = (p + Aside(la) * shape.Size, p + Aside(lb) * shape.Size);
                var den = la.Cross(lb);
                var vertex = Math.Abs(den) < 1e-6 ? pa : pa + la * ((pb - pa).Cross(lb) / den);
                return Make(OnA(vertex, la), [vertex], OnB(vertex, lb));
            }

            case CornerKind.SlantStep:
            {
                // A escuadra con la línea de referencia, hasta su corte; por la otra, en diagonal.
                if (OnA(p, n) is not { } onA || OnB(p, n) is not { } onB) return null;
                var run = shape.Size > 0 ? shape.Size : Math.Abs(sa - sb);
                return prev ? Make(onA, [], AlongFrom(eb, onB.Point, run)) : Make(AlongFrom(ea, onA.Point, -run), [], onB);
            }

            case CornerKind.PerpendicularStep:
                return Make(OnA(p, n), [], OnB(p, n));

            case CornerKind.BisectStep:
                return Make(OnA(p, u), [], OnB(p, u));

            case CornerKind.Squared:
            case CornerKind.MatchSquared:
            {
                if (s < 1e-6 || (prev ? OnB(p, t) : OnA(p, t)) is not { } knee) return null;
                var end = shape.Size > 0 ? p + t * shape.Size : knee.Point;
                var top = prev ? OnA(end, n) : OnB(end, n);
                Vec2[] back = end.NearlyEquals(knee.Point, 1e-6) ? [] : [end];
                return prev ? Make(top, back, knee) : Make(knee, back, top);
            }

            case CornerKind.MatchSeam:
            {
                if (s < 1e-6 || shape.Profile is not { Count: > 1 } profile || (prev ? OnB(p, t) : OnA(p, t)) is not { } knee) return null;
                var copied = profile.Select(q => p + t * q.X + n * q.Y).ToList();
                // Con más margen que la otra, la forma sigue recta hasta el corte propio.
                copied.Insert(0, copied[0] + (copied[0] - copied[1]).Normalized() * far);
                if (Cross(copied, prev ? ea : eb, p, reach) is not { } x) return null;
                Vec2[] rest = [.. copied.Skip(x.OnA.Segment + 1)];
                return prev ? Make(x.OnB, rest, knee) : Make(knee, [.. rest.Reverse()], x.OnB);
            }

            default:
                return null;
        }
    }

    /// <summary>
    /// Final del margen de una línea en esa esquina, para casar otra pieza: de su corte hasta la prolongación de la costura,
    /// en distancias desde la esquina (por la línea; hacia fuera).
    /// </summary>
    public static IReadOnlyList<Vec2>? Profile(IReadOnlyList<Vec2> sewA, IReadOnlyList<Vec2> sewB, List<Vec2> cutA, List<Vec2> cutB, double outward, CornerShape? shape, bool onPrevious)
    {
        var (a, b) = (Polyline.Dedupe(sewA), Polyline.Dedupe(sewB));
        if (cutA.Count < 2 || cutB.Count < 2 || a.Count < 2 || b.Count < 2) return null;
        var p = a[^1];
        const double far = 100_000;
        var made = shape is null ? null : Build(sewA, sewB, cutA, cutB, outward, shape);
        if (made is null)
        {
            Vec2[] ea = [.. cutA, cutA[^1] + (cutA[^1] - cutA[^2]).Normalized() * far];
            Vec2[] eb = [cutB[0] - (cutB[1] - cutB[0]).Normalized() * far, .. cutB];
            if (Cross(ea, eb, p, 12 * Math.Max(p.DistanceTo(cutA[^1]), p.DistanceTo(cutB[0])) + 1) is not { } x) return null;
            made = new Result(x.OnA.Point, x.OnA.Segment, [], x.OnA.Point, x.OnB.Segment);
        }
        var r = made.Value;
        List<Vec2> path = onPrevious
            ? [r.P1, .. r.Middle, r.P2, .. cutB.Skip(r.KeepFrom)]
            : [r.P2, .. r.Middle.Reverse(), r.P1, .. cutA.Take(r.KeepUpTo + 1).Reverse()];
        var t = onPrevious ? (a[^1] - a[^2]).Normalized() : (b[0] - b[1]).Normalized();
        var forward = onPrevious ? t : t * -1;
        var n = new Vec2(-forward.Y, forward.X) * outward;
        var local = new List<Vec2>();
        foreach (var q in path)
        {
            var here = new Vec2((q - p).Dot(t), (q - p).Dot(n));
            if (local.Count > 0 && here.NearlyEquals(local[^1])) continue;
            if (here.Y > 1e-6)
            {
                local.Add(here);
                continue;
            }
            // Llega a la prolongación de la costura.
            if (local.Count == 0) return null;
            var k = local[^1].Y / (local[^1].Y - here.Y);
            local.Add(local[^1] + (here - local[^1]) * k);
            return local;
        }
        return null;
    }

    private static Hit? Line(Vec2[] poly, Vec2 origin, Vec2 dir, Vec2 near, double reach)
    {
        Hit? best = null;
        var distance = reach;
        for (var i = 0; i < poly.Length - 1; i++)
        {
            var r = poly[i + 1] - poly[i];
            var den = r.Cross(dir);
            if (Math.Abs(den) < 1e-9 * Math.Max(1, r.Length)) continue;
            var k = (origin - poly[i]).Cross(dir) / den;
            if (k is < -1e-9 or > 1 + 1e-9) continue;
            var at = poly[i] + r * Math.Clamp(k, 0, 1);
            if (at.DistanceTo(near) > distance) continue;
            (best, distance) = (new Hit(at, i), at.DistanceTo(near));
        }
        return best;
    }

    /// <summary>Cruce de dos polilíneas más cercano a la esquina.</summary>
    private static (Hit OnA, Hit OnB)? Cross(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, Vec2 near, double reach)
    {
        (Hit, Hit)? best = null;
        var distance = reach;
        for (var i = 0; i < a.Count - 1; i++)
        for (var j = 0; j < b.Count - 1; j++)
        {
            if (SegmentCross(a[i], a[i + 1], b[j], b[j + 1]) is not { } at || at.DistanceTo(near) > distance) continue;
            (best, distance) = ((new Hit(at, i), new Hit(at, j)), at.DistanceTo(near));
        }
        return best;
    }

    /// <summary>Primer sitio en el que la forma reflejada toca el otro corte, recorriéndola desde el doblez.</summary>
    private static (Vec2 Point, int OnMirror, int OnOther)? FirstCross(Vec2[] mirrored, Vec2[] other, double reach)
    {
        for (var i = 0; i < mirrored.Length - 1; i++)
        {
            (Vec2 Point, int OnMirror, int OnOther)? best = null;
            for (var j = 0; j < other.Length - 1; j++)
                if (SegmentCross(mirrored[i], mirrored[i + 1], other[j], other[j + 1]) is { } at && at.DistanceTo(mirrored[0]) <= reach
                    && (best is null || at.DistanceTo(mirrored[i]) < best.Value.Point.DistanceTo(mirrored[i])))
                    best = (at, i, j);
            if (best is not null) return best;
        }
        return null;
    }

    private static Vec2? SegmentCross(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2)
    {
        var (r, s) = (p2 - p, q2 - q);
        var den = r.Cross(s);
        if (Math.Abs(den) < 1e-12 * Math.Max(1, r.Length * s.Length)) return null;
        var (t, k) = ((q - p).Cross(s) / den, (q - p).Cross(r) / den);
        return t is < -1e-9 or > 1 + 1e-9 || k is < -1e-9 or > 1 + 1e-9 ? null : p + r * Math.Clamp(t, 0, 1);
    }
}
