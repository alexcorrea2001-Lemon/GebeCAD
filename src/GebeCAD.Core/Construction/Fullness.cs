using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.33: dar holgura a una pieza: cortarla y abrirla, o repartirla a lo largo de una línea del contorno.</summary>
public static partial class Fullness
{
    /// <summary>
    /// Corta las piezas por esas líneas y las abre <paramref name="startMm"/> en el primer punto y <paramref name="endMm"/> en
    /// el segundo (iguales: paralela; el primero a 0: cónica, con bisagra en él). Un corte puede cruzar varias piezas puestas
    /// una sobre otra: todas se abren con el mismo movimiento y siguen casando.
    /// </summary>
    /// <param name="hold">Sitio que no se mueve; sin él, el centro del hilo de la primera pieza.</param>
    /// <param name="bothSides">Cada lado se mueve la mitad (con un solo corte).</param>
    public static ICommand Slash(PatternDocument doc, IReadOnlyList<int> pieceIds, IReadOnlyList<(Vec2 From, Vec2 To)> slashes,
        double startMm, double endMm, Vec2? hold, bool bothSides)
    {
        if (pieceIds.Count == 0) throw new ArgumentException("Elige la pieza que se abre.");
        if (slashes.Count == 0) throw new ArgumentException("Marca por dónde se corta: dos puntos del borde.");
        if (!double.IsFinite(startMm) || !double.IsFinite(endMm) || startMm < 0 || endMm < 0 || startMm + endMm <= 0)
            throw new ArgumentException("Escribe cuánto se abre (cm).");
        if (bothSides && slashes.Count > 1) throw new ArgumentException("«A los dos lados» solo vale con un corte.");
        if (slashes.Any(s => s.From.DistanceTo(s.To) < 1)) throw new ArgumentException("El corte es demasiado corto.");
        for (var i = 0; i < slashes.Count; i++)
            for (var j = i + 1; j < slashes.Count; j++)
                if (Polyline.Intersections([slashes[i].From, slashes[i].To], [slashes[j].From, slashes[j].To]).Count > 0)
                    throw new ArgumentException("Los cortes no pueden cruzarse ni tocarse.");
        var first = doc.PieceOf(pieceIds[0]);
        var still = hold ?? (first.GrainStart + first.GrainEnd) * 0.5;

        var steps = new List<Func<PatternDocument, ICommand>>();
        // Los cortes que faltan se mueven con la parte en la que están.
        var left = slashes.ToArray();
        for (var k = 0; k < slashes.Count; k++)
        {
            var (from, to) = left[k];
            var axis = (to - from).Normalized();
            var normal = new Vec2(-axis.Y, axis.X);
            var side = (still - from).Dot(normal);
            if (Math.Abs(side) > 1e-6 && side > 0) normal = normal * -1; // hacia la parte que se mueve
            var length = from.DistanceTo(to);
            var (full, half) = PieceOpen.Separation(from, to, startMm, endMm, from + normal);
            bool Moves(Vec2 p) => (p - from).Dot(normal) > 0;
            for (var j = k + 1; j < left.Length; j++)
                if (Moves((left[j].From + left[j].To) * 0.5)) left[j] = (full.Apply(left[j].From), full.Apply(left[j].To));

            var cut = 0;
            foreach (var id in pieceIds)
                steps.Add(d =>
                {
                    var piece = d.PieceOf(id);
                    var ends = Crossing(d.PieceSewLine(piece), from, to);
                    if (ends is not { } e)
                    {
                        // No la cruza: si está entera en la parte que se mueve, va con ella.
                        return Moves(Polygon.Centroid(d.PieceSewLine(piece))) ? Whole(id, full) : Nothing();
                    }
                    cut++;
                    double Amount(Vec2 p)
                    {
                        var a = startMm + (endMm - startMm) * Math.Clamp((p - from).Dot(axis) / length, 0, 1);
                        return a < 1e-4 ? 0 : a;
                    }
                    return PieceOpen.Open(d, id, e.Start, e.End, Amount(e.Start), Amount(e.End), hold: from - normal * 10);
                });
            steps.Add(_ => cut > 0 ? Nothing() : throw new ArgumentException("El corte tiene que cruzar la pieza de un borde a otro."));
            if (!bothSides) continue;
            var back = half.Inverse();
            foreach (var id in pieceIds)
            {
                var piece = doc.PieceOf(id);
                steps.Add(_ => Whole(id, back));
                // El hilo se queda como estaba.
                steps.Add(_ => new SetGrainCommand(id, piece.GrainStart, piece.GrainEnd));
            }
        }
        return new SequenceCommand("Cortar y abrir", [.. steps]);
    }

    private static ICommand Nothing() => new ApplyEditCommand("", _ => new EditBatch());

    private static ICommand Whole(int pieceId, Affine2 m) =>
        PieceMoves.Transform("Cortar y abrir", pieceId, _ => new PieceMoves.Affine(m.A, m.B, m.C, m.D, m.T), evenAnchored: true);

    /// <summary>Por dónde entra y sale el corte de la pieza, en su sentido; null si no la cruza.</summary>
    private static (Vec2 Start, Vec2 End)? Crossing(IReadOnlyList<Vec2> sew, Vec2 from, Vec2 to)
    {
        var u = (to - from).Normalized();
        var spots = new List<Vec2>();
        // Un poco más largo por las puntas: los clics caen justo en el borde.
        foreach (var h in Polyline.Intersections([from - u * 1, to + u * 1], [.. sew, sew[0]]).OrderBy(h => (h - from).Dot(u)))
            if (spots.Count == 0 || spots[^1].DistanceTo(h) > 0.5) spots.Add(h);
        if (spots.Count < 2) return null;
        if (spots.Count > 2) throw new ArgumentException("El corte tiene que cruzar la pieza de lado a lado una sola vez.");
        return (spots[0], spots[1]);
    }

    /// <summary>
    /// Alarga (o acorta, si es negativa) una línea del contorno repartiéndolo por igual, como si la pieza se cortara en
    /// tiras hasta la línea de enfrente y se abriera con bisagra en ella: la de enfrente se curva pero mide lo mismo. El lado de
    /// <paramref name="holdLineId"/> no se mueve; el otro gira entero.
    /// </summary>
    /// <param name="fromPoint">Solo desde ese sitio de la línea hasta su final.</param>
    /// <param name="toPoint">Y hasta ese sitio de la de enfrente; sin él, a la misma altura.</param>
    public static ICommand Along(PatternDocument doc, int pieceId, int lineId, int towardLineId, int holdLineId, double amountMm, Vec2? fromPoint, Vec2? toPoint)
    {
        var piece = doc.PieceOf(pieceId);
        if (!double.IsFinite(amountMm) || Math.Abs(amountMm) < LineEdits.SameSpotMm) throw new ArgumentException("Escribe cuánto se añade (cm; negativo para quitar).");
        if (piece.UsesInternal(towardLineId) && piece.UsesLine(lineId) && piece.UsesLine(holdLineId) && lineId != holdLineId)
            return !Shared(doc, piece) ? ToInner(doc, pieceId, lineId, towardLineId, holdLineId, amountMm, fromPoint, toPoint)
                : throw new ArgumentException("Esa pieza comparte borde con otra: sepáralas antes.");
        if (!piece.UsesLine(lineId) || !piece.UsesLine(towardLineId) || !piece.UsesLine(holdLineId)) throw new ArgumentException("Elige tres líneas del contorno de la misma pieza.");
        if (new[] { lineId, towardLineId, holdLineId }.Distinct().Count() < 3)
            throw new ArgumentException("La línea que cambia, la de enfrente y la que no se mueve tienen que ser distintas.");
        if (Shared(doc, piece)) throw new ArgumentException("Esa pieza comparte borde con otra: sepáralas antes.");
        return new ApplyEditCommand("Holgura en línea", d => AlongBatch(d, pieceId, lineId, towardLineId, holdLineId, amountMm, fromPoint, toPoint));
    }

    private static bool Shared(PatternDocument doc, PieceEntity piece) =>
        doc.Pieces.Any(p => p.Id != piece.Id && piece.Edges.Any(e => p.UsesLine(e.LineId) || p.UsesInternal(e.LineId)));

    /// <summary>Giros acumulados a lo largo de la línea: en cada sitio, cuánto se ha movido ya la pieza.</summary>
    private sealed class Bend
    {
        private const int Steps = 400;

        private readonly IReadOnlyList<Vec2> line, toward;
        private readonly double lineFrom, towardFrom, lineRange, towardRange, amount;
        private readonly Affine2[] done = new Affine2[Steps + 1];
        private readonly (Vec2 Hinge, double Angle)[] turns = new (Vec2, double)[Steps];

        public Bend(IReadOnlyList<Vec2> line, IReadOnlyList<Vec2> toward, double lineFrom, double towardFrom, double amount)
        {
            (this.line, this.toward, this.lineFrom, this.towardFrom, this.amount) = (line, toward, lineFrom, towardFrom, amount);
            (lineRange, towardRange) = (Polyline.Length(line) - lineFrom, Polyline.Length(toward) - towardFrom);
            if (lineRange < 1) throw new ArgumentException("Desde ese punto no queda línea que cambiar.");
            if (amount < -0.9 * lineRange) throw new ArgumentException("No se puede quitar tanto: la línea se quedaría sin largo.");
            done[0] = Affine2.Identity;
            for (var k = 0; k < Steps; k++)
            {
                var (a, b) = Fan((k + 0.5) / Steps);
                var arm = a - b;
                if (arm.Length < 5) throw new ArgumentException("Las dos líneas se tocan o están demasiado cerca: elige la de enfrente.");
                var forward = Polyline.AtDistance(line, lineFrom + lineRange * (k + 0.5) / Steps).Tangent;
                var turn = amount / Steps / arm.Length * Math.Sign(arm.Cross(forward));
                turns[k] = (b, turn);
                done[k + 1] = Affine2.Rotation(b, turn).Then(done[k]);
            }
        }

        private (Vec2 A, Vec2 B) Fan(double u) =>
            (Polyline.AtDistance(line, lineFrom + lineRange * u).Point, Polyline.AtDistance(toward, towardFrom + towardRange * u).Point);

        public Affine2 At(double u)
        {
            if (u <= 0) return done[0];
            if (u >= 1) return done[Steps];
            var k = (int)(u * Steps);
            return Affine2.Rotation(turns[k].Hinge, turns[k].Angle * (u * Steps - k)).Then(done[k]);
        }

        public double OnLine(Vec2 p) => (Polyline.Closest(line, p).Along - lineFrom) / lineRange;

        public double OnToward(Vec2 p) => towardRange < 1e-6 ? 0 : (Polyline.Closest(toward, p).Along - towardFrom) / towardRange;

        /// <summary>Tira en la que está un punto de dentro.</summary>
        public double Inside(Vec2 p)
        {
            double Side(double u)
            {
                var (a, b) = Fan(u);
                var forward = Polyline.AtDistance(line, lineFrom + lineRange * u).Tangent;
                return (b - a).Cross(p - a) * Math.Sign((b - a).Cross(forward));
            }
            if (Side(0) <= 0) return 0;
            if (Side(1) >= 0) return 1;
            var (low, high) = (0.0, 1.0);
            for (var i = 0; i < 40; i++)
            {
                var mid = (low + high) / 2;
                if (Side(mid) > 0) low = mid;
                else high = mid;
            }
            return low;
        }
    }

    private static EditBatch AlongBatch(PatternDocument d, int pieceId, int lineId, int towardLineId, int holdLineId, double amount, Vec2? fromPoint, Vec2? toPoint)
    {
        var piece = d.PieceOf(pieceId);
        var n = piece.Edges.Count;
        var (iLine, iToward, iHold) = (piece.EdgeIndexOf(lineId), piece.EdgeIndexOf(towardLineId), piece.EdgeIndexOf(holdLineId));
        List<int> Between(int from, int to)
        {
            var list = new List<int>();
            for (var i = (from + 1) % n; i != to; i = (i + 1) % n) list.Add(i);
            return list;
        }
        var after = Between(iLine, iToward);
        var before = Between(iToward, iLine);
        // La línea se recorre desde el lado quieto; la de enfrente, también.
        var holdBefore = before.Contains(iHold);
        var moving = holdBefore ? after : before;
        var polys = d.PieceEdgePolylines(piece);
        IReadOnlyList<Vec2> Way(IReadOnlyList<Vec2> p, bool same) => same ? p : [.. p.Reverse()];
        var line = Way(polys[iLine], holdBefore);
        var toward = Way(polys[iToward], !holdBefore);
        double lineFrom = 0, towardFrom = 0;
        if (fromPoint is { } fp)
        {
            lineFrom = Polyline.Closest(line, fp).Along;
            towardFrom = toPoint is { } tp ? Polyline.Closest(toward, tp).Along : Polyline.Length(toward) * lineFrom / Polyline.Length(line);
        }
        var bend = new Bend(line, toward, lineFrom, towardFrom, amount);

        var batch = new EditBatch();
        var moved = new HashSet<int>();
        void Move(int id, double u)
        {
            if (!moved.Add(id)) return;
            var m = bend.At(u);
            var p = d.PointOf(id);
            if (u <= 0) return;
            batch.MovedPoints[id] = m.Apply(p.Position);
            if (p.Grade is not null) batch.Regraded[id] = p.Grade.Select(m.Linear).ToArray();
            batch.Turned[id] = (id, m.Linear);
        }
        var all = bend.At(1);
        foreach (var i in moving)
            foreach (var id in d.LineOf(piece.Edges[i].LineId).PointIds) Move(id, 1);
        foreach (var id in d.LineOf(lineId).PointIds) Move(id, bend.OnLine(d.PointOf(id).Position));
        foreach (var id in d.LineOf(towardLineId).PointIds) Move(id, bend.OnToward(d.PointOf(id).Position));
        foreach (var i in Enumerable.Range(0, n).Where(i => i != iLine && i != iToward && !moving.Contains(i)))
            foreach (var id in d.LineOf(piece.Edges[i].LineId).PointIds) moved.Add(id);
        foreach (var inner in piece.Internals)
            if (!d.Pieces.Any(p => p.Id != pieceId && (p.UsesLine(inner.LineId) || p.UsesInternal(inner.LineId))))
                foreach (var id in d.LineOf(inner.LineId).PointIds) Move(id, bend.Inside(d.PointOf(id).Position));

        // Las dos líneas se curvan: los puntos justos para seguir la forma.
        var notches = piece.Notches.ToArray();
        void Reshape(int id, Func<Vec2, double> where)
        {
            var l = d.LineOf(id);
            var source = Dense(d.LinePolyline(l));
            var target = source.Select(p => bend.At(where(p)).Apply(p)).ToArray();
            var addedBefore = batch.AddedPoints.Count;
            var (ids, corners) = LineParts.KeepShape(d, batch, l.PointIds, l.Corners, target);
            for (var k = addedBefore; k < batch.AddedPoints.Count; k++)
            {
                var (point, at, grade) = batch.AddedPoints[k];
                if (grade is null) continue;
                var spot = Enumerable.Range(0, target.Length).MinBy(i => target[i].DistanceTo(at));
                batch.AddedPoints[k] = (point, at, grade.Select(bend.At(where(source[spot])).Linear).ToArray());
            }
            if (ids.Length > l.PointIds.Count)
                batch.ReplacedLines.Add(new LineEntity(l.Id, ids, ids.Length == 2 ? LineKind.Straight : LineKind.Curve, ids.Length == 2 ? null : corners, l.Name, l.Label));
            var shape = LineGeometry.Sample(ids.Select(x => batch.PositionOf(d, x)).ToArray(), corners);
            var old = d.LinePolyline(l);
            for (var k = 0; k < notches.Length; k++)
            {
                if (notches[k].LineId != id) continue;
                var p = Polyline.AtDistance(old, notches[k].AlongMm).Point;
                notches[k] = notches[k] with { AlongMm = Polyline.Closest(shape, bend.At(where(p)).Apply(p)).Along };
            }
        }
        Reshape(lineId, bend.OnLine);
        Reshape(towardLineId, bend.OnToward);

        var drills = piece.Drills.Select(x => x.Moved(bend.At(bend.Inside(x.Position)).Apply, bend.At(bend.Inside(x.Position)).Linear)).ToArray();
        var notes = piece.Annotations.Select((x, i) =>
        {
            var m = bend.At(bend.Inside(x.Position));
            return piece.MarksMoved(m.Apply, m.Linear).Annotations[i];
        }).ToArray();
        batch.ReplacedPieces.Add(piece.WithNotches(notches).WithDrills(drills).WithAnnotations(notes));
        return batch;
    }

    /// <summary>La polilínea con puntos cada 5 mm como mucho.</summary>
    private static List<Vec2> Dense(IReadOnlyList<Vec2> poly)
    {
        var list = new List<Vec2> { poly[0] };
        for (var i = 1; i < poly.Count; i++)
        {
            var parts = Math.Max(1, (int)Math.Ceiling(poly[i - 1].DistanceTo(poly[i]) / 5));
            for (var k = 1; k <= parts; k++) list.Add(poly[i - 1] + (poly[i] - poly[i - 1]) * ((double)k / parts));
        }
        return list;
    }
}
