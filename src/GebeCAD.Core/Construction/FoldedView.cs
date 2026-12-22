using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Trozo de una pieza plegada: su borde con la pieza extendida y cómo se mueve al plegarla.</summary>
public sealed record FoldedPanel(IReadOnlyList<Vec2> Loop, Affine2 Move)
{
    public bool Moves => Move != Affine2.Identity;

    /// <summary>Su borde, donde se ve.</summary>
    public IReadOnlyList<Vec2> Seen => [.. Loop.Select(Move.Apply)];
}

/// <summary>Qué es cada línea de una pieza plegada.</summary>
public enum FoldedPart
{
    Contour,
    Cut,
    Inner,
    InnerFold,
    Pleat,
    Notch,
    Grain,
    Fold,
}

/// <summary>Trozo de línea donde se ve. <c>Moved</c>: va en la parte plegada.</summary>
public sealed record FoldedLine(FoldedPart Part, IReadOnlyList<Vec2> Points, bool Moved);

/// <summary>
/// Cómo se ve una pieza plegada (0.38): la línea de corte se parte por los dobleces y cada trozo se refleja, se gira o se desplaza. Todo lo de la
/// pieza (contorno, corte, líneas, piquetes, taladros, hilo) va con el trozo en el que está.
/// </summary>
public sealed class FoldedView
{
    private const double On = 0.01;

    private readonly List<(IReadOnlyList<Vec2> Loop, Affine2 Move, bool Hidden)> parts = [];
    private readonly List<(Vec2 A, Vec2 B)> borders = [];
    private readonly List<(Vec2 A, Vec2 B)> folds = [];
    private readonly List<FoldedLine> lines = [];
    private readonly List<Drill> drills = [];
    private readonly Dictionary<int, Vec2> points = [];

    private FoldedView() { }

    /// <summary>Los trozos en que queda, primero los que no se mueven.</summary>
    public IReadOnlyList<FoldedPanel> Panels { get; private set; } = [];

    public IReadOnlyList<FoldedLine> Lines => lines;

    /// <summary>Los taladros, donde se ven.</summary>
    public IReadOnlyList<Drill> Drills => drills;

    /// <summary>Los puntos de la pieza que se ven en otro sitio, y dónde.</summary>
    public IReadOnlyDictionary<int, Vec2> Points => points;

    /// <summary>Los dobleces, con la pieza extendida: de borde a borde.</summary>
    public IReadOnlyList<(Vec2 A, Vec2 B)> FoldLines => folds;

    /// <summary>La pieza plegada, o null si no lo está (o si ha cambiado tanto que ya no se puede plegar por ahí).</summary>
    public static FoldedView? Of(PatternDocument doc, PieceEntity piece)
    {
        if (doc.FoldOf(piece.Id) is not { } fold) return null;
        try
        {
            return Build(doc, piece, fold);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>¿Se ve ese sitio dentro de la pieza plegada?</summary>
    public bool Contains(Vec2 at) => Panels.Any(p => Polygon.Contains(p.Loop, p.Move.Inverse().Apply(at)));

    internal static FoldedView Build(PatternDocument doc, PieceEntity piece, PieceFold fold)
    {
        var view = new FoldedView();
        view.Cut(doc, piece, fold);
        view.Panels = [.. view.parts.Where(p => !p.Hidden).Select(p => new FoldedPanel(p.Loop, p.Move)).OrderBy(p => p.Moves)];
        view.Fill(doc, piece);
        return view;
    }

    // ---------- Partir la pieza y decir cómo se mueve cada trozo ----------

    private void Cut(PatternDocument doc, PieceEntity piece, PieceFold fold)
    {
        var pose = doc.PoseOf(piece.Id);
        var own = piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => doc.LineOf(id).PointIds).ToHashSet();
        var p = fold.Points.Select(x => x.PointId is int id && own.Contains(id) ? doc.PointOf(id).Position : pose.Apply(x.At)).ToArray();
        IReadOnlyList<Vec2> cut = doc.PieceCutLine(piece), sew = doc.PieceSewLine(piece);
        switch (fold.Kind)
        {
            case FoldKind.Line:
                Crease(cut, sew, p[0], p[1], (p[0] + p[1]) * 0.5, p[2]);
                break;
            case FoldKind.Grain:
                Crease(cut, sew, piece.GrainStart, piece.GrainEnd, (piece.GrainStart + piece.GrainEnd) * 0.5, p[0]);
                break;
            case FoldKind.LineToLine:
                var (a, b) = Between(p[0], p[1], p[2], p[3]);
                Crease(cut, sew, a, b, (a + b) * 0.5, p[4]);
                break;
            case FoldKind.MatchPoints:
                if (p[0].DistanceTo(p[1]) < 1) throw new ArgumentException("Los dos puntos están en el mismo sitio.");
                var middle = (p[0] + p[1]) * 0.5;
                Crease(cut, sew, middle, middle + Across(p[1] - p[0]), middle, p[1]);
                break;
            case FoldKind.Edge:
                Edge(cut, sew, p[0], p[1], p[2]);
                break;
            case FoldKind.Dart:
                DartOf(doc, piece, cut, sew, fold.Points[0].PointId ?? 0);
                break;
            default:
                PleatsOf(cut, sew, p);
                break;
        }
    }

    private static Vec2 Across(Vec2 d) => new Vec2(-d.Y, d.X) * (1 / d.Length);

    /// <summary>Doblez que lleva una línea encima de otra: por la mitad de cada pareja de extremos; si comparten uno, por la mitad del ángulo.</summary>
    private static (Vec2 A, Vec2 B) Between(Vec2 a1, Vec2 a2, Vec2 b1, Vec2 b2)
    {
        const string none = "Esas dos líneas no se pueden poner una encima de la otra.";
        if (b1.DistanceTo(b2) < On) (a1, a2, b1, b2) = (b1, b2, a1, a2);
        if (a1.DistanceTo(a2) < On)
        {
            var (u, v) = (b1 - a1, b2 - a1);
            if (u.Length < 1 || v.Length < 1) throw new ArgumentException(none);
            var half = u * (1 / u.Length) + v * (1 / v.Length);
            if (half.Length < 1e-6) half = Across(u);
            if (Math.Abs(u.X * v.Y - u.Y * v.X) < 1e-6 * u.Length * v.Length && u.Dot(v) > 0) throw new ArgumentException(none);
            return (a1, a1 + half * (Math.Min(u.Length, v.Length) / half.Length));
        }
        var (a, b) = ((a1 + a2) * 0.5, (b1 + b2) * 0.5);
        return a.DistanceTo(b) >= 1 ? (a, b) : throw new ArgumentException(none);
    }

    /// <summary>Un doblez por la recta a–b, de borde a borde por donde está <paramref name="near"/>; se pliega el lado de <paramref name="side"/>.</summary>
    private void Crease(IReadOnlyList<Vec2> cut, IReadOnlyList<Vec2> sew, Vec2 a, Vec2 b, Vec2 near, Vec2 side)
    {
        if (a.DistanceTo(b) < 0.5) throw new ArgumentException("Esa línea es demasiado corta para plegar por ella.");
        var fold = Chord(sew, a, b, near) ?? throw new ArgumentException("El doblez no pasa por dentro de la pieza.");
        var (p, q) = Chord(cut, a, b, (fold.A + fold.B) * 0.5) ?? throw new ArgumentException("El doblez no pasa por dentro de la pieza.");
        TwoSides(cut, [p, q], side, Affine2.Reflection(a, b));
        folds.Add(fold);
    }

    private void TwoSides(IReadOnlyList<Vec2> cut, IReadOnlyList<Vec2> path, Vec2 side, Affine2 move)
    {
        var (one, other) = Split(cut, path);
        if (Away(one, side) < Away(other, side)) (one, other) = (other, one);
        parts.Add((one, Affine2.Identity, false));
        parts.Add((other, move, false));
        Border(path, true, true);
    }

    private void Edge(IReadOnlyList<Vec2> cut, IReadOnlyList<Vec2> sew, Vec2 a, Vec2 b, Vec2 side)
    {
        Vec2[] ring = [.. sew, sew[0]];
        (a, b) = (Polyline.Closest(ring, a).Point, Polyline.Closest(ring, b).Point);
        if (a.DistanceTo(b) < 1) throw new ArgumentException("Los dos puntos están en el mismo sitio.");
        var middle = (a + b) * 0.5;
        if (Polyline.Closest(ring, middle).Distance < 0.05 || Enumerable.Range(1, 15).Select(k => a + (b - a) * (k / 16.0)).Any(x => !Polygon.Contains(sew, x) && Polyline.Closest(ring, x).Distance > 0.1))
            throw new ArgumentException("La recta entre esos dos puntos tiene que ir por dentro de la pieza.");
        var u = (b - a) * (1 / a.DistanceTo(b));
        // Hasta el corte: siguiendo recto o, en una esquina hacia dentro (seguir recto sería cortar más pieza), por lo más corto.
        IReadOnlyList<Vec2> Out(Vec2 from, Vec2 way)
        {
            if (Away(cut, from, rim: true) < On) return [from];
            if (Ray(cut, from, way, 0) is { } hit && !Polygon.Contains(sew, from + way * Math.Min(0.5, from.DistanceTo(hit) / 2))) return [from, hit];
            return [from, Polyline.Closest([.. cut, cut[0]], from).Point];
        }
        TwoSides(cut, [.. Out(a, u * -1).Reverse(), .. Out(b, u)], side, Affine2.Reflection(a, b));
        folds.Add((a, b));
    }

    private void DartOf(PatternDocument doc, PieceEntity piece, IReadOnlyList<Vec2> cut, IReadOnlyList<Vec2> sew, int apexId)
    {
        const string none = "Esa pinza no se puede cerrar: la pieza no llega al otro lado de su punta.";
        if (piece.Darts.Where(x => x.ApexPointId == apexId).Select(x => (Dart?)x).FirstOrDefault() is not { } dart) throw new ArgumentException("Elige una pinza de la pieza.");
        var s = DartGeometry.Shape(doc, piece, dart);
        if (s.LengthMm < 1) throw new ArgumentException("Esa pinza es demasiado corta.");
        var way = (s.Apex - s.MouthCenter) * (1 / s.LengthMm);
        var slash = Ray(cut, s.Apex, way, 0.1) ?? throw new ArgumentException(none);
        folds.Add((s.Apex, Ray(sew, s.Apex, way, 0.1) ?? throw new ArgumentException(none)));
        var rest = cut;
        var (onA, onB) = (s.MouthA, s.MouthB);
        if (Away(cut, s.Apex, rim: true) > On)
        {
            Vec2 Mouth(Vec2 mouth) => Ray(cut, s.Apex, (mouth - s.Apex) * (1 / mouth.DistanceTo(s.Apex)), mouth.DistanceTo(s.Apex) - On) ?? throw new ArgumentException(none);
            (onA, onB) = (Mouth(s.MouthA), Mouth(s.MouthB));
            var (one, other) = Split(cut, [onA, s.Apex, onB]);
            var inside = s.Apex + (s.MouthCenter - s.Apex) * 0.5;
            if (Away(one, inside) > Away(other, inside)) (one, other) = (other, one);
            parts.Add((one, Affine2.Identity, true));
            rest = other;
            Border([onA, s.Apex], true, false);
            Border([s.Apex, onB], false, true);
        }
        var (left, right) = Split(rest, [s.Apex, slash]);
        if (Away(left, onA) > Away(right, onA)) (left, right) = (right, left);
        Border([s.Apex, slash], false, true);
        // Se queda quieto el lado del hilo; el otro gira en la punta hasta que las patas se juntan.
        var (u, v) = (s.MouthB - s.Apex, s.MouthA - s.Apex);
        var close = Math.Atan2(u.X * v.Y - u.Y * v.X, u.Dot(v));
        var grain = (piece.GrainStart + piece.GrainEnd) * 0.5;
        var stays = Away(left, grain) <= Away(right, grain);
        parts.Add((left, stays ? Affine2.Identity : Affine2.Rotation(s.Apex, -close), false));
        parts.Add((right, stays ? Affine2.Rotation(s.Apex, close) : Affine2.Identity, false));
    }

    /// <summary>
    /// Cada pliegue tiene dos dobleces, atravesados a la recta entre sus dos puntos: uno en el primero y otro a la mitad. El segundo punto cae
    /// encima del primero.
    /// </summary>
    private void PleatsOf(IReadOnlyList<Vec2> cut, IReadOnlyList<Vec2> sew, Vec2[] p)
    {
        parts.Add((cut, Affine2.Identity, false));
        (Vec2 Outer, Vec2 Inner) first = default;
        for (var i = 0; i < p.Length; i += 2)
        {
            var (a, b) = (p[i], p[i + 1]);
            if (a.DistanceTo(b) < 1) throw new ArgumentException("Los dos puntos del pliegue están en el mismo sitio.");
            var middle = (a + b) * 0.5;
            var across = Across(b - a);
            var k = Enumerable.Range(0, parts.Count).MinBy(n => Away(parts[n].Loop, middle));
            const string crossed = "Los dos pliegues se montan uno en otro: pon sus puntos más separados.";
            var (loop, move, _) = parts[k];
            if (i > 0 && (k == 1 || Away(loop, a) > On || Away(loop, b) > On)) throw new ArgumentException(crossed);
            const string none = "El pliegue no pasa por dentro de la pieza.";
            var (o1, o2) = Chord(loop, a, a + across, a) ?? throw new ArgumentException(none);
            var (still, beyond) = Split(loop, [o1, o2]);
            if (Away(still, middle) < Away(beyond, middle)) (still, beyond) = (beyond, still);
            var (i1, i2) = Chord(beyond, middle, middle + across, middle) ?? throw new ArgumentException(none);
            var (strip, rest) = Split(beyond, [i1, i2]);
            if (Away(strip, b) < Away(rest, b)) (strip, rest) = (rest, strip);
            var (turn, slide) = (Affine2.Reflection(a, a + across), Affine2.Translation(a - b));
            var back = Affine2.Identity;
            if (i > 0)
            {
                // El segundo cuelga del primero: el lado que lo toca se queda como estaba y el otro se acerca.
                var joint = k == 0 ? first.Outer : first.Inner;
                if (Math.Min(Away(still, joint), Away(rest, joint)) > On) throw new ArgumentException(crossed);
                if (Away(rest, joint) < Away(still, joint)) back = slide.Inverse();
            }
            parts[k] = (still, back.Then(move), false);
            parts.Insert(i == 0 ? 1 : parts.Count, (strip, turn.Then(back).Then(move), false));
            parts.Add((rest, slide.Then(back).Then(move), false));
            if (i == 0) first = ((o1 + o2) * 0.5, (i1 + i2) * 0.5);
            Border([o1, o2], true, true);
            Border([i1, i2], true, true);
            folds.Add(Chord(sew, a, a + across, (o1 + o2) * 0.5) ?? (o1, o2));
            folds.Add(Chord(sew, middle, middle + across, (i1 + i2) * 0.5) ?? (i1, i2));
        }
        // La identidad puede salir con un resto de cálculo: se deja limpia.
        for (var n = 0; n < parts.Count; n++)
            if (parts[n].Move.NearlyEquals(Affine2.Identity, 1e-9)) parts[n] = (parts[n].Loop, Affine2.Identity, false);
    }

    // ---------- Llevar cada cosa con su trozo ----------

    private void Fill(PatternDocument doc, PieceEntity piece)
    {
        var cut = doc.PieceCutLine(piece);
        if (!piece.Style.Hidden) Add(FoldedPart.Cut, [.. cut, cut[0]]);
        foreach (var edge in doc.PieceEdgePolylines(piece)) Add(FoldedPart.Contour, edge);
        var pleats = piece.Pleats.SelectMany(p => p.LineIds).ToHashSet();
        foreach (var i in piece.Internals)
            Add(i.Fold ? FoldedPart.InnerFold : pleats.Contains(i.LineId) ? FoldedPart.Pleat : FoldedPart.Inner, doc.LinePolyline(doc.LineOf(i.LineId)));
        foreach (var notch in piece.Notches.Where(n => piece.UsesLine(n.LineId)))
            foreach (var line in doc.NotchLines(piece, notch)) AddWhole(FoldedPart.Notch, line, doc.NotchGeometry(piece, notch).Outer);
        if (!piece.Style.Hidden)
            foreach (var notch in doc.CornerNotches(piece))
                foreach (var line in notch.Lines) AddWhole(FoldedPart.Notch, line, line[0]);
        Add(FoldedPart.Grain, [piece.GrainStart, piece.GrainEnd]);
        foreach (var (a, b) in folds)
        {
            var move = MoveAt((a + b) * 0.5);
            lines.Add(new FoldedLine(FoldedPart.Fold, [move.Apply(a), move.Apply(b)], false));
        }
        foreach (var drill in piece.Drills) drills.Add(drill with { Position = MoveAt(drill.Position).Apply(drill.Position) });
        foreach (var id in piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => doc.LineOf(id).PointIds).Distinct())
        {
            var at = doc.PointOf(id).Position;
            if (MoveAt(at) is var move && move != Affine2.Identity) points[id] = move.Apply(at);
        }
    }

    /// <summary>Cómo se mueve ese sitio. En el doblez mismo, los que no se mueven van primero.</summary>
    private Affine2 MoveAt(Vec2 at) => Panels.Select(p => (p.Move, Away: Away(p.Loop, at))).Aggregate((best, next) => next.Away < best.Away - On ? next : best).Move;

    private void AddWhole(FoldedPart part, IReadOnlyList<Vec2> line, Vec2 at)
    {
        var move = MoveAt(at);
        lines.Add(new FoldedLine(part, [.. line.Select(move.Apply)], move != Affine2.Identity));
    }

    private void Add(FoldedPart part, IReadOnlyList<Vec2> line)
    {
        var first = lines.Count;
        var run = new List<Vec2> { line[0] };
        for (var i = 1; i < line.Count; i++)
        {
            var (a, b) = (line[i - 1], line[i]);
            foreach (var t in borders.Select(x => Crossing(a, b, x.A, x.B)).OfType<double>().Order())
            {
                var at = a + (b - a) * t;
                run.Add(at);
                Close();
                run = [at];
            }
            run.Add(b);
        }
        Close();
        // Una línea cerrada empieza en cualquier sitio: si ahí no hay doblez, el primer trozo y el último son el mismo.
        if (lines.Count - first >= 2 && line[0].NearlyEquals(line[^1]) && lines[first] is var head && lines[^1] is var tail
            && head.Moved == tail.Moved && head.Points[0].NearlyEquals(tail.Points[^1], 1e-6))
        {
            lines[first] = head with { Points = [.. tail.Points, .. head.Points.Skip(1)] };
            lines.RemoveAt(lines.Count - 1);
        }

        void Close()
        {
            var length = Polyline.Length(run);
            if (length < 1e-3) return;
            var middle = Polyline.AtDistance(run, length / 2).Point;
            // Lo que queda dentro de la pinza cerrada no se ve.
            // El corte, tampoco si va pegado a la pata: es la salida de la pinza.
            if (parts.Any(p => p.Hidden && Away(p.Loop, middle) <= (part == FoldedPart.Cut ? On : 0)) && (part == FoldedPart.Cut || Panels.All(p => Away(p.Loop, middle) > On))) return;
            var move = MoveAt(middle);
            lines.Add(new FoldedLine(part, [.. run.Select(move.Apply)], move != Affine2.Identity));
        }
    }

    // ---------- Geometría ----------

    /// <summary>Por dónde se parten las líneas. Los extremos que llegan al corte se alargan un pelo, para no fallar por redondeo.</summary>
    private void Border(IReadOnlyList<Vec2> path, bool start, bool end)
    {
        for (var i = 1; i < path.Count; i++)
        {
            var (a, b) = (path[i - 1], path[i]);
            if (a.DistanceTo(b) < 1e-6) continue;
            var u = (b - a) * (1 / a.DistanceTo(b));
            borders.Add((i == 1 && start ? a - u : a, i == path.Count - 1 && end ? b + u : b));
        }
    }

    /// <summary>A qué parte del segmento a–b lo corta c–d, o null.</summary>
    private static double? Crossing(Vec2 a, Vec2 b, Vec2 c, Vec2 d)
    {
        var (r, s, q) = (b - a, d - c, c - a);
        var den = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(den) < 1e-12 * (1 + r.Length * s.Length)) return null;
        var t = (q.X * s.Y - q.Y * s.X) / den;
        var u = (q.X * r.Y - q.Y * r.X) / den;
        // También en las puntas del segmento: el doblez puede pasar justo por un vértice.
        return t >= -1e-9 && t <= 1 + 1e-9 && u >= -1e-9 && u <= 1 + 1e-9 ? Math.Clamp(t, 0, 1) : null;
    }

    /// <summary>Distancia a un trozo: 0 dentro. Con <paramref name="rim"/>, a su borde.</summary>
    private static double Away(IReadOnlyList<Vec2> loop, Vec2 at, bool rim = false)
    {
        if (!rim && Polygon.Contains(loop, at)) return 0;
        return Math.Min(Polyline.Closest(loop, at).Distance, Polyline.Closest([loop[^1], loop[0]], at).Distance);
    }

    /// <summary>Tramo de la recta a–b que va por dentro del polígono junto a <paramref name="near"/>.</summary>
    private static (Vec2 A, Vec2 B)? Chord(IReadOnlyList<Vec2> loop, Vec2 a, Vec2 b, Vec2 near)
    {
        var u = (b - a) * (1 / a.DistanceTo(b));
        double Side(Vec2 p) => u.X * (p.Y - a.Y) - u.Y * (p.X - a.X);
        var hits = new List<double>();
        for (var i = 0; i < loop.Count; i++)
        {
            var (p, q) = (loop[i], loop[(i + 1) % loop.Count]);
            var (s, t) = (Side(p), Side(q));
            if (Math.Abs(s) < 1e-7) hits.Add((p - a).Dot(u));
            else if (Math.Abs(t) >= 1e-7 && s * t < 0) hits.Add((p + (q - p) * (s / (s - t)) - a).Dot(u));
        }
        hits.Sort();
        var spans = new List<(double From, double To)>();
        for (var i = 1; i < hits.Count; i++)
        {
            if (hits[i] - hits[i - 1] < 1e-5 || !Polygon.Contains(loop, a + u * ((hits[i] + hits[i - 1]) / 2))) continue;
            if (spans.Count > 0 && hits[i - 1] - spans[^1].To < 1e-5) spans[^1] = (spans[^1].From, hits[i]);
            else spans.Add((hits[i - 1], hits[i]));
        }
        if (spans.Count == 0) return null;
        var at = (near - a).Dot(u);
        var best = spans.OrderBy(s => Math.Round(Math.Max(0, Math.Max(s.From - at, at - s.To)), 3)).ThenByDescending(s => s.To - s.From).First();
        return (a + u * best.From, a + u * best.To);
    }

    /// <summary>Primer sitio donde la recta que sale de <paramref name="from"/> llega al borde, a partir de <paramref name="after"/> mm.</summary>
    private static Vec2? Ray(IReadOnlyList<Vec2> loop, Vec2 from, Vec2 way, double after)
    {
        double? best = null;
        for (var i = 0; i < loop.Count; i++)
        {
            var (p, q) = (loop[i], loop[(i + 1) % loop.Count]);
            var (r, o) = (q - p, p - from);
            var den = way.X * r.Y - way.Y * r.X;
            if (Math.Abs(den) < 1e-12) continue;
            var t = (o.X * r.Y - o.Y * r.X) / den;
            var s = (o.X * way.Y - o.Y * way.X) / den;
            if (s >= -1e-9 && s <= 1 + 1e-9 && t >= after && (best is null || t < best)) best = t;
        }
        return best is double d ? from + way * d : null;
    }

    /// <summary>Parte un polígono en dos por un camino que va de un sitio de su borde a otro.</summary>
    private static (IReadOnlyList<Vec2> One, IReadOnlyList<Vec2> Other) Split(IReadOnlyList<Vec2> loop, IReadOnlyList<Vec2> path)
    {
        double Place(Vec2 at)
        {
            var (best, far) = (0.0, double.MaxValue);
            for (var i = 0; i < loop.Count; i++)
            {
                var (p, q) = (loop[i], loop[(i + 1) % loop.Count]);
                var d = q - p;
                var t = d.Length < 1e-12 ? 0 : Math.Clamp((at - p).Dot(d) / d.Dot(d), 0, 1);
                var away = at.DistanceTo(p + d * t);
                if (away < far - 1e-9) (best, far) = (i + t, away);
            }
            return best;
        }
        List<Vec2> Walk(double from, double to)
        {
            if (to < from) to += loop.Count;
            var walk = new List<Vec2>();
            for (var k = (int)Math.Floor(from + 1e-9) + 1; k < to - 1e-9; k++) walk.Add(loop[k % loop.Count]);
            return walk;
        }
        var (start, end) = (Place(path[0]), Place(path[^1]));
        if (Math.Abs(start - end) < 1e-9) throw new ArgumentException("El doblez no parte la pieza en dos.");
        IReadOnlyList<Vec2> one = Polyline.Dedupe([.. path, .. Walk(end, start)]), other = Polyline.Dedupe([.. path.Reverse(), .. Walk(start, end)]);
        if (one.Count < 3 || other.Count < 3 || Math.Abs(Polygon.SignedArea(one)) < 1 || Math.Abs(Polygon.SignedArea(other)) < 1)
            throw new ArgumentException("El doblez no parte la pieza en dos.");
        return (one, other);
    }
}
