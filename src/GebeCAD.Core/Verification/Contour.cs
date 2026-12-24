using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Verification;

/// <summary>Resultado de casar dos costuras: largo de cada una, diferencia y dónde caen sus piquetes (desde el primer punto).</summary>
public sealed record SeamComparison(double LengthA, double LengthB, double Difference, IReadOnlyList<double> NotchesA, IReadOnlyList<double> NotchesB);

/// <summary>Trozos de una costura que no se andan (0.54): cuánto se ha andado en cada sitio, y al revés.</summary>
public sealed class WalkSkips
{
    public WalkSkips(IEnumerable<(double A, double B)> ranges)
    {
        // Los que se pisan se juntan: si no, contarían dos veces.
        var list = new List<(double From, double To)>();
        foreach (var (from, to) in ranges.Select(r => (From: Math.Min(r.A, r.B), To: Math.Max(r.A, r.B))).Where(r => r.To - r.From > 0.01).OrderBy(r => r.From))
            if (list.Count > 0 && from <= list[^1].To) list[^1] = (list[^1].From, Math.Max(list[^1].To, to));
            else list.Add((from, to));
        Ranges = list;
    }

    public IReadOnlyList<(double From, double To)> Ranges { get; }

    /// <summary>Lo andado hasta un sitio de la costura. Dentro de un trozo saltado, lo que se llevaba al llegar a él.</summary>
    public double Walked(double along) => along - Ranges.Sum(r => Math.Clamp(along, r.From, r.To) - r.From);

    /// <summary>En qué sitio de la costura se está después de andar eso.</summary>
    public double Along(double walked)
    {
        foreach (var r in Ranges)
            if (walked > r.From + 1e-9) walked += r.To - r.From;
        return walked;
    }

    /// <summary>Los piquetes que no están dentro de un trozo saltado, medidos por lo andado.</summary>
    public IReadOnlyList<double> Kept(IEnumerable<double> at) => [.. at.Where(x => !Ranges.Any(r => x > r.From + 0.01 && x < r.To - 0.01)).Select(Walked)];
}

/// <summary>
/// Caminar una pieza por otra: las dos líneas de costura desde su punto de salida (la quieta hacia delante, la que camina
/// al revés, como quedan al coserlas) y, para cada distancia recorrida, dónde se pone la que camina.
/// </summary>
public sealed class WalkPath
{
    private readonly WalkSkips skipA, skipB;

    internal WalkPath(Vec2[] a, Vec2[] b, IReadOnlyList<double> notchesA, IReadOnlyList<double> notchesB, IEnumerable<(double, double)> skippedA, IEnumerable<(double, double)> skippedB)
    {
        PathA = a;
        PathB = b;
        (skipA, skipB) = (new WalkSkips(skippedA), new WalkSkips(skippedB));
        LengthA = skipA.Walked(Polyline.Length(a));
        LengthB = skipB.Walked(Polyline.Length(b));
        if (LengthA < 1 || LengthB < 1) throw new ArgumentException("No se puede saltar todo el contorno.");
        NotchesA = skipA.Kept(notchesA);
        NotchesB = skipB.Kept(notchesB);
    }

    /// <summary>Trozos que se saltan de cada pieza (0.54), para dibujarlos: por dónde van.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> SkippedA => [.. skipA.Ranges.Select(r => Polyline.Between(PathA, r.From, r.To))];
    public IReadOnlyList<IReadOnlyList<Vec2>> SkippedB => [.. skipB.Ranges.Select(r => Polyline.Between(PathB, r.From, r.To))];

    /// <summary>Lo recorrido en el sitio de la quieta más cercano a un punto.</summary>
    public double ClosestA(Vec2 at) => skipA.Walked(Polyline.Closest(PathA, at).Along);

    /// <summary>Costura de la pieza quieta desde la salida (cerrada, vuelve al principio).</summary>
    public IReadOnlyList<Vec2> PathA { get; }

    /// <summary>Costura de la que camina desde su salida, en el sentido en que se recorre.</summary>
    public IReadOnlyList<Vec2> PathB { get; }

    public double LengthA { get; }
    public double LengthB { get; }

    /// <summary>Piquetes de cada pieza: distancia desde la salida, en el sentido del recorrido.</summary>
    public IReadOnlyList<double> NotchesA { get; }
    public IReadOnlyList<double> NotchesB { get; }

    public Vec2 PointA(double s) => Polyline.AtDistance(PathA, skipA.Along(Wrap(s, LengthA))).Point;

    public Vec2 TangentA(double s) => Polyline.AtDistance(PathA, skipA.Along(Wrap(s, LengthA))).Tangent;

    public Vec2 PointB(double s) => Polyline.AtDistance(PathB, skipB.Along(Wrap(s, LengthB))).Point;

    /// <summary>Cómo mover la pieza que camina para que su punto a <paramref name="s"/> caiga sobre el de la quieta, con la costura encarada.</summary>
    public Affine2 At(double s)
    {
        var (pa, ta) = Polyline.AtDistance(PathA, skipA.Along(Wrap(s, LengthA)));
        var (pb, tb) = Polyline.AtDistance(PathB, skipB.Along(Wrap(s, LengthB)));
        var angle = Math.Atan2(ta.Y, ta.X) - Math.Atan2(tb.Y, tb.X);
        var r = Affine2.Rotation(pb, angle);
        return r with { T = r.T + (pa - pb) };
    }

    private static double Wrap(double s, double length) => length <= 0 ? 0 : Math.Clamp(s, 0, length);
}

/// <summary>Medidas por el contorno de una pieza (0.23 Verificar). Todo sobre la línea de costura, en mm.</summary>
public static class Contour
{
    /// <summary>Línea de costura cerrada y en sentido antihorario (el primer punto se repite al final).</summary>
    internal static Vec2[] Sew(PatternDocument doc, PieceEntity piece)
    {
        var sew = Polyline.Dedupe(doc.PieceSewLine(piece)).ToList();
        if (sew.Count > 1 && sew[0].NearlyEquals(sew[^1], 1e-9)) sew.RemoveAt(sew.Count - 1);
        if (Polygon.SignedArea(sew) < 0) sew.Reverse();
        sew.Add(sew[0]);
        return [.. sew];
    }

    public static (double Sew, double Cut) Perimeters(PatternDocument doc, PieceEntity piece)
    {
        var cut = doc.PieceCutLine(piece);
        return (Polyline.Length(Sew(doc, piece)), Polyline.Length([.. cut, cut[0]]));
    }

    /// <summary>Distancia por el contorno entre dos sitios (se llevan a la línea de costura): por un lado y por el otro.</summary>
    public static (double One, double Other) Between(PatternDocument doc, PieceEntity piece, Vec2 from, Vec2 to)
    {
        var sew = Sew(doc, piece);
        var length = Polyline.Length(sew);
        var d = Forward(Polyline.Closest(sew, from).Along, Polyline.Closest(sew, to).Along, length);
        return (d, length - d);
    }

    private static double Forward(double from, double to, double length)
    {
        var d = to - from;
        return d < 0 ? d + length : d;
    }

    /// <summary>Piquetes por orden del contorno y la distancia de cada uno al siguiente (el último, al primero).</summary>
    public static IReadOnlyList<(int From, int To, double Distance)> NotchGaps(PatternDocument doc, PieceEntity piece)
    {
        var along = NotchAlong(doc, piece);
        if (along.Count < 2) return [];
        var length = Polyline.Length(Sew(doc, piece));
        var order = along.OrderBy(x => x.Along).ToArray();
        return order.Select((x, k) => (x.Index, order[(k + 1) % order.Length].Index, Forward(x.Along, order[(k + 1) % order.Length].Along, length))).ToArray();
    }

    /// <summary>Dónde cae cada piquete en la línea de costura (distancia desde su inicio).</summary>
    private static List<(int Index, double Along)> NotchAlong(PatternDocument doc, PieceEntity piece)
    {
        var sew = Sew(doc, piece);
        var list = new List<(int, double)>();
        for (var i = 0; i < piece.Notches.Count; i++)
        {
            var n = piece.Notches[i];
            if (doc.FindLine(n.LineId) is not { } line || !piece.UsesLine(n.LineId)) continue;
            Vec2 at;
            if (n.Bisector)
            {
                try
                {
                    at = doc.NotchGeometry(piece, n).Inner;
                }
                catch (ArgumentException)
                {
                    continue;
                }
            }
            else
            {
                var poly = doc.LinePolyline(line);
                at = Polyline.AtDistance(poly, Math.Clamp(n.AlongMm, 0, Polyline.Length(poly))).Point;
            }
            list.Add((i, Polyline.Closest(sew, at).Along));
        }
        return list;
    }

    /// <summary>
    /// Casar costuras: el tramo de cada pieza entre sus dos sitios (por el lado más corto), su largo, la diferencia y los
    /// piquetes que caen en él (distancia desde el primer sitio).
    /// </summary>
    public static SeamComparison CompareSeams(PatternDocument doc, PieceEntity pieceA, Vec2 a1, Vec2 a2, PieceEntity pieceB, Vec2 b1, Vec2 b2)
    {
        var (la, na) = Stretch(doc, pieceA, a1, a2);
        var (lb, nb) = Stretch(doc, pieceB, b1, b2);
        return new SeamComparison(la, lb, Math.Abs(la - lb), na, nb);
    }

    private static (double Length, IReadOnlyList<double> Notches) Stretch(PatternDocument doc, PieceEntity piece, Vec2 p1, Vec2 p2)
    {
        var sew = Sew(doc, piece);
        var length = Polyline.Length(sew);
        var (s1, s2) = (Polyline.Closest(sew, p1).Along, Polyline.Closest(sew, p2).Along);
        var fwd = Forward(s1, s2, length);
        var forward = fwd <= length - fwd;
        var span = forward ? fwd : length - fwd;
        var notches = NotchAlong(doc, piece)
            .Select(n => forward ? Forward(s1, n.Along, length) : Forward(n.Along, s1, length))
            .Where(d => d <= span + 1e-6).Order().ToArray();
        return (span, notches);
    }

    /// <summary>
    /// Caminar: la pieza B rueda por el contorno de A desde sus dos puntos de salida. Por defecto B se recorre al revés
    /// (así quedan las dos piezas una al lado de la otra, como al coserlas); con <paramref name="reverseB"/> en false, igual.
    /// Los trozos de <paramref name="skipA"/> y <paramref name="skipB"/> no cuentan: se pasa de un sitio al otro sin andar (0.54).
    /// </summary>
    public static WalkPath Walk(PatternDocument doc, PieceEntity pieceA, Vec2 startA, PieceEntity pieceB, Vec2 startB, bool reverseB = true,
        IReadOnlyList<(Vec2 From, Vec2 To)>? skipA = null, IReadOnlyList<(Vec2 From, Vec2 To)>? skipB = null)
    {
        var a = FromPoint(Sew(doc, pieceA), startA, reverse: false);
        var b = FromPoint(Sew(doc, pieceB), startB, reverseB);
        var na = NotchAlong(doc, pieceA).Select(n => Polyline.Closest(a, Polyline.AtDistance(Sew(doc, pieceA), n.Along).Point).Along).Order().ToArray();
        var nb = NotchAlong(doc, pieceB).Select(n => Polyline.Closest(b, Polyline.AtDistance(Sew(doc, pieceB), n.Along).Point).Along).Order().ToArray();
        static IEnumerable<(double, double)> Ranges(Vec2[] path, IReadOnlyList<(Vec2 From, Vec2 To)>? skips) =>
            (skips ?? []).Select(x => (Polyline.Closest(path, x.From).Along, Polyline.Closest(path, x.To).Along));
        return new WalkPath(a, b, na, nb, Ranges(a, skipA), Ranges(b, skipB));
    }

    /// <summary>El contorno cerrado empezando (y acabando) en el sitio más cercano a <paramref name="start"/>.</summary>
    private static Vec2[] FromPoint(Vec2[] closed, Vec2 start, bool reverse)
    {
        var ring = closed.Take(closed.Length - 1).ToList();
        if (reverse) ring.Reverse();
        var loop = ring.Append(ring[0]).ToArray();
        var hit = Polyline.Closest(loop, start);
        var cum = new double[loop.Length];
        for (var i = 1; i < loop.Length; i++) cum[i] = cum[i - 1] + loop[i].DistanceTo(loop[i - 1]);
        // Primer vértice después del punto de salida; se da la vuelta y se vuelve al punto de salida.
        var startIdx = Array.FindIndex(cum, c => c > hit.Along + 1e-9);
        if (startIdx < 0) startIdx = loop.Length - 1;
        var result = new List<Vec2> { hit.Point };
        for (var i = startIdx; i < loop.Length; i++) result.Add(loop[i]);
        for (var i = 1; i < startIdx; i++) result.Add(loop[i]);
        result.Add(hit.Point);
        var clean = new List<Vec2>();
        foreach (var p in result)
            if (clean.Count == 0 || !clean[^1].NearlyEquals(p, 1e-9)) clean.Add(p);
        return [.. clean];
    }
}
