using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Línea de una curva que pasa por varias piezas, en el sentido en que se recorre.</summary>
public readonly record struct CurvePart(int LineId, bool Reversed);

/// <summary>
/// Una curva (sus líneas, en orden), el punto que se mueve y, si se quiere, lo que se queda quieto en cada extremo (mm).
/// <c>BothEnds</c>: si el punto es una punta, la otra hace lo mismo en espejo (las dos axilas de la manga, que se cosen juntas).
/// </summary>
public sealed record CurveGroup(IReadOnlyList<int> Lines, int PointId, double? StillAtStart = null, double? StillAtEnd = null, bool BothEnds = false);

/// <summary>Hacia dónde se mueve la copa respecto a la sisa.</summary>
public enum SleeveWay
{
    Same,
    Horizontal,
    Vertical,
}

/// <summary>
/// 0.47: cambiar una curva que pasa por varias piezas (en AccuMark, «Reshape Curve») y hacerlo a la vez con la sisa y la copa de la
/// manga («Armhole/Sleevecap»). El punto elegido se mueve entero y los demás, menos cuanto más lejos están por la curva.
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

    private static Vec2 StartOf(PatternDocument doc, CurvePart p) => doc.PointOf(p.Reversed ? doc.LineOf(p.LineId).EndPointId : doc.LineOf(p.LineId).StartPointId).Position;

    private static Vec2 EndOf(PatternDocument doc, CurvePart p) => StartOf(doc, p with { Reversed = !p.Reversed });

    /// <summary>Mueve el punto de la curva y los demás lo acompañan. <paramref name="stillAtStart"/> y <paramref name="stillAtEnd"/>: lo que se queda quieto en cada extremo.</summary>
    public static ICommand Make(PatternDocument doc, IReadOnlyList<int> lineIds, int pointId, Vec2 delta, double? stillAtStart, double? stillAtEnd)
    {
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto se mueve el punto.");
        var moves = Moves(doc, new CurveGroup(lineIds, pointId, stillAtStart, stillAtEnd), delta);
        return Edit("Curva en varias piezas", moves);
    }

    /// <summary>
    /// La sisa y la copa a la vez: la copa se mueve el <paramref name="percent"/> de lo que se mueve la sisa (negativo, al contrario). Sin
    /// porcentaje, lo que haga falta para que la copa crezca lo mismo que la sisa: el embebido se queda igual.
    /// </summary>
    public static ICommand ArmholeSleeve(PatternDocument doc, CurveGroup armhole, CurveGroup sleeve, Vec2 delta, SleeveWay way, double? percent)
    {
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto se mueve la sisa.");
        if (armhole.Lines.Intersect(sleeve.Lines).Any()) throw new ArgumentException("La sisa y la copa de la manga tienen que ser líneas distintas.");
        var moves = Moves(doc, armhole, delta);
        Vec2 Sleeve(double share) => way switch
        {
            SleeveWay.Horizontal => new Vec2((Math.Abs(delta.X) > LineEdits.SameSpotMm ? delta.X : delta.Length) * share, 0),
            SleeveWay.Vertical => new Vec2(0, (Math.Abs(delta.Y) > LineEdits.SameSpotMm ? delta.Y : delta.Length) * share),
            _ => delta * share,
        };
        double share;
        if (percent is double given)
        {
            if (!double.IsFinite(given) || Math.Abs(given) > 1000) throw new ArgumentException("El tanto por ciento de la copa no vale.");
            share = given / 100;
        }
        else share = Matching(doc, armhole, sleeve, moves, Sleeve);
        if (Sleeve(share).Length > LineEdits.SameSpotMm)
            foreach (var (id, by) in Moves(doc, sleeve, Sleeve(share))) moves.TryAdd(id, by);
        return Edit("Sisa y manga", moves);
    }

    /// <summary>Qué parte del movimiento de la sisa tiene que hacer la copa para crecer lo mismo: la más pequeña que vale.</summary>
    private static double Matching(PatternDocument doc, CurveGroup armhole, CurveGroup sleeve, IReadOnlyDictionary<int, Vec2> moves, Func<double, Vec2> by)
    {
        var copy = doc.CloneForPreview();
        double Measured(CurveGroup g, IReadOnlyDictionary<int, Vec2> shift)
        {
            var now = copy.CloneForPreview();
            foreach (var (id, d) in shift) now.PointOf(id).Position = doc.PointOf(id).Position + d;
            return Length(now, g.Lines);
        }
        var goal = Measured(armhole, moves) - Length(doc, armhole.Lines) + Length(doc, sleeve.Lines);
        double Excess(double share) => (by(share).Length <= LineEdits.SameSpotMm ? Length(doc, sleeve.Lines) : Measured(sleeve, Moves(doc, sleeve, by(share)))) - goal;
        var zero = Excess(0);
        if (Math.Abs(zero) < 0.01) return 0;
        const double reach = 4;
        const int parts = 80;
        for (var i = 1; i <= parts; i++)
            foreach (var side in new[] { 1, -1 })
            {
                var (inner, outer) = (side * reach * (i - 1) / parts, side * reach * i / parts);
                if (Math.Sign(Excess(inner)) == Math.Sign(Excess(outer))) continue;
                var sign = Math.Sign(Excess(inner));
                for (var n = 0; n < 40; n++)
                {
                    var middle = (inner + outer) / 2;
                    if (Math.Sign(Excess(middle)) == sign) inner = middle;
                    else outer = middle;
                }
                return (inner + outer) / 2;
            }
        throw new ArgumentException("La copa no puede crecer lo mismo que la sisa moviendo ese punto en esa dirección: elige otro punto o escribe el tanto por ciento.");
    }

    private static ApplyEditCommand Edit(string text, IReadOnlyDictionary<int, Vec2> moves) => new(text, d =>
    {
        var batch = new EditBatch();
        foreach (var (id, by) in moves) batch.MovedPoints[id] = d.PointOf(id).Position + by;
        return batch;
    });

    /// <summary>Lo que se mueve cada punto de la curva.</summary>
    private static Dictionary<int, Vec2> Moves(PatternDocument doc, CurveGroup group, Vec2 delta)
    {
        if (group.StillAtStart is < 0 || group.StillAtEnd is < 0) throw new ArgumentException("Lo que se queda quieto no puede ser negativo.");
        var parts = Parts(doc, group.Lines);
        var vertices = new List<(int Point, int Part, double At)>();
        var walked = 0.0;
        for (var p = 0; p < parts.Count; p++)
        {
            var line = doc.LineOf(parts[p].LineId);
            var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
            for (var i = 0; i < alongs.Length; i++)
            {
                var k = parts[p].Reversed ? alongs.Length - 1 - i : i;
                vertices.Add((line.PointIds[k], p, walked + (parts[p].Reversed ? alongs[^1] - alongs[k] : alongs[k])));
            }
            walked += alongs[^1];
        }
        var mine = vertices.FindIndex(v => v.Point == group.PointId);
        if (mine < 0) throw new ArgumentException("El punto que se mueve tiene que ser uno de esa curva.");
        var s = vertices[mine].At;
        var (low, high) = (group.StillAtStart ?? 0, walked - (group.StillAtEnd ?? 0));
        // Desde un extremo solo cuenta el límite del otro lado.
        if (s < 1e-6) low = 0;
        if (s > walked - 1e-6) high = walked;
        if (low > s + LineEdits.SameSpotMm || high < s - LineEdits.SameSpotMm) throw new ArgumentException("El punto queda fuera del tramo que cambia: acorta lo que se queda quieto.");
        var turns = Turns(doc, parts, vertices[mine].Part);
        var moves = new Dictionary<int, Vec2>();
        if (group.BothEnds && (s < 1e-6 || s > walked - 1e-6))
        {
            // Cada mitad acompaña a su punta; en medio, la copa se queda como estaba.
            foreach (var (point, _, at) in vertices)
            {
                var far = Math.Abs(at - s) / walked;
                var weight = Math.Abs(1 - 2 * far);
                if (weight > 1e-9) moves.TryAdd(point, (far < 0.5 ? delta : new Vec2(-delta.X, delta.Y)) * weight);
            }
            return moves;
        }
        foreach (var (point, part, at) in vertices)
        {
            var weight = Math.Abs(at - s) < 1e-6 ? 1 : at < s ? (at - low) / Math.Max(s - low, 1e-9) : (high - at) / Math.Max(high - s, 1e-9);
            if (weight <= 1e-9) continue;
            var by = turns[part](delta) * Math.Min(weight, 1);
            if (!moves.TryGetValue(point, out var other) || by.Length > other.Length) moves[point] = by;
        }
        return moves;
    }

    /// <summary>
    /// Hacia dónde va en cada línea lo que se mueve en la del punto. Las piezas que se tocan se mueven a una; una que está aparte, según
    /// su hilo, y al contrario a lo ancho si está puesta en espejo (la curva deja la pieza al otro lado).
    /// </summary>
    private static Func<Vec2, Vec2>[] Turns(PatternDocument doc, IReadOnlyList<CurvePart> parts, int from)
    {
        var turns = new Func<Vec2, Vec2>[parts.Count];
        turns[from] = v => v;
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
                var spin = Affine2.Rotation(Vec2.Zero, turn);
                turns[j] = v => spin.Linear(before(v));
                return;
            }
            var along = new Vec2(Math.Cos(two.Angle), Math.Sin(two.Angle));
            // En espejo: gira igual y luego se refleja a lo ancho del hilo que va de arriba abajo.
            var upright = Math.Abs(along.Y) >= Math.Abs(along.X) ? along : new Vec2(-along.Y, along.X);
            var (rotate, flip) = (Affine2.Rotation(Vec2.Zero, turn), Affine2.Reflection(Vec2.Zero, upright));
            turns[j] = v => flip.Linear(rotate.Linear(before(v)));
        }
        for (var i = from; i + 1 < parts.Count; i++) Next(i, i + 1);
        for (var i = from; i > 0; i--) Next(i, i - 1);
        return turns;
    }
}
