using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Qué patas se mueven al cambiar la boca de una pinza.</summary>
public enum DartSide
{
    Both,
    A,
    B,
}

/// <summary>0.32: repartir y juntar pinzas, pinza con holgura y cambiar la boca.</summary>
public static partial class Darts
{
    /// <summary>Un taladro a menos de esto del ápice es el de la pinza y va con ella (mm).</summary>
    private const double OwnDrillMm = 10 + 1e-6;

    /// <summary>Más giro que esto entre dos tramos seguidos es una esquina: ahí acaba la línea (grados).</summary>
    private const double CornerDeg = 30;

    /// <summary>Qué se lleva de una pinza y a dónde.</summary>
    private sealed record Carrying(double Fraction)
    {
        /// <summary>Punto del contorno donde se abre la pinza nueva…</summary>
        public int? PointId { get; init; }

        /// <summary>…o la pinza que se queda con ella.</summary>
        public Dart? Into { get; init; }

        /// <summary>Punto de giro (sin él, el ápice). No cuenta si <see cref="Slide"/>.</summary>
        public Vec2? Pivot { get; init; }

        /// <summary>El tramo de en medio se mueve a lo largo de la boca, sin girar.</summary>
        public bool Slide { get; init; }

        public double? NewLengthMm { get; init; }
        public int? HoldLineId { get; init; }
        public Vec2? HoldAt { get; init; }

        /// <summary>Lado que se mueve, si ya se sabe: hacia delante desde la pinza o hacia atrás.</summary>
        public bool? Forward { get; init; }
    }

    private static Dart DartAt(PatternDocument doc, PieceEntity piece, int index)
    {
        if (index < 0 || index >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        var dart = piece.Darts[index];
        if (DartGeometry.Problem(doc, piece, dart) is { } problem) throw new ArgumentException(problem);
        return dart;
    }

    private static void CheckPivotAndLength(PatternDocument doc, PieceEntity piece, Vec2? pivot, double? newLengthMm)
    {
        if (pivot is { } p && !piece.Darts.Any(x => doc.PointOf(x.ApexPointId).Position.NearlyEquals(p, 0.01)) && !Polygon.Contains(doc.PieceSewLine(piece), p))
            throw new ArgumentException("El punto de giro tiene que estar dentro de la pieza.");
        if (newLengthMm is double l && (!double.IsFinite(l) || l <= MinLengthMm)) throw new ArgumentException("La pinza es demasiado corta.");
    }

    /// <summary>
    /// Parte de la pinza (de 0 a 1) que es un porcentaje o una medida de su boca en mm. Sin ninguno, toda.
    /// </summary>
    public static double Fraction(PatternDocument doc, int pieceId, int dartIndex, double? percent, double? amountMm)
    {
        var piece = doc.PieceOf(pieceId);
        var s = DartGeometry.Shape(doc, piece, DartAt(doc, piece, dartIndex));
        if (percent is double pc)
        {
            if (!double.IsFinite(pc) || pc <= 0 || pc > 100) throw new ArgumentException("El porcentaje debe estar entre 0 y 100.");
            return pc / 100;
        }
        if (amountMm is not double mm) return 1;
        if (!double.IsFinite(mm) || mm <= 0 || mm > s.MouthMm + 1e-6) throw new ArgumentException("Escribe una medida mayor que 0 y no mayor que el ancho de la pinza.");
        // La boca es la cuerda del ángulo de la pinza.
        var radius = s.MouthMm / (2 * Math.Sin(s.AngleRad / 2));
        return Math.Min(1, 2 * Math.Asin(Math.Min(1, mm / (2 * radius))) / s.AngleRad);
    }

    /// <summary>Piquetes de una pata que cambia de largo: los de su mitad final siguen a la misma distancia del final.</summary>
    private static IReadOnlyList<Notch> LegNotches(IReadOnlyList<Notch> notches, int legId, double oldLength, double newLength) =>
        notches.Select(n => n.LineId == legId && n.AlongMm > oldLength / 2 ? n with { AlongMm = Math.Max(0, n.AlongMm + newLength - oldLength) } : n).ToArray();

    /// <summary>Punto a <paramref name="length"/> del centro de la boca, en perpendicular a ella y hacia <paramref name="toward"/>: las dos patas quedan iguales.</summary>
    private static Vec2 OnAxis(Vec2 mouth1, Vec2 mouth2, double length, Vec2 toward)
    {
        var center = (mouth1 + mouth2) * 0.5;
        var chord = (mouth2 - mouth1).Normalized();
        var axis = new Vec2(-chord.Y, chord.X);
        if ((toward - center).Dot(axis) < 0) axis = axis * -1;
        return center + axis * length;
    }

    /// <summary>Lo que cambia al mover partes de una pieza, cada una con su movimiento rígido.</summary>
    private sealed class PartMover(PatternDocument d, PieceEntity piece, EditBatch batch, IReadOnlySet<int> fixedPoints, IReadOnlyList<Vec2>? hinge = null)
    {
        private readonly HashSet<int> moved = [];
        private readonly Drill[] drills = [.. piece.Drills];
        private readonly Annotation[] notes = [.. piece.Annotations];

        public Drill[] Drills => drills;
        public Annotation[] Notes => notes;

        private void Move(int id, Affine2 move)
        {
            if (fixedPoints.Contains(id) || !moved.Add(id)) return;
            var p = d.PointOf(id);
            batch.MovedPoints[id] = move.Apply(p.Position);
            if (p.Grade is not null || hinge is not null) batch.Regraded[id] = LineParts.TurnGrade(p.Grade, move, hinge);
            batch.Turned[id] = (id, move.Linear);
        }

        /// <summary>Mueve esas líneas del contorno y, si se da su zona, lo que hay dentro (internas, taladros y textos; el hilo no).</summary>
        public void Carry(IReadOnlyCollection<int> lines, Affine2 move, IReadOnlyList<Vec2>? region, IReadOnlyCollection<InternalLine> internals)
        {
            if (d.Pieces.Any(p => p.Id != piece.Id && lines.Any(l => p.UsesLine(l) || p.UsesInternal(l))))
                throw new ArgumentException("Esa parte del borde es de dos piezas: sepáralas antes de mover la pinza.");
            var edge = lines.SelectMany(l => d.LineOf(l).PointIds).Where(id => !fixedPoints.Contains(id)).ToHashSet();
            var spots = edge.Select(id => d.PointOf(id).Position).ToArray();
            foreach (var id in edge) Move(id, move);
            bool Inside(Vec2 p) => region is not null && Polygon.Contains(region, p);
            foreach (var line in internals)
            {
                var ids = d.LineOf(line.LineId).PointIds;
                if (region is null || d.Pieces.Any(p => p.Id != piece.Id && (p.UsesLine(line.LineId) || p.UsesInternal(line.LineId)))) continue;
                if (ids.All(id => edge.Contains(id) || (!fixedPoints.Contains(id) && Inside(d.PointOf(id).Position))))
                    foreach (var id in ids) Move(id, move);
            }
            var turned = piece.MarksMoved(move.Apply, move.Linear);
            for (var i = 0; i < drills.Length; i++)
                if (Inside(piece.Drills[i].Position) || spots.Any(q => q.NearlyEquals(piece.Drills[i].Position, 0.05))) drills[i] = turned.Drills[i];
            for (var i = 0; i < notes.Length; i++)
                if (Inside(piece.Annotations[i].Position)) notes[i] = turned.Annotations[i];
        }

        /// <summary>Taladros nuevos: los de una pinza que se separa de otra con la que compartía punta.</summary>
        public List<Drill> Extra { get; } = [];

        /// <summary>El taladro de la pinza sigue a su punta. Si otra pinza tiene la punta en el mismo sitio, a ella le queda el suyo.</summary>
        public void FollowApex(Dart dart, DartShape old, Vec2 apex, Vec2 center)
        {
            if (apex.NearlyEquals(old.Apex, 1e-9) && center.NearlyEquals(old.MouthCenter, 1e-9)) return;
            var twin = piece.Darts.Any(x => x != dart && d.PointOf(x.ApexPointId).Position.NearlyEquals(old.Apex, 0.01));
            foreach (var i in OwnDrills(dart))
            {
                var moved = piece.Drills[i] with { Position = WithAxis(piece.Drills[i].Position, old.Apex, old.MouthCenter, apex, center) };
                if (!twin) drills[i] = moved;
                else
                {
                    drills[i] = piece.Drills[i];
                    if (!moved.Position.NearlyEquals(piece.Drills[i].Position, 0.01)) Extra.Add(moved);
                }
            }
        }

        /// <summary>Taladros propios de una pinza (los que están junto a su ápice y no más cerca de otra).</summary>
        public int[] OwnDrills(Dart dart)
        {
            double To(Dart x, Drill h) => d.PointOf(x.ApexPointId).Position.DistanceTo(h.Position);
            return Enumerable.Range(0, drills.Length)
                .Where(i => To(dart, piece.Drills[i]) <= OwnDrillMm && piece.Darts.All(x => To(x, piece.Drills[i]) >= To(dart, piece.Drills[i]) - 1e-9)).ToArray();
        }
    }

    /// <summary>El sitio de un taladro junto al ápice cuando la pinza cambia de eje: igual de lejos del ápice y del eje.</summary>
    private static Vec2 WithAxis(Vec2 at, Vec2 oldApex, Vec2 oldCenter, Vec2 newApex, Vec2 newCenter)
    {
        var (u, v) = ((oldCenter - oldApex).Normalized(), (newCenter - newApex).Normalized());
        var offset = at - oldApex;
        var (along, across) = (offset.Dot(u), u.Cross(offset));
        return newApex + v * along + new Vec2(-v.Y, v.X) * across;
    }

    /// <summary>
    /// Mueve el tramo de contorno entre la pinza y su destino: por un lado cierra (toda o en parte) la pinza y por el otro
    /// abre una nueva o ensancha la de destino.
    /// </summary>
    private static EditBatch Carry(PatternDocument d, int pieceId, Dart from, Carrying c)
    {
        var piece = d.PieceOf(pieceId);
        var directed = PieceOpen.Directed(d, piece);
        var n = directed.Length;
        var polys = d.PieceEdgePolylines(piece);
        var (ia, ib) = (piece.EdgeIndexOf(from.LegALineId), piece.EdgeIndexOf(from.LegBLineId));
        var shape = DartGeometry.Shape(d, piece, from);
        var goalForward = c.Into is { } t1 ? directed[piece.EdgeIndexOf(t1.LegALineId)].From : c.PointId!.Value;
        var goalBackward = c.Into is { } t2 ? directed[piece.EdgeIndexOf(t2.LegBLineId)].To : c.PointId!.Value;

        // Tramos hacia delante desde la boca B, o hacia atrás desde la boca A, hasta el destino.
        List<int>? Walk(int start, int step, Func<int, bool> arrived, int stop)
        {
            var list = new List<int>();
            for (var i = start; list.Count < n; i = (i + step + n) % n)
            {
                if (i == stop) return null;
                list.Add(i);
                if (arrived(i)) return list;
            }
            return null;
        }
        var forwardArc = Walk((ib + 1) % n, 1, i => directed[i].To == goalForward, ia);
        var backwardArc = Walk((ia - 1 + n) % n, -1, i => directed[i].From == goalBackward, ib);
        if (c.Into is null ? forwardArc is null || backwardArc is null : forwardArc is null && backwardArc is null) throw new ArgumentException(OutsideDart);
        double LengthOf(List<int> arc) => arc.Sum(i => Polyline.Length(polys[i]));
        bool Chosen()
        {
            if (forwardArc is null) return false;
            if (backwardArc is null) return true;
            if (c.Forward is bool known) return known;
            var hold = c.HoldAt is { } at
                ? Enumerable.Range(0, n).Where(i => i != ia && i != ib).MinBy(i => Polyline.Closest(polys[i], at).Distance)
                : c.HoldLineId is int line ? piece.EdgeIndexOf(line) : -1;
            if (forwardArc.Contains(hold)) return false;
            if (backwardArc.Contains(hold)) return true;
            return LengthOf(forwardArc) <= LengthOf(backwardArc);
        }
        var forward = Chosen();
        var arc = (forward ? forwardArc : backwardArc)!;
        var arcLines = arc.Select(i => directed[i].Edge.LineId).ToList();

        var pivot = c.Pivot ?? shape.Apex;
        Affine2 move;
        if (c.Slide)
            move = Affine2.Translation((forward ? shape.MouthA - shape.MouthB : shape.MouthB - shape.MouthA) * c.Fraction);
        else
        {
            var (va, vb) = (shape.MouthA - pivot, shape.MouthB - pivot);
            if (va.Length < 1 || vb.Length < 1) throw new ArgumentException("El punto de giro está demasiado cerca del borde de la pinza.");
            var close = Math.Atan2(vb.Cross(va), vb.Dot(va)); // lleva la boca B sobre la A
            move = Affine2.Rotation(pivot, (forward ? close : -close) * c.Fraction);
        }

        var full = c.Fraction >= 1 - 1e-9;
        var movingMouth = forward ? directed[ib].To : directed[ia].From;
        var fixedMouth = forward ? directed[ia].From : directed[ib].To;
        var (movingMouthAt, fixedMouthAt) = (d.PointOf(movingMouth).Position, d.PointOf(fixedMouth).Position);
        if (full && move.Apply(movingMouthAt).DistanceTo(fixedMouthAt) > 0.5)
            throw new ArgumentException(c.Pivot is { } gp && !gp.NearlyEquals(shape.Apex, 0.01)
                ? "Con ese punto de giro la pinza no cierra bien: ponlo sobre el eje de la pinza (en la línea del medio)."
                : "Las patas de la pinza no miden lo mismo: iguálalas antes.");

        var batch = new EditBatch();
        var clean = DropCap(batch, d, piece, from);
        if (c.Into is { } target) clean = DropCap(batch, d, clean, target);
        var notches = (IReadOnlyList<Notch>)piece.Notches;
        var goal = forward ? goalForward : goalBackward;
        var goalPoint = d.PointOf(goal);

        // Lo que se mueve: el tramo y, si gira, lo que hay entre él, el ápice y el punto de giro.
        var fixedPoints = new HashSet<int>();
        if (c.Into is null) fixedPoints.Add(goal);
        if (full) fixedPoints.Add(movingMouth);
        var region = c.Slide ? null
            : forward ? (IReadOnlyList<Vec2>)[.. arc.SelectMany(i => polys[i]), pivot, shape.Apex]
            : [.. arc.AsEnumerable().Reverse().SelectMany(i => polys[i]), shape.Apex, pivot];
        // En cada talla se gira alrededor de donde está la punta en esa talla.
        var hinge = d.PointOf(from.ApexPointId).Grade;
        var mover = new PartMover(d, piece, batch, fixedPoints, hinge);
        mover.Carry(arcLines, move, region, clean.Internals.ToArray());
        var drills = mover.Drills;
        var ownDrills = mover.OwnDrills(from);
        foreach (var i in ownDrills) drills[i] = piece.Drills[i];
        var extraDrills = new List<Drill>();
        var goneDrills = new HashSet<int>();

        var newPoints = arcLines.ToDictionary(id => id, id => d.LineOf(id).PointIds.ToArray());
        var goalMoved = goal;
        if (c.Into is null)
        {
            // Punto de la abertura: el fijo se queda; nace su copia movida al final del tramo que se mueve.
            goalMoved = batch.NewId(d);
            batch.AddedPoints.Add((goalMoved, move.Apply(goalPoint.Position), LineParts.TurnGrade(goalPoint.Grade, move, hinge)));
            newPoints[arcLines[^1]] = newPoints[arcLines[^1]].Select(q => q == goal ? goalMoved : q).ToArray();
        }
        if (full) newPoints[arcLines[0]] = newPoints[arcLines[0]].Select(q => q == movingMouth ? fixedMouth : q).ToArray();
        foreach (var (id, ids) in newPoints)
        {
            var l = d.LineOf(id);
            if (!ids.SequenceEqual(l.PointIds)) batch.ReplacedLines.Add(l.WithPoints(ids, l.Corners));
        }

        var edges = piece.Edges.Select((e, i) => (Edge: e, Seam: piece.SeamMm[i])).ToList();
        var oldLegs = new[] { from.LegALineId, from.LegBLineId };
        var hadMarks = piece.Notches.Any(x => oldLegs.Contains(x.LineId));
        var darts = piece.Darts.ToList();
        var shared = d.Lines.Any(l => !oldLegs.Contains(l.Id) && l.Uses(from.ApexPointId));
        var added = new List<Notch>();

        if (c.Into is { } into)
        {
            // La pinza de destino se ensancha: una de sus bocas va con el tramo y el ápice se pone sobre el eje nuevo.
            var old = DartGeometry.Shape(d, piece, into);
            var (newA, newB) = forward ? (move.Apply(old.MouthA), old.MouthB) : (old.MouthA, move.Apply(old.MouthB));
            var center = (newA + newB) * 0.5;
            var length = c.NewLengthMm ?? old.LengthMm;
            var apex = c.Slide ? center + (old.Apex - old.MouthCenter) * (length / old.LengthMm) : OnAxis(newA, newB, length, old.Apex);
            batch.MovedPoints[into.ApexPointId] = apex;
            mover.FollowApex(into, old, apex, center);
            notches = LegNotches(notches, into.LegALineId, old.Apex.DistanceTo(old.MouthA), apex.DistanceTo(newA));
            notches = LegNotches(notches, into.LegBLineId, old.Apex.DistanceTo(old.MouthB), apex.DistanceTo(newB));
            // El taladro de la que se cierra sobra, salvo que las dos tuvieran la punta en el mismo sitio y fuera de las dos.
            var together = old.Apex.NearlyEquals(shape.Apex, 0.01);
            if (full && (!together || mover.Extra.Count > 0)) goneDrills.UnionWith(ownDrills);
        }
        else
        {
            // Pinza nueva en la abertura.
            var (z, zMoved) = (goalPoint.Position, move.Apply(goalPoint.Position));
            var center = (z + zMoved) * 0.5;
            Vec2 apex;
            if (c.Slide) apex = center + (shape.Apex - shape.MouthCenter) * ((c.NewLengthMm ?? shape.LengthMm) / shape.LengthMm);
            else if (c.NewLengthMm is double length)
            {
                if ((pivot - center).Length < 1) throw new ArgumentException("El punto de giro está demasiado cerca de la abertura.");
                apex = center + (pivot - center).Normalized() * length;
            }
            else apex = pivot;
            // Cada pinza con su propia punta: aunque caigan en el mismo sitio, cambiar una no toca la otra.
            var apexId = from.ApexPointId;
            var apexGrade = c.Slide ? goalPoint.Grade : hinge;
            if (full && !shared)
            {
                batch.MovedPoints[apexId] = apex;
                batch.Regraded[apexId] = apexGrade;
            }
            else
            {
                apexId = batch.NewId(d);
                batch.AddedPoints.Add((apexId, apex, apexGrade));
            }
            if (!apex.NearlyEquals(shape.Apex, 1e-9))
            {
                var carried = ownDrills.Select(i => piece.Drills[i] with { Position = WithAxis(piece.Drills[i].Position, shape.Apex, shape.MouthCenter, apex, center) });
                extraDrills.AddRange(carried);
                if (full) goneDrills.UnionWith(ownDrills);
            }
            var (fromId, toId) = forward ? (goalMoved, goal) : (goal, goalMoved);
            var legA = new LineEntity(batch.NewId(d), [fromId, apexId], LineKind.Straight, null);
            var legB = new LineEntity(batch.NewId(d), [apexId, toId], LineKind.Straight, null);
            batch.AddedLines.Add(legA);
            batch.AddedLines.Add(legB);
            var last = arc[^1];
            edges.InsertRange(forward ? last + 1 : last, [(new PieceEdge(legA.Id, false), piece.SeamMm[last]), (new PieceEdge(legB.Id, false), piece.SeamMm[last])]);
            if (hadMarks)
            {
                added.Add(new Notch(legA.Id, 0));
                added.Add(new Notch(legB.Id, apex.DistanceTo(forward ? z : zMoved)));
            }
            darts.Add(new Dart(apexId, legA.Id, legB.Id, from.Press));
        }

        if (full)
        {
            edges.RemoveAll(x => oldLegs.Contains(x.Edge.LineId));
            notches = notches.Where(x => !oldLegs.Contains(x.LineId)).ToArray();
            darts.Remove(from);
            foreach (var leg in oldLegs) batch.RemovedLines.Add(leg);
            var keep = new HashSet<int>(oldLegs.Concat(arcLines));
            if (!d.Lines.Any(l => !keep.Contains(l.Id) && l.Uses(movingMouth))) batch.RemovedPoints.Add(movingMouth);
            if (c.Into is not null && !shared) batch.RemovedPoints.Add(from.ApexPointId);
        }
        else if (!shared && (c.Slide || !pivot.NearlyEquals(shape.Apex, 1e-9)))
        {
            // Lo que queda de la vieja conserva su largo, con el ápice sobre su eje nuevo.
            var (newA, newB) = forward ? (fixedMouthAt, move.Apply(movingMouthAt)) : (move.Apply(movingMouthAt), fixedMouthAt);
            var center = (newA + newB) * 0.5;
            var apex = c.Slide ? center + (shape.Apex - shape.MouthCenter) : OnAxis(newA, newB, shape.LengthMm, shape.Apex);
            batch.MovedPoints[from.ApexPointId] = apex;
            mover.FollowApex(from, shape, apex, center);
            notches = LegNotches(notches, from.LegALineId, shape.Apex.DistanceTo(shape.MouthA), apex.DistanceTo(newA));
            notches = LegNotches(notches, from.LegBLineId, shape.Apex.DistanceTo(shape.MouthB), apex.DistanceTo(newB));
        }

        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges.Select(x => x.Edge).ToArray(), edges.Select(x => x.Seam).ToArray(),
            [.. notches, .. added], piece.GrainStart, piece.GrainEnd, clean.Internals,
            [.. drills.Where((_, i) => !goneDrills.Contains(i)), .. extraDrills, .. mover.Extra], mover.Notes, darts, piece.Pleats, piece.Gathers));
        return batch;
    }

    /// <summary>
    /// ¿Por qué lado se llega de la pinza a ese punto (o a esa otra pinza) sin pasar por una esquina? Las pinzas de en medio
    /// se saltan. True: hacia delante; null: por ninguno.
    /// </summary>
    private static bool? SmoothWay(PatternDocument d, PieceEntity piece, Dart from, int goalForward, int goalBackward)
    {
        var directed = PieceOpen.Directed(d, piece);
        var polys = d.PieceEdgePolylines(piece);
        var n = directed.Length;
        var legs = piece.Darts.SelectMany(x => new[] { x.LegALineId, x.LegBLineId }).ToHashSet();
        double? Way(int start, int step)
        {
            Vec2? before = null;
            var total = 0.0;
            for (int i = start, k = 0; k < n; i = (i + step + n) % n, k++)
            {
                if (directed[i].Edge.LineId == from.LegALineId || directed[i].Edge.LineId == from.LegBLineId) return null;
                if (legs.Contains(directed[i].Edge.LineId)) continue;
                var length = Polyline.Length(polys[i]);
                var (first, last) = (Polyline.AtDistance(polys[i], 0).Tangent, Polyline.AtDistance(polys[i], length).Tangent);
                if (step < 0) (first, last) = (last, first);
                if (before is { } b && Math.Abs(Math.Atan2(b.Cross(first), b.Dot(first))) > CornerDeg * Math.PI / 180) return null;
                before = last;
                total += length;
                if ((step > 0 ? directed[i].To : directed[i].From) == (step > 0 ? goalForward : goalBackward)) return total;
            }
            return null;
        }
        var forward = Way((piece.EdgeIndexOf(from.LegBLineId) + 1) % n, 1);
        var backward = Way((piece.EdgeIndexOf(from.LegALineId) - 1 + n) % n, -1);
        return forward is null && backward is null ? null : backward is null || forward <= backward;
    }

    /// <summary>Punto del contorno que hay en ese sitio (ya partido).</summary>
    private static int ContourPointAt(PatternDocument d, PieceEntity piece, Vec2 at)
    {
        var best = PieceOpen.Directed(d, piece).MinBy(x => d.PointOf(x.From).Position.DistanceTo(at));
        if (d.PointOf(best.From).Position.DistanceTo(at) > 0.6) throw new ArgumentException("Señala el sitio en el borde de la pieza.");
        return best.From;
    }

    /// <summary>
    /// Reparte la pinza en su misma línea: se abren pinzas nuevas en esos sitios y el trozo de en medio se mueve a lo largo de
    /// la boca, sin girar. <paramref name="amountMm"/>: lo que se quita en total a la pinza, a partes iguales entre las nuevas.
    /// </summary>
    public static ICommand Spread(PatternDocument doc, int pieceId, int dartIndex, IReadOnlyList<Vec2> openings, double amountMm)
    {
        var piece = doc.PieceOf(pieceId);
        var dart = DartAt(doc, piece, dartIndex);
        var shape = DartGeometry.Shape(doc, piece, dart);
        if (openings.Count == 0) throw new ArgumentException("Señala en la misma línea dónde se abre cada pinza nueva.");
        if (!double.IsFinite(amountMm) || amountMm <= 0 || amountMm > shape.MouthMm + 1e-6)
            throw new ArgumentException("Escribe una medida mayor que 0 y no mayor que el ancho de la pinza.");
        var each = amountMm / openings.Count;
        // Primero las de más cerca: así las demás no se han movido cuando les toca.
        var places = openings.Select(p => PieceOpen.OnContour(doc, piece, p)).OrderBy(p => p.DistanceTo(shape.MouthCenter)).ToArray();
        if (places.Any(p => p.DistanceTo(shape.MouthA) < 1 || p.DistanceTo(shape.MouthB) < 1)) throw new ArgumentException(OutsideDart);
        for (var i = 0; i < places.Length; i++)
            for (var j = i + 1; j < places.Length; j++)
                if (places[i].DistanceTo(places[j]) < 1) throw new ArgumentException("Dos pinzas nuevas están en el mismo sitio.");
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var at in places)
        {
            steps.Add(d => PieceOpen.SplitAt(d, pieceId, at));
            steps.Add(d => new ApplyEditCommand("Repartir pinza", dd =>
            {
                var pc = dd.PieceOf(pieceId);
                var z = ContourPointAt(dd, pc, at);
                if (SmoothWay(dd, pc, dart, z, z) is not bool forward)
                    throw new ArgumentException("Ese sitio no está en la misma línea que la pinza: para llevarla a otra línea usa «Trasladar pinza».");
                var fraction = Math.Min(1, each / DartGeometry.Shape(dd, pc, dart).MouthMm);
                return Carry(dd, pieceId, dart, new Carrying(fraction) { PointId = z, Slide = true, Forward = forward });
            }));
        }
        steps.Add(_ => new CheckDart(pieceId));
        return new SequenceCommand("Repartir pinza", [.. steps]);
    }

    /// <summary>
    /// Junta una pinza con otra: la primera se cierra y la segunda se queda con las dos. En la misma línea, el trozo de en
    /// medio se mueve; girando, gira alrededor de <paramref name="pivot"/> (sin él, el ápice de la que se cierra).
    /// </summary>
    public static ICommand Combine(PatternDocument doc, int pieceId, int dartIndex, int intoIndex, bool rotate, double? newLengthMm = null,
        Vec2? pivot = null, Vec2? holdAt = null)
    {
        var piece = doc.PieceOf(pieceId);
        var from = DartAt(doc, piece, dartIndex);
        var into = DartAt(doc, piece, intoIndex);
        if (dartIndex == intoIndex) throw new ArgumentException("Elige otra pinza de la misma pieza para juntarlas.");
        CheckPivotAndLength(doc, piece, rotate ? pivot : null, newLengthMm);
        if (Uneven(doc, piece, from))
            return new SequenceCommand("Juntar pinzas", d => Even(d, pieceId, dartIndex), d => Combine(d, pieceId, dartIndex, intoIndex, rotate, newLengthMm, pivot, holdAt));
        return new SequenceCommand("Juntar pinzas",
            d => new ApplyEditCommand("Juntar pinzas", dd =>
            {
                var c = new Carrying(1) { Into = into, NewLengthMm = newLengthMm };
                if (rotate) return Carry(dd, pieceId, from, c with { Pivot = pivot, HoldAt = holdAt });
                var pc = dd.PieceOf(pieceId);
                var directed = PieceOpen.Directed(dd, pc);
                var way = SmoothWay(dd, pc, from, directed[pc.EdgeIndexOf(into.LegALineId)].From, directed[pc.EdgeIndexOf(into.LegBLineId)].To);
                if (way is not bool forward)
                    throw new ArgumentException("Esas pinzas no están en la misma línea: elige «En otra línea (gira)» para juntarlas.");
                return Carry(dd, pieceId, from, c with { Slide = true, Forward = forward });
            }),
            _ => new CheckDart(pieceId));
    }

    /// <summary>
    /// Pinza con holgura: la pieza se corta de la abertura al punto <paramref name="slash"/> del otro borde y se abre con bisagra
    /// en él; la pinza ocupa lo que se ha abierto, así que cosida la pieza no pierde tela. El ancho, en mm o en grados.
    /// </summary>
    /// <param name="apex">Hasta dónde llega: cuenta su distancia a la abertura; el ápice va sobre el eje de la pinza.</param>
    /// <param name="moveOther">Se mueve la otra parte de la pieza (sin marcar, la que no lleva el hilo).</param>
    public static ICommand WithFullness(PatternDocument doc, int pieceId, Vec2 opening, Vec2 apex, Vec2 slash, double? mouthMm, double? angleDeg,
        bool moveOther, DartPress press = DartPress.TowardA, bool marks = true)
    {
        var piece = doc.PieceOf(pieceId);
        var from = PieceOpen.OnContour(doc, piece, opening);
        var to = PieceOpen.OnContour(doc, piece, slash);
        var reach = from.DistanceTo(to);
        var width = mouthMm ?? (angleDeg is double a && double.IsFinite(a) && a > 0 && a < 180 ? 2 * reach * Math.Sin(a * Math.PI / 360) : double.NaN);
        if (!double.IsFinite(width) || width <= 0) throw new ArgumentException("Escribe el ancho de la pinza, en cm o en grados.");
        var length = from.DistanceTo(apex);
        if (length <= MinLengthMm) throw new ArgumentException("La pinza es demasiado corta.");
        if (length >= reach - 1) throw new ArgumentException("La punta de la pinza tiene que quedar antes del punto hasta donde se corta.");
        OpenResult? opened = null;
        return new SequenceCommand("Pinza con holgura",
            d => PieceOpen.Open(d, pieceId, from, to, width, 0, r => opened = r, moveOther),
            d => new ApplyEditCommand("Pinza con holgura", dd =>
            {
                var center = (dd.PointOf(opened!.FixedStartPointId).Position + dd.PointOf(opened.MovedStartPointId).Position) * 0.5;
                return Open(dd, pieceId, opened.BridgeLineIds[0], center + (to - center).Normalized() * length, press, marks, rigid: false);
            }),
            _ => new CheckDart(pieceId));
    }

    /// <summary>
    /// Deja la boca en <paramref name="mouthMm"/> moviendo las dos patas o una. Con <paramref name="slash"/> la pieza se corta
    /// hasta ese punto del borde y se abre o se cierra girando en él (cambia la holgura); sin él, solo se mueven las bocas.
    /// </summary>
    public static ICommand Resize(PatternDocument doc, int pieceId, int dartIndex, double mouthMm, DartSide side, Vec2? slash)
    {
        var piece = doc.PieceOf(pieceId);
        var dart = DartAt(doc, piece, dartIndex);
        if (!double.IsFinite(mouthMm) || mouthMm <= 0) throw new ArgumentException("Escribe el ancho de la pinza (cm).");
        if (slash is null)
            return new SequenceCommand("Cambiar ancho",
                d => new ApplyEditCommand("Cambiar ancho", dd => MoveMouths(dd, pieceId, dart, mouthMm, side)),
                _ => new CheckDart(pieceId));
        var at = PieceOpen.OnContour(doc, piece, slash.Value);
        var s = DartGeometry.Shape(doc, piece, dart);
        var sew = doc.PieceSewLine(piece);
        if (at.DistanceTo(s.MouthA) < 1 || at.DistanceTo(s.MouthB) < 1) throw new ArgumentException(OutsideDart);
        if (Polyline.Intersections([s.Apex, at], [.. sew, sew[0]]).Any(h => h.DistanceTo(s.Apex) > 0.5 && h.DistanceTo(at) > 0.5)
            || !Polygon.Contains(sew, (s.Apex + at) * 0.5))
            throw new ArgumentException("De la punta de la pinza a ese sitio no se puede cortar recto por dentro de la pieza: elige otro.");
        return new SequenceCommand("Cambiar ancho",
            d => PieceOpen.SplitAt(d, pieceId, at),
            d => new ApplyEditCommand("Cambiar ancho", dd => TurnSides(dd, pieceId, dart, mouthMm, side, at)),
            _ => new CheckDart(pieceId));
    }

    private static EditBatch MoveMouths(PatternDocument d, int pieceId, Dart dart, double mouthMm, DartSide side)
    {
        var piece = d.PieceOf(pieceId);
        var s = DartGeometry.Shape(d, piece, dart);
        var chord = (s.MouthB - s.MouthA) * (1 / s.MouthMm);
        var (a, b) = side switch
        {
            DartSide.A => (s.MouthB - chord * mouthMm, s.MouthB),
            DartSide.B => (s.MouthA, s.MouthA + chord * mouthMm),
            _ => (s.MouthCenter - chord * (mouthMm / 2), s.MouthCenter + chord * (mouthMm / 2)),
        };
        var batch = new EditBatch();
        var clean = DropCap(batch, d, piece, dart);
        if (side != DartSide.B) batch.MovedPoints[d.LineOf(dart.LegALineId).PointIds.Single(q => q != dart.ApexPointId)] = a;
        if (side != DartSide.A) batch.MovedPoints[d.LineOf(dart.LegBLineId).PointIds.Single(q => q != dart.ApexPointId)] = b;
        var notches = LegNotches(piece.Notches, dart.LegALineId, s.Apex.DistanceTo(s.MouthA), s.Apex.DistanceTo(a));
        batch.ReplacedPieces.Add(clean.WithNotches(LegNotches(notches, dart.LegBLineId, s.Apex.DistanceTo(s.MouthB), s.Apex.DistanceTo(b))));
        return batch;
    }

    private static EditBatch TurnSides(PatternDocument d, int pieceId, Dart dart, double mouthMm, DartSide side, Vec2 slashAt)
    {
        var piece = d.PieceOf(pieceId);
        var s = DartGeometry.Shape(d, piece, dart);
        var slashId = ContourPointAt(d, piece, slashAt);
        var hinge = d.PointOf(slashId).Position;
        var (va, vb) = (s.MouthA - hinge, s.MouthB - hinge);
        var cos = (va.Dot(va) + vb.Dot(vb) - mouthMm * mouthMm) / (2 * va.Length * vb.Length);
        if (cos is > 1 or < -1) throw new ArgumentException("Con ese corte la pinza no puede tener ese ancho: prueba otra medida u otro sitio.");
        var now = Math.Atan2(va.Cross(vb), va.Dot(vb));
        var grow = (Math.Acos(cos) - Math.Abs(now)) * Math.Sign(now); // hacia la boca B
        var (turnA, turnB) = side switch { DartSide.A => (-grow, 0.0), DartSide.B => (0.0, grow), _ => (-grow / 2, grow / 2) };

        var directed = PieceOpen.Directed(d, piece);
        var n = directed.Length;
        var polys = d.PieceEdgePolylines(piece);
        var (ia, ib) = (piece.EdgeIndexOf(dart.LegALineId), piece.EdgeIndexOf(dart.LegBLineId));
        var start = Array.FindIndex(directed, x => x.From == slashId);
        List<int> Run(int from, int to)
        {
            var list = new List<int>();
            for (var i = from; i != to; i = (i + 1) % n) list.Add(i);
            return list;
        }
        var sideA = Run(start, ia);
        var sideB = Run((ib + 1) % n, start);

        var batch = new EditBatch();
        var clean = DropCap(batch, d, piece, dart);
        var mover = new PartMover(d, piece, batch, new HashSet<int> { slashId }, d.PointOf(slashId).Grade);
        foreach (var (part, turn) in new[] { (sideA, turnA), (sideB, turnB) })
            if (turn != 0)
                mover.Carry(part.Select(i => directed[i].Edge.LineId).ToArray(), Affine2.Rotation(hinge, turn),
                    [.. part.SelectMany(i => polys[i]), s.Apex], clean.Internals.ToArray());
        var (a, b) = (Affine2.Rotation(hinge, turnA).Apply(s.MouthA), Affine2.Rotation(hinge, turnB).Apply(s.MouthB));
        var apex = OnAxis(a, b, s.LengthMm, s.Apex);
        batch.MovedPoints[dart.ApexPointId] = apex;
        mover.FollowApex(dart, s, apex, (a + b) * 0.5);
        var notches = LegNotches(piece.Notches, dart.LegALineId, s.Apex.DistanceTo(s.MouthA), apex.DistanceTo(a));
        notches = LegNotches(notches, dart.LegBLineId, s.Apex.DistanceTo(s.MouthB), apex.DistanceTo(b));
        batch.ReplacedPieces.Add(clean.WithNotches(notches).WithDrills([.. mover.Drills, .. mover.Extra]).WithAnnotations(mover.Notes));
        return batch;
    }
}
