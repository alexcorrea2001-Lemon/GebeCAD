using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Línea de una curva que pasa por varias piezas, en el sentido en que se recorre.</summary>
public readonly record struct CurvePart(int LineId, bool Reversed);

/// <summary>Hacia dónde se mueve un punto respecto a lo que se mueve la sisa.</summary>
public enum CurveWay
{
    Same,
    Horizontal,
    Vertical,

    /// <summary>Igual de alto, pero a lo ancho al contrario (el hombro de la espalda, si el del delantero sale hacia el otro lado).</summary>
    Mirror,
}

/// <summary>
/// Punto de una curva que se mueve, hacia dónde y cuánto (en tanto por ciento de lo que se mueve la sisa; 0, se queda quieto). Sin
/// porcentaje, en la sisa es el 100 y en la copa, lo que haga falta para que crezca lo mismo.
/// </summary>
public sealed record CurveMove(int PointId, CurveWay Way = CurveWay.Same, double? Percent = null)
{
    public bool Still => Percent == 0;
}

/// <summary>
/// Una curva (sus líneas, en orden) y los puntos que se mueven a la vez. <c>BothEnds</c>: si se mueve una punta y de la otra no se dice
/// nada, la otra hace lo mismo en espejo (las dos axilas de la manga, que se cosen juntas).
/// </summary>
public sealed record CurveGroup(IReadOnlyList<int> Lines, IReadOnlyList<CurveMove> Points, bool BothEnds = false);

/// <summary>
/// 0.47: cambiar una curva que pasa por varias piezas (en AccuMark, «Reshape Curve») y hacerlo a la vez con la sisa y la copa de la
/// manga («Armhole/Sleevecap»). Los puntos elegidos se mueven enteros y los
/// demás los acompañan estirando la curva a lo alto y a lo ancho, sin torcerla: lo que era plano (las axilas y lo alto de la copa) sigue
/// plano y lo que era recto, recto.
/// </summary>
public static class CurveReshape
{
    private const double JoinMm = 1;

    /// <summary>Cada línea, en el sentido en que sigue a la anterior. Las que no se tocan se unen por sus puntas más cercanas.</summary>
    public static IReadOnlyList<CurvePart> Parts(PatternDocument doc, IReadOnlyList<int> lineIds)
    {
        var lines = lineIds.Distinct().Select(doc.LineOf).ToArray();
        if (lines.Length == 0) throw new ArgumentException("Elige las líneas de la curva.");
        Vec2 Start(LineEntity l) => doc.PointOf(l.StartPointId).Position;
        Vec2 End(LineEntity l) => doc.PointOf(l.EndPointId).Position;
        if (lines.Length == 1) return [new CurvePart(lines[0].Id, false)];
        double Gap(Vec2 from, LineEntity to) => Math.Min(from.DistanceTo(Start(to)), from.DistanceTo(End(to)));
        var reversed = Gap(Start(lines[0]), lines[1]) < Gap(End(lines[0]), lines[1]);
        var parts = new List<CurvePart> { new(lines[0].Id, reversed) };
        var at = reversed ? Start(lines[0]) : End(lines[0]);
        foreach (var l in lines.Skip(1))
        {
            reversed = at.DistanceTo(End(l)) < at.DistanceTo(Start(l));
            parts.Add(new CurvePart(l.Id, reversed));
            at = reversed ? Start(l) : End(l);
        }
        return parts;
    }

    /// <summary>Largo de la curva entera.</summary>
    public static double Length(PatternDocument doc, IReadOnlyList<int> lineIds) => lineIds.Distinct().Sum(id => doc.LineLength(doc.LineOf(id)));

    /// <summary>Huecos entre las piezas de la curva, para enseñar por dónde se unen.</summary>
    public static IReadOnlyList<(Vec2 From, Vec2 To)> Gaps(PatternDocument doc, IReadOnlyList<int> lineIds)
    {
        var parts = Parts(doc, lineIds);
        return [.. parts.Zip(parts.Skip(1)).Select(p => (EndOf(doc, p.First), StartOf(doc, p.Second))).Where(g => g.Item1.DistanceTo(g.Item2) > JoinMm)];
    }

    /// <summary>La otra punta de la curva, que se mueve en espejo con la elegida (<see cref="CurveGroup.BothEnds"/>); null si no hay ninguna que mover así.</summary>
    public static int? OtherEnd(PatternDocument doc, CurveGroup group)
    {
        if (!group.BothEnds || group.Lines.Count == 0) return null;
        var parts = Parts(doc, group.Lines);
        var (first, last) = (doc.LineOf(parts[0].LineId), doc.LineOf(parts[^1].LineId));
        var start = parts[0].Reversed ? first.EndPointId : first.StartPointId;
        var end = parts[^1].Reversed ? last.StartPointId : last.EndPointId;
        bool Marked(int id) => group.Points.Any(p => p.PointId == id);
        bool Moves(int id) => group.Points.Any(p => p.PointId == id && !p.Still);
        return Moves(start) && !Marked(end) ? end : Moves(end) && !Marked(start) ? start : null;
    }

    private static Vec2 StartOf(PatternDocument doc, CurvePart p) => doc.PointOf(p.Reversed ? doc.LineOf(p.LineId).EndPointId : doc.LineOf(p.LineId).StartPointId).Position;

    private static Vec2 EndOf(PatternDocument doc, CurvePart p) => StartOf(doc, p with { Reversed = !p.Reversed });

    /// <summary>Mueve el punto de la curva y los demás lo acompañan. <paramref name="stillAtStart"/> y <paramref name="stillAtEnd"/>: lo que se queda quieto en cada extremo.</summary>
    public static ICommand Make(PatternDocument doc, IReadOnlyList<int> lineIds, int pointId, Vec2 delta, double? stillAtStart, double? stillAtEnd)
    {
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto se mueve el punto.");
        if (stillAtStart is < 0 || stillAtEnd is < 0) throw new ArgumentException("Lo que se queda quieto no puede ser negativo.");
        var curve = new Curve(doc, lineIds, pointId);
        var s = curve.At(pointId);
        var (low, high) = (stillAtStart ?? 0, curve.Length - (stillAtEnd ?? 0));
        // Desde un extremo solo cuenta el límite del otro lado.
        if (s < 1e-6) low = 0;
        if (s > curve.Length - 1e-6) high = curve.Length;
        if (low > s + LineEdits.SameSpotMm || high < s - LineEdits.SameSpotMm) throw new ArgumentException("El punto queda fuera del tramo que cambia: acorta lo que se queda quieto.");
        return Edit("Curva en varias piezas", curve.Spread([(s, delta), (low, Vec2.Zero), (high, Vec2.Zero)]));
    }

    /// <summary>
    /// La sisa y la copa a la vez, con uno o varios puntos en cada una. <paramref name="delta"/>: lo que se mueve la sisa; cada punto hace su
    /// parte. Los de la copa que no dicen cuánto se mueven lo que haga falta para que la copa crezca lo mismo que la sisa.
    /// </summary>
    public static ICommand ArmholeSleeve(PatternDocument doc, CurveGroup armhole, CurveGroup sleeve, Vec2 delta)
    {
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto se mueve la sisa.");
        if (armhole.Lines.Intersect(sleeve.Lines).Any()) throw new ArgumentException("La sisa y la copa de la manga tienen que ser líneas distintas.");
        if (armhole.Points.All(p => p.Still)) throw new ArgumentException("Elige al menos un punto de la sisa que se mueva.");
        if (sleeve.Points.All(p => p.Still)) throw new ArgumentException("Elige al menos un punto de la copa que se mueva.");
        if (armhole.Points.Concat(sleeve.Points).Any(p => p.Percent is double v && (!double.IsFinite(v) || Math.Abs(v) > 1000))) throw new ArgumentException("Hay un tanto por ciento que no vale.");
        var moves = Moves(doc, armhole, delta, 1);
        var cap = new Curve(doc, sleeve.Lines, sleeve.Points.First(p => !p.Still).PointId);
        var share = sleeve.Points.Any(p => p.Percent is null) ? Matching(doc, armhole, sleeve, cap, moves, delta) : 1;
        foreach (var (id, by) in Moves(cap, sleeve, delta, share)) moves.TryAdd(id, by);
        return Edit("Sisa y manga", moves);
    }

    private static Dictionary<int, Vec2> Moves(PatternDocument doc, CurveGroup group, Vec2 delta, double share) =>
        Moves(new Curve(doc, group.Lines, group.Points.First(p => !p.Still).PointId), group, delta, share);

    /// <summary>Lo que se mueve cada punto de la curva con los suyos elegidos; los que no dicen cuánto, la parte <paramref name="share"/>.</summary>
    private static Dictionary<int, Vec2> Moves(Curve curve, CurveGroup group, Vec2 delta, double share)
    {
        Vec2 By(CurveMove m)
        {
            var part = m.Percent is double p ? p / 100 : share;
            // Si el movimiento no tiene nada en esa dirección, se toma entero: la sisa sale a lo ancho y la copa sube.
            return m.Way switch
            {
                CurveWay.Horizontal => new Vec2((Math.Abs(delta.X) > LineEdits.SameSpotMm ? delta.X : delta.Length) * part, 0),
                CurveWay.Vertical => new Vec2(0, (Math.Abs(delta.Y) > LineEdits.SameSpotMm ? delta.Y : delta.Length) * part),
                CurveWay.Mirror => new Vec2(-delta.X * part, delta.Y * part),
                _ => delta * part,
            };
        }
        var pins = group.Points.Select(m => (At: curve.At(m.PointId), By: By(m), m.Still)).ToList();
        bool Start(double at) => at < 1e-6;
        bool End(double at) => at > curve.Length - 1e-6;
        if (group.BothEnds)
        {
            if (pins.Any(p => Start(p.At) && !p.Still) && !pins.Any(p => End(p.At)) && pins.First(p => Start(p.At)).By is var left) pins.Add((curve.Length, new Vec2(-left.X, left.Y), false));
            else if (pins.Any(p => End(p.At) && !p.Still) && !pins.Any(p => Start(p.At)) && pins.First(p => End(p.At)).By is var right) pins.Add((0, new Vec2(-right.X, right.Y), false));
        }
        // Si solo se mueven puntas, lo que está más lejos de ellas (lo alto de la copa, el fondo de la sisa) se queda en su sitio.
        if (pins.Where(p => !p.Still).All(p => Start(p.At) || End(p.At)) && curve.Apex() is double top && pins.All(p => Math.Abs(p.At - top) > 1e-6)) pins.Add((top, Vec2.Zero, true));
        if (!pins.Any(p => Start(p.At))) pins.Add((0, Vec2.Zero, true));
        if (!pins.Any(p => End(p.At))) pins.Add((curve.Length, Vec2.Zero, true));
        return curve.Spread([.. pins.Select(p => (p.At, p.By))]);
    }

    /// <summary>Qué parte del movimiento de la sisa tienen que hacer los puntos de la copa para que crezca lo mismo: la más pequeña que vale.</summary>
    private static double Matching(PatternDocument doc, CurveGroup armhole, CurveGroup sleeve, Curve cap, IReadOnlyDictionary<int, Vec2> moves, Vec2 delta)
    {
        double Measured(CurveGroup g, IReadOnlyDictionary<int, Vec2> shift) => g.Lines.Distinct().Select(doc.LineOf).Sum(l =>
            Polyline.Length(LineGeometry.Sample([.. l.PointIds.Select(id => doc.PointOf(id).Position + shift.GetValueOrDefault(id))], l.Corners)));
        var goal = Measured(armhole, moves) - Length(doc, armhole.Lines) + Length(doc, sleeve.Lines);
        double Excess(double share) => Measured(sleeve, Moves(cap, sleeve, delta, share)) - goal;
        if (Math.Abs(Excess(0)) < 0.01) return 0;
        const double reach = 4;
        const int parts = 80;
        for (var i = 1; i <= parts; i++)
            foreach (var side in new[] { 1, -1 })
            {
                var (inner, outer) = (side * reach * (i - 1) / parts, side * reach * i / parts);
                var sign = Math.Sign(Excess(inner));
                if (sign == Math.Sign(Excess(outer))) continue;
                for (var n = 0; n < 40; n++)
                {
                    var middle = (inner + outer) / 2;
                    if (Math.Sign(Excess(middle)) == sign) inner = middle;
                    else outer = middle;
                }
                return (inner + outer) / 2;
            }
        throw new ArgumentException("La copa no puede crecer lo mismo que la sisa moviendo esos puntos en esa dirección: elige otros o escribe el tanto por ciento.");
    }

    private static ApplyEditCommand Edit(string text, IReadOnlyDictionary<int, Vec2> moves) => new(text, d =>
    {
        var batch = new EditBatch();
        foreach (var (id, by) in moves) batch.MovedPoints[id] = d.PointOf(id).Position + by;
        return batch;
    });

    /// <summary>La curva entera, con sus piezas puestas como si estuvieran cosidas, vista desde la pieza del punto que se mueve.</summary>
    private sealed class Curve
    {
        private readonly List<(int Point, int Part, double At, Vec2 Place)> vertices = [];
        private readonly Affine2[] turns;

        /// <summary>El hilo de la pieza: a lo largo y a lo ancho de él se estira la curva.</summary>
        private readonly Affine2 upright;

        public double Length { get; }

        public Curve(PatternDocument doc, IReadOnlyList<int> lineIds, int fromPoint)
        {
            var parts = Parts(doc, lineIds);
            var from = parts.ToList().FindIndex(p => doc.LineOf(p.LineId).Uses(fromPoint));
            if (from < 0) throw new ArgumentException("El punto que se mueve tiene que ser uno de esa curva.");
            turns = Turns(doc, parts, from);
            // Dónde queda cada pieza al coserla a la de al lado.
            var places = new Func<Vec2, Vec2>[parts.Count];
            places[from] = p => p;
            void Sew(int i, Vec2 mine, Vec2 joint)
            {
                var back = turns[i].Inverse();
                places[i] = p => back.Linear(p - mine) + joint;
            }
            for (var i = from + 1; i < parts.Count; i++) Sew(i, StartOf(doc, parts[i]), places[i - 1](EndOf(doc, parts[i - 1])));
            for (var i = from - 1; i >= 0; i--) Sew(i, EndOf(doc, parts[i]), places[i + 1](StartOf(doc, parts[i + 1])));
            for (var p = 0; p < parts.Count; p++)
            {
                var line = doc.LineOf(parts[p].LineId);
                var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
                for (var i = 0; i < alongs.Length; i++)
                {
                    var k = parts[p].Reversed ? alongs.Length - 1 - i : i;
                    vertices.Add((line.PointIds[k], p, Length + (parts[p].Reversed ? alongs[^1] - alongs[k] : alongs[k]), places[p](doc.PointOf(line.PointIds[k]).Position)));
                }
                Length += alongs[^1];
            }
            var grain = doc.Pieces.FirstOrDefault(x => x.UsesLine(parts[from].LineId)) is { } piece ? piece.GrainEnd - piece.GrainStart : new Vec2(0, 1);
            var angle = Math.Atan2(grain.Y, grain.X);
            upright = Affine2.Rotation(Vec2.Zero, Math.PI / 2 * Math.Round(angle / (Math.PI / 2)) - angle);
        }

        /// <summary>A qué distancia del principio está ese punto.</summary>
        public double At(int pointId) => vertices.FindIndex(v => v.Point == pointId) is >= 0 and var i ? vertices[i].At : throw new ArgumentException("Los puntos que se mueven tienen que ser de esa curva.");

        /// <summary>El punto más separado de la recta entre las dos puntas; null si la curva es casi recta.</summary>
        public double? Apex()
        {
            var (a, b) = (vertices[0].Place, vertices[^1].Place);
            var chord = b - a;
            if (chord.Length < 1) return vertices.MaxBy(v => v.Place.DistanceTo(a)).At;
            double Off(Vec2 p) => Math.Abs(chord.X * (p.Y - a.Y) - chord.Y * (p.X - a.X)) / chord.Length;
            var top = vertices.MaxBy(v => Off(v.Place));
            return Off(top.Place) < 0.03 * chord.Length ? null : top.At;
        }

        /// <summary>
        /// Lo que se mueve cada punto, con unos fijados. Entre dos fijados, a lo alto cada uno se lleva la parte que le toca por su altura y a
        /// lo ancho la que le toca por su anchura: la curva se estira y no se tuerce. Donde la curva va y vuelve en esa dirección, va por el
        /// camino, empezando y acabando suave.
        /// </summary>
        public Dictionary<int, Vec2> Spread(IReadOnlyList<(double At, Vec2 By)> pinned)
        {
            (double At, Vec2 By, Vec2 Place)[] pins = [.. pinned.OrderBy(p => p.At).ThenByDescending(p => p.By.Length).DistinctBy(p => Math.Round(p.At, 5)).Select(p => (p.At, upright.Linear(p.By), PlaceAt(p.At)))];
            var back = upright.Inverse();
            var moves = new Dictionary<int, Vec2>();
            foreach (var v in vertices)
            {
                if (v.At < pins[0].At - 1e-6 || v.At > pins[^1].At + 1e-6) continue;
                var next = Math.Clamp(Array.FindIndex(pins, p => p.At >= v.At - 1e-6), 0, pins.Length - 1);
                var (a, b) = (pins[Math.Max(0, next - 1)], pins[next]);
                var by = Math.Abs(b.At - v.At) < 1e-5 ? b.By
                    : new Vec2(a.By.X + (b.By.X - a.By.X) * Share(a, b, v.At, v.Place, p => p.X), a.By.Y + (b.By.Y - a.By.Y) * Share(a, b, v.At, v.Place, p => p.Y));
                var moved = turns[v.Part].Linear(back.Linear(by));
                if (moved.Length > 1e-9) moves[v.Point] = moved;
            }
            return moves;
        }

        private double Share((double At, Vec2 By, Vec2 Place) a, (double At, Vec2 By, Vec2 Place) b, double at, Vec2 place, Func<Vec2, double> axis)
        {
            double Seen(Vec2 p) => axis(upright.Linear(p));
            var (from, to) = (Seen(a.Place), Seen(b.Place));
            var range = to - from;
            // Solo vale si la curva avanza siempre hacia el mismo lado y lo bastante para poder repartir.
            if (Math.Abs(range) > 0.1 * (b.At - a.At))
            {
                double[] seen = [from, .. vertices.Where(v => v.At > a.At + 1e-6 && v.At < b.At - 1e-6).Select(v => Seen(v.Place)), to];
                if (seen.Zip(seen.Skip(1)).All(p => (p.Second - p.First) * Math.Sign(range) > -0.03 * Math.Abs(range))) return Math.Clamp((Seen(place) - from) / range, 0, 1);
            }
            return (1 - Math.Cos(Math.PI * (at - a.At) / Math.Max(b.At - a.At, 1e-9))) / 2;
        }

        private Vec2 PlaceAt(double at)
        {
            var next = vertices.FindIndex(v => v.At >= at - 1e-6);
            if (next <= 0) return vertices[next < 0 ? vertices.Count - 1 : 0].Place;
            var (a, b) = (vertices[next - 1], vertices[next]);
            return b.At - a.At < 1e-9 ? b.Place : a.Place + (b.Place - a.Place) * Math.Clamp((at - a.At) / (b.At - a.At), 0, 1);
        }
    }

    /// <summary>
    /// Hacia dónde va en cada línea lo que se mueve en la del punto. Las piezas que se tocan se mueven a una; una que está aparte, según
    /// su hilo, y al contrario a lo ancho si está puesta en espejo (la curva deja la pieza al otro lado).
    /// </summary>
    private static Affine2[] Turns(PatternDocument doc, IReadOnlyList<CurvePart> parts, int from)
    {
        var turns = new Affine2[parts.Count];
        turns[from] = Affine2.Identity;
        (double Angle, bool Left)? Frame(CurvePart p)
        {
            if (doc.Pieces.FirstOrDefault(x => x.UsesLine(p.LineId)) is not { } piece) return null;
            var grain = piece.GrainEnd - piece.GrainStart;
            var edge = piece.Edges.First(e => e.LineId == p.LineId);
            var left = Polygon.SignedArea(doc.PieceSewLine(piece)) > 0;
            return (Math.Atan2(grain.Y, grain.X), edge.Reversed == p.Reversed ? left : !left);
        }
        void Next(int i, int j)
        {
            var (a, b) = i < j ? (EndOf(doc, parts[i]), StartOf(doc, parts[j])) : (StartOf(doc, parts[i]), EndOf(doc, parts[j]));
            var before = turns[i];
            if (a.DistanceTo(b) <= JoinMm || Frame(parts[i]) is not { } one || Frame(parts[j]) is not { } two)
            {
                turns[j] = before;
                return;
            }
            // El hilo no tiene cabeza ni pies: el giro entre las dos es el menor.
            var turn = two.Angle - one.Angle;
            turn -= Math.PI * Math.Round(turn / Math.PI);
            if (one.Left == two.Left)
            {
                turns[j] = before.Then(Affine2.Rotation(Vec2.Zero, turn));
                return;
            }
            var along = new Vec2(Math.Cos(two.Angle), Math.Sin(two.Angle));
            // En espejo: gira igual y luego se refleja a lo ancho del hilo que va de arriba abajo.
            var upright = Math.Abs(along.Y) >= Math.Abs(along.X) ? along : new Vec2(-along.Y, along.X);
            turns[j] = before.Then(Affine2.Rotation(Vec2.Zero, turn)).Then(Affine2.Reflection(Vec2.Zero, upright));
        }
        for (var i = from; i + 1 < parts.Count; i++) Next(i, i + 1);
        for (var i = from; i > 0; i--) Next(i, i - 1);
        return turns;
    }
}
