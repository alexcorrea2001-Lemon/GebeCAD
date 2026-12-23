using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Puntos y puentes que deja una apertura: los fijos (p1, p2), los movidos (p1′, p2′) y los puentes p1→p1′ y p2′→p2.</summary>
public sealed record OpenResult(int FixedStartPointId, int FixedEndPointId, int MovedStartPointId, int MovedEndPointId, IReadOnlyList<int> BridgeLineIds);

/// <summary>Abrir una pieza por una línea: un lado se queda y el otro se separa con un movimiento rígido.</summary>
public static class PieceOpen
{
    /// <summary>Distancia máxima de un clic al borde para que cuente como «en el borde» (mm).</summary>
    private const double OnEdgeMm = 1;

    /// <summary>Un sitio a menos de esto de un punto del contorno se toma como ese punto (mm).</summary>
    private const double SnapMm = 0.5;

    /// <summary>
    /// Abre la pieza por la recta <paramref name="from"/>–<paramref name="to"/> (las dos en el borde): la parte que no
    /// lleva el hilo se separa <paramref name="amountStartMm"/> en el primer extremo y <paramref name="amountEndMm"/>
    /// en el segundo (iguales: en paralelo; distintas: girando; una a 0: con bisagra en ese extremo). Con
    /// <paramref name="moveOther"/> se mueve la otra parte; con <paramref name="hold"/>, la que no está del lado de ese sitio.
    /// </summary>
    public static SequenceCommand Open(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, double amountStartMm, double amountEndMm,
        Action<OpenResult>? done = null, bool moveOther = false, Vec2? hold = null)
    {
        if (!double.IsFinite(amountStartMm) || !double.IsFinite(amountEndMm) || amountStartMm < 0 || amountEndMm < 0 || amountStartMm + amountEndMm <= 0)
            throw new ArgumentException("Escribe cuánto se abre la pieza (cm).");
        var piece = doc.PieceOf(pieceId);
        var p1 = OnContour(doc, piece, from);
        var p2 = OnContour(doc, piece, to);
        if (p1.DistanceTo(p2) < 1) throw new ArgumentException("La línea es demasiado corta.");
        var sew = doc.PieceSewLine(piece);
        var crossings = Polyline.Intersections([p1, p2], [.. sew, sew[0]]).Where(h => h.DistanceTo(p1) > SnapMm && h.DistanceTo(p2) > SnapMm);
        if (crossings.Any() || !Polygon.Contains(sew, (p1 + p2) * 0.5))
            throw new ArgumentException("La línea tiene que cruzar la pieza de lado a lado una sola vez.");

        return new SequenceCommand("Abrir pieza",
            d => SplitAt(d, pieceId, p1),
            d => SplitAt(d, pieceId, p2),
            d => new ApplyEditCommand("Abrir pieza", dd => Separate(dd, pieceId, p1, p2, amountStartMm, amountEndMm, done, moveOther, hold)));
    }

    /// <summary>Por debajo de esto (mm de distancia al borde o grados de giro) el abanico avisa de que puede deformar.</summary>
    private const double NearBorderMm = 30;
    private const double BigTurnDeg = 30;

    /// <summary>Lo más que se corre la punta de un borde para juntar las dos partes (mm).</summary>
    private const double MaxJoinMm = 15;

    private const string DeformTooMuch = "El abanico deforma demasiado esa zona: usa «Solo marcar».";

    /// <summary>
    /// Abre la pieza en abanico desde un sitio del borde hasta un punto interior: la parte que no lleva el hilo gira
    /// alrededor de ese punto hasta abrir <paramref name="amountMm"/> en el borde. Al otro lado del punto, la parte
    /// girada se monta sobre la fija: ese solape se recorta. Si no se puede recortar limpio, no cambia nada.
    /// </summary>
    public static SequenceCommand OpenToPoint(PatternDocument doc, int pieceId, Vec2 from, Vec2 pivot, double amountMm,
        Action<OpenResult>? done = null)
    {
        if (!double.IsFinite(amountMm) || amountMm <= 0) throw new ArgumentException("Escribe cuánto se abre la pieza (cm).");
        var piece = doc.PieceOf(pieceId);
        var sew = doc.PieceSewLine(piece);
        if (!Polygon.Contains(sew, pivot)) throw new ArgumentException("El punto final tiene que estar dentro de la pieza.");
        var p1 = OnContour(doc, piece, from);
        var reach = p1.DistanceTo(pivot);
        if (reach < 1) throw new ArgumentException("El punto final está demasiado cerca del borde.");
        if (amountMm >= 2 * reach) throw new ArgumentException("La apertura es demasiado grande para esa línea.");
        var closed = (IReadOnlyList<Vec2>)[.. sew, sew[0]];
        if (Polyline.Intersections([p1, pivot], closed).Any(h => h.DistanceTo(p1) > SnapMm))
            throw new ArgumentException("La línea tiene que ir del borde al punto sin salirse de la pieza.");
        var dir = (pivot - p1) * (1 / reach);
        var size = sew.Max(v => v.DistanceTo(pivot)) * 2 + 1;
        var hits = Polyline.Intersections([pivot, pivot + dir * size], closed);
        if (hits.Count == 0) throw new ArgumentException(DeformTooMuch);
        var q = OnContour(doc, piece, hits.MinBy(h => h.DistanceTo(pivot)));
        var angle = 2 * Math.Asin(amountMm / (2 * reach));

        (Vec2 Fixed, Vec2 Moving)? trim = null;
        return new SequenceCommand("Abrir en abanico",
            d => SplitAt(d, pieceId, p1),
            d => SplitAt(d, pieceId, q),
            d =>
            {
                trim = FindTrim(d, pieceId, p1, q, pivot, angle);
                return SplitAt(d, pieceId, trim.Value.Fixed);
            },
            d => SplitAt(d, pieceId, trim!.Value.Moving),
            d => new ApplyEditCommand("Abrir en abanico", dd => Fan(dd, pieceId, p1, q, pivot, angle, trim!.Value, reach, done)));
    }

    /// <summary>Los dos lados del contorno entre dos puntos suyos, y cuál se mueve (el que no lleva el hilo).</summary>
    private sealed record Sides((PieceEdge Edge, int From, int To)[] Directed, int Start, int End, List<int> First, List<int> Second, bool MoveFirst)
    {
        public List<int> Moving => MoveFirst ? First : Second;
        public List<int> Fixed => MoveFirst ? Second : First;

        public int IndexFrom(PatternDocument d, Vec2 p) => Array.FindIndex(Directed, x => d.PointOf(x.From).Position.DistanceTo(p) <= SnapMm);

        /// <summary>Tramos de <paramref name="from"/> (incluido) a <paramref name="to"/> (sin incluir), dando la vuelta.</summary>
        public List<int> Run(int from, int to)
        {
            var list = new List<int>();
            for (var i = from; i != to; i = (i + 1) % Directed.Length) list.Add(i);
            return list;
        }
    }

    private static Sides Split(PatternDocument d, PieceEntity piece, Vec2 p1, Vec2 p2)
    {
        var directed = Directed(d, piece);
        int IndexAt(Vec2 p) => Array.FindIndex(directed, x => d.PointOf(x.From).Position.DistanceTo(p) <= SnapMm);
        var ia = IndexAt(p1);
        var ib = IndexAt(p2);
        if (ia < 0 || ib < 0 || ia == ib) throw new ArgumentException("La línea tiene que cruzar la pieza de lado a lado una sola vez.");
        var probe = new Sides(directed, ia, ib, [], [], true);
        var first = probe.Run(ia, ib);
        var second = probe.Run(ib, ia);
        var polys = d.PieceEdgePolylines(piece);
        IReadOnlyList<Vec2> Outline(List<int> chain) => [.. chain.SelectMany(i => polys[i])];
        double Length(List<int> chain) => chain.Sum(i => Polyline.Length(polys[i]));
        var center = (piece.GrainStart + piece.GrainEnd) * 0.5;
        var in1 = Polygon.Contains(Outline(first), center);
        var in2 = Polygon.Contains(Outline(second), center);
        return probe with { First = first, Second = second, MoveFirst = in1 == in2 ? Length(first) <= Length(second) : in2 };
    }

    private static IReadOnlyList<Vec2> Outline(PatternDocument d, PieceEntity piece, IEnumerable<int> chain)
    {
        var polys = d.PieceEdgePolylines(piece);
        return [.. chain.SelectMany(i => polys[i])];
    }

    /// <summary>Giro alrededor de <paramref name="pivot"/> que separa <paramref name="p1"/> hacia el lado que se mueve.</summary>
    private static Affine2 Opening(PatternDocument d, PieceEntity piece, Sides sides, Vec2 p1, Vec2 pivot, double angle)
    {
        var axis = pivot - p1;
        var normal = new Vec2(-axis.Y, axis.X);
        var side = Polygon.Centroid(Outline(d, piece, sides.Moving)) - p1;
        if (side.X * normal.X + side.Y * normal.Y < 0) normal = normal * -1;
        var turn = Affine2.Rotation(pivot, angle);
        var shift = turn.Apply(p1) - p1;
        return shift.X * normal.X + shift.Y * normal.Y >= 0 ? turn : Affine2.Rotation(pivot, -angle);
    }

    /// <summary>Dónde se cruzan, al otro lado del punto, la parte girada y la fija: ese sitio en la fija y en la girada (antes de girar).</summary>
    private static (Vec2 Fixed, Vec2 Moving) FindTrim(PatternDocument d, int pieceId, Vec2 p1, Vec2 q, Vec2 pivot, double angle)
    {
        var piece = d.PieceOf(pieceId);
        var sides = Split(d, piece, p1, q);
        var turn = Opening(d, piece, sides, p1, pivot, angle);
        var polys = d.PieceEdgePolylines(piece);
        // Los tramos que tocan q: los últimos de la parte que va de p1 a q y los primeros de la que va de q a p1.
        var towardQ = sides.First.AsEnumerable().Reverse().Take(3).ToList();
        var fromQ = sides.Second.Take(3).ToList();
        var (movingNear, fixedNear) = sides.MoveFirst ? (towardQ, fromQ) : (fromQ, towardQ);
        (Vec2 Point, double Distance)? best = null;
        foreach (var m in movingNear)
        {
            var turned = polys[m].Select(turn.Apply).ToArray();
            foreach (var f in fixedNear)
                foreach (var hit in Polyline.Intersections(turned, polys[f]))
                {
                    var dist = hit.DistanceTo(q);
                    if (dist > SnapMm && (best is null || dist < best.Value.Distance)) best = (hit, dist);
                }
        }
        if (best is { } x) return (x.Point, turn.Inverse().Apply(x.Point));

        // El borde de enfrente está en cuesta y las dos partes se montan sin llegar a cruzarse (0.37.2): se juntan donde menos se separan,
        // y el final de uno de los dos bordes se corre ese poco. Antes no se podía hacer con casi ninguna pieza de verdad.
        Vec2 Nearest(IEnumerable<IReadOnlyList<Vec2>> lines, Vec2 p) => lines.Select(l => Polyline.Closest(l, p)).MinBy(c => c.Distance).Point;
        var turnedQ = turn.Apply(q);
        var onFixed = Nearest(fixedNear.Select(f => polys[f]), turnedQ);
        var onMoving = Nearest(movingNear.Select(m => (IReadOnlyList<Vec2>)polys[m].Select(turn.Apply).ToArray()), q);
        var (moveIt, moveOther) = (onFixed.DistanceTo(turnedQ), onMoving.DistanceTo(q));
        if (Math.Min(moveIt, moveOther) > MaxJoinMm) throw new ArgumentException(DeformTooMuch);
        return moveIt <= moveOther ? (onFixed, q) : (q, turn.Inverse().Apply(onMoving));
    }

    private static EditBatch Fan(PatternDocument d, int pieceId, Vec2 p1, Vec2 q, Vec2 pivot, double angle, (Vec2 Fixed, Vec2 Moving) trim,
        double reach, Action<OpenResult>? done)
    {
        var piece = d.PieceOf(pieceId);
        var sides = Split(d, piece, p1, q);
        var turn = Opening(d, piece, sides, p1, pivot, angle);
        var directed = sides.Directed;
        var (ia, iq) = (sides.Start, sides.End);
        var ixf = sides.IndexFrom(d, trim.Fixed);
        var ixm = sides.IndexFrom(d, trim.Moving);
        if (ixf < 0 || ixm < 0) throw new ArgumentException(DeformTooMuch);
        List<int> movingKept, movingOverlap, fixedKept, fixedOverlap;
        if (sides.MoveFirst)
        {
            (movingKept, movingOverlap) = (sides.Run(ia, ixm), sides.Run(ixm, iq));
            (fixedOverlap, fixedKept) = (sides.Run(iq, ixf), sides.Run(ixf, ia));
        }
        else
        {
            (movingOverlap, movingKept) = (sides.Run(iq, ixm), sides.Run(ixm, ia));
            (fixedKept, fixedOverlap) = (sides.Run(ia, ixf), sides.Run(ixf, iq));
        }
        if (movingKept.Count == 0 || fixedKept.Count == 0 || movingOverlap.Count + fixedOverlap.Count == 0)
            throw new ArgumentException(DeformTooMuch);
        var removedLines = movingOverlap.Concat(fixedOverlap).Select(i => directed[i].Edge.LineId).ToHashSet();
        var keptMovingLines = movingKept.Select(i => directed[i].Edge.LineId).ToHashSet();
        if (d.Pieces.Any(p => p.Id != pieceId && removedLines.Concat(keptMovingLines).Any(l => p.UsesLine(l) || p.UsesInternal(l))))
            throw new ArgumentException("Esa parte de la pieza comparte borde con otra pieza: sepáralas antes de abrir.");

        var aId = directed[ia].From;
        var xfId = directed[ixf].From;
        var xmId = directed[ixm].From;
        var movingOutline = Outline(d, piece, movingKept);
        var batch = new EditBatch();
        var hinge = d.Points.FirstOrDefault(x => x.Position.DistanceTo(pivot) <= SnapMm)?.Grade;
        IReadOnlyList<Vec2>? Turn(IReadOnlyList<Vec2>? g) => LineParts.TurnGrade(g, turn, hinge);
        var a = d.PointOf(aId);
        var aMoved = batch.NewId(d);
        batch.AddedPoints.Add((aMoved, turn.Apply(a.Position), Turn(a.Grade)));
        foreach (var lineId in keptMovingLines)
        {
            var l = d.LineOf(lineId);
            var ids = l.PointIds.Select(x => x == aId ? aMoved : x == xmId ? xfId : x).ToArray();
            if (!ids.SequenceEqual(l.PointIds)) batch.ReplacedLines.Add(l.WithPoints(ids, l.Corners));
        }
        var moved = new HashSet<int>();
        void Move(int id)
        {
            if (id == aId || id == xmId || !moved.Add(id)) return;
            var p = d.PointOf(id);
            batch.MovedPoints[id] = turn.Apply(p.Position);
            if (p.Grade is not null || hinge is not null) batch.Regraded[id] = Turn(p.Grade);
            batch.Turned[id] = (id, turn.Linear);
        }
        foreach (var lineId in keptMovingLines)
            foreach (var id in d.LineOf(lineId).PointIds) Move(id);
        foreach (var internalLine in piece.Internals)
        {
            var l = d.LineOf(internalLine.LineId);
            if (l.PointIds.All(id => Polygon.Contains(movingOutline, d.PointOf(id).Position) || moved.Contains(id)))
                foreach (var id in l.PointIds) Move(id);
        }

        // Trozos solapados fuera: sus líneas y los puntos que ya no usa nadie.
        foreach (var id in removedLines) batch.RemovedLines.Add(id);
        var remaining = d.Lines.Where(l => !removedLines.Contains(l.Id)).Select(l => batch.ReplacedLines.FirstOrDefault(r => r.Id == l.Id) ?? l).ToList();
        foreach (var id in removedLines.SelectMany(l => d.LineOf(l).PointIds).Append(xmId).Distinct())
            if (id != aId && !remaining.Any(l => l.Uses(id))) batch.RemovedPoints.Add(id);
        foreach (var id in batch.RemovedPoints)
        {
            batch.MovedPoints.Remove(id);
            batch.Regraded.Remove(id);
        }

        var line = new LineEntity(batch.NewId(d), sides.MoveFirst ? [aId, aMoved] : [aMoved, aId], LineKind.Straight, null);
        batch.AddedLines.Add(line);
        var edges = new List<(PieceEdge Edge, double Seam)>();
        var seam = piece.SeamMm[sides.MoveFirst ? fixedKept[^1] : fixedKept[0]];
        foreach (var i in fixedKept) edges.Add((directed[i].Edge, piece.SeamMm[i]));
        if (sides.MoveFirst)
        {
            edges.Add((new PieceEdge(line.Id, false), seam));
            foreach (var i in movingKept) edges.Add((directed[i].Edge, piece.SeamMm[i]));
        }
        else
        {
            foreach (var i in movingKept) edges.Add((directed[i].Edge, piece.SeamMm[i]));
            edges.Add((new PieceEdge(line.Id, false), seam));
        }

        var notches = piece.Notches.Where(n => !removedLines.Contains(n.LineId)).ToArray();
        var drills = piece.Drills.Select(x => Polygon.Contains(movingOutline, x.Position) ? x with { Position = turn.Apply(x.Position) } : x).ToArray();
        var (_, movedNotes) = piece.MarksMoved(turn.Apply, turn.Linear);
        var notes = piece.Annotations.Select((x, i) => Polygon.Contains(movingOutline, x.Position) ? movedNotes[i] : x).ToArray();
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges.Select(x => x.Edge).ToArray(), edges.Select(x => x.Seam).ToArray(),
            notches, piece.GrainStart, piece.GrainEnd, piece.Internals, drills, notes, piece.Darts, piece.Pleats, piece.Gathers));

        // Avisos (no impiden la apertura).
        var warnings = new List<string>();
        if (reach < NearBorderMm || angle * 180 / Math.PI > BigTurnDeg)
            warnings.Add("El giro puede deformar curvas cercanas; si no te sirve, deshaz y usa «Solo marcar».");
        if (piece.Notches.Count - notches.Length is var lost and > 0)
            warnings.Add($"Se han quitado {lost} piquete{(lost == 1 ? "" : "s")} del tramo recortado.");
        var fixedNeighbour = d.LineOf(directed[sides.MoveFirst ? ixf : (ixf - 1 + directed.Length) % directed.Length].Edge.LineId)
            .PointIds.Where(id => id != xfId).Select(id => d.PointOf(id).Position).MinBy(v => v.DistanceTo(trim.Fixed));
        var movingNeighbour = d.LineOf(directed[sides.MoveFirst ? (ixm - 1 + directed.Length) % directed.Length : ixm].Edge.LineId)
            .PointIds.Where(id => id != xmId).Select(id => turn.Apply(d.PointOf(id).Position)).MinBy(v => v.DistanceTo(trim.Fixed));
        var (u, v) = (fixedNeighbour - trim.Fixed, movingNeighbour - trim.Fixed);
        var corner = Math.Abs(Math.Atan2(u.X * v.Y - u.Y * v.X, u.X * v.X + u.Y * v.Y)) * 180 / Math.PI;
        if (corner < 30) warnings.Add("La esquina del recorte queda muy aguda; revisa que se pueda coser.");
        if (warnings.Count > 0) batch.Note = string.Join(" ", warnings);
        done?.Invoke(new OpenResult(aId, xfId, aMoved, xfId, [line.Id]));
        return batch;
    }

    /// <summary>Sitio del contorno más cercano (pegado a un punto del contorno si está a menos de 0,5 mm).</summary>
    internal static Vec2 OnContour(PatternDocument doc, PieceEntity piece, Vec2 p)
    {
        var best = (Point: p, Distance: double.MaxValue);
        foreach (var poly in doc.PieceEdgePolylines(piece))
        {
            var (_, at, dist) = Polyline.Closest(poly, p);
            if (dist < best.Distance) best = (at, dist);
        }
        if (best.Distance > OnEdgeMm) throw new ArgumentException("Las dos puntas tienen que estar en el borde de la pieza.");
        var vertices = piece.Edges.SelectMany(e => doc.LineOf(e.LineId).PointIds).Select(id => doc.PointOf(id).Position)
            .Where(v => v.DistanceTo(best.Point) <= SnapMm).ToList();
        return vertices.Count > 0 ? vertices.MinBy(v => v.DistanceTo(best.Point)) : best.Point;
    }

    /// <summary>Parte la línea del contorno que pasa por <paramref name="p"/> (nada si ya hay un punto ahí).</summary>
    internal static ICommand SplitAt(PatternDocument d, int pieceId, Vec2 p)
    {
        var piece = d.PieceOf(pieceId);
        var lineId = piece.Edges.Select(e => e.LineId).MinBy(id => Polyline.Closest(d.LinePolyline(d.LineOf(id)), p).Distance);
        var line = d.LineOf(lineId);
        if (line.PointIds.FirstOrDefault(id => d.PointOf(id).Position.DistanceTo(p) <= SnapMm) is var existing and not 0)
            return existing == line.StartPointId || existing == line.EndPointId
                ? new ApplyEditCommand("", _ => new EditBatch())
                : LineEdits.SplitAtPoint(d, lineId, existing);
        return LineEdits.Split(d, lineId, true, Polyline.Closest(d.LinePolyline(line), p).Along);
    }

    /// <summary>Tramos del contorno en el sentido de la pieza, con su punto de salida y de llegada.</summary>
    internal static (PieceEdge Edge, int From, int To)[] Directed(PatternDocument d, PieceEntity piece) =>
        piece.Edges.Select(e =>
        {
            var l = d.LineOf(e.LineId);
            return (e, e.Reversed ? l.EndPointId : l.StartPointId, e.Reversed ? l.StartPointId : l.EndPointId);
        }).ToArray();

    /// <summary>
    /// Movimiento rígido que abre <paramref name="aStart"/> en p1 y <paramref name="aEnd"/> en p2 hacia el lado de
    /// <paramref name="toward"/>, y su mitad: iguales, una traslación; distintas, un giro.
    /// </summary>
    internal static (Affine2 Full, Affine2 Half) Separation(Vec2 p1, Vec2 p2, double aStart, double aEnd, Vec2 toward)
    {
        var axis = p2 - p1;
        var u = axis * (1 / axis.Length);
        var normal = new Vec2(-u.Y, u.X);
        var side = toward - p1;
        if (side.X * normal.X + side.Y * normal.Y < 0) normal = normal * -1;
        if (Math.Abs(aStart - aEnd) < 1e-9) return (Affine2.Translation(normal * aStart), Affine2.Translation(normal * (aStart / 2)));
        var (far, aFar, near, aNear) = aStart > aEnd ? (p1, aStart, p2, aEnd) : (p2, aEnd, p1, aStart);
        var toNear = (near - far) * (1 / axis.Length);
        var pivot = near + toNear * (axis.Length * aNear / (aFar - aNear));
        var radius = pivot.DistanceTo(far);
        if (aFar >= 2 * radius) throw new ArgumentException("La apertura es demasiado grande para esa línea.");
        var angle = 2 * Math.Asin(aFar / (2 * radius));
        var move = Affine2.Rotation(pivot, angle);
        var shift = move.Apply(far) - far;
        if (shift.X * normal.X + shift.Y * normal.Y < 0) angle = -angle;
        return (Affine2.Rotation(pivot, angle), Affine2.Rotation(pivot, angle / 2));
    }

    private static EditBatch Separate(PatternDocument d, int pieceId, Vec2 p1, Vec2 p2, double aStart, double aEnd, Action<OpenResult>? done, bool moveOther, Vec2? hold)
    {
        var piece = d.PieceOf(pieceId);
        var directed = Directed(d, piece);
        var n = directed.Length;
        int IndexAt(Vec2 p) => Array.FindIndex(directed, x => d.PointOf(x.From).Position.DistanceTo(p) <= SnapMm);
        var ia = IndexAt(p1);
        var ib = IndexAt(p2);
        if (ia < 0 || ib < 0 || ia == ib) throw new ArgumentException("La línea tiene que cruzar la pieza de lado a lado una sola vez.");
        var (aId, bId) = (directed[ia].From, directed[ib].From);

        List<int> Run(int from, int to)
        {
            var list = new List<int>();
            for (var i = from; i != to; i = (i + 1) % n) list.Add(i);
            return list;
        }
        var chain1 = Run(ia, ib); // de p1 a p2
        var chain2 = Run(ib, ia); // de p2 a p1
        var polys = d.PieceEdgePolylines(piece);
        IReadOnlyList<Vec2> Outline(List<int> chain) => [.. chain.SelectMany(i => polys[i])];
        double Length(List<int> chain) => chain.Sum(i => Polyline.Length(polys[i]));
        var center = (piece.GrainStart + piece.GrainEnd) * 0.5;
        var in1 = Polygon.Contains(Outline(chain1), center);
        var in2 = Polygon.Contains(Outline(chain2), center);
        var moveFirst = in1 == in2 ? Length(chain1) <= Length(chain2) : in2;
        if (hold is { } still && Math.Abs((p2 - p1).Normalized().Cross(still - p1)) > 1e-6)
        {
            double SideOf(Vec2 p) => (p2 - p1).Cross(p - p1);
            moveFirst = SideOf(still) * SideOf(Polygon.Centroid(Outline(chain1))) < 0;
        }
        if (moveOther) moveFirst = !moveFirst;
        var moving = moveFirst ? chain1 : chain2;
        var movingOutline = Outline(moving);
        var movingLines = moving.Select(i => directed[i].Edge.LineId).ToHashSet();
        if (d.Pieces.Any(p => p.Id != pieceId && movingLines.Any(l => p.UsesLine(l) || p.UsesInternal(l))))
            throw new ArgumentException("Esa parte de la pieza comparte borde con otra pieza: sepáralas antes de abrir.");

        var move = Separation(p1, p2, aStart, aEnd, Polygon.Centroid(movingOutline)).Full;

        var batch = new EditBatch();
        // Donde no se abre está la bisagra; si se abre por las dos puntas, la media.
        var (gradeA, gradeB) = (d.PointOf(aId).Grade, d.PointOf(bId).Grade);
        var hinge = aEnd <= 0 ? gradeB : aStart <= 0 ? gradeA : LineParts.AverageGrade(gradeA, gradeB);
        IReadOnlyList<Vec2>? Turn(IReadOnlyList<Vec2>? g) => LineParts.TurnGrade(g, move, hinge);
        int Copy(int id)
        {
            var p = d.PointOf(id);
            var copy = batch.NewId(d);
            batch.AddedPoints.Add((copy, move.Apply(p.Position), Turn(p.Grade)));
            return copy;
        }
        var aMoved = aStart > 0 ? Copy(aId) : aId;
        var bMoved = aEnd > 0 ? Copy(bId) : bId;
        foreach (var lineId in movingLines)
        {
            var l = d.LineOf(lineId);
            var ids = l.PointIds.Select(q => q == aId ? aMoved : q == bId ? bMoved : q).ToArray();
            if (!ids.SequenceEqual(l.PointIds)) batch.ReplacedLines.Add(l.WithPoints(ids, l.Corners));
        }
        var movedPoints = new HashSet<int>();
        void Move(int id)
        {
            if (id == aId || id == bId || !movedPoints.Add(id)) return;
            var p = d.PointOf(id);
            batch.MovedPoints[id] = move.Apply(p.Position);
            if (p.Grade is not null || hinge is not null) batch.Regraded[id] = Turn(p.Grade);
            batch.Turned[id] = (id, move.Linear);
        }
        foreach (var lineId in movingLines)
            foreach (var id in d.LineOf(lineId).PointIds) Move(id);
        // Líneas internas, hilo, taladros y textos que caen en la parte que se mueve, se mueven con ella.
        foreach (var internalLine in piece.Internals)
        {
            var l = d.LineOf(internalLine.LineId);
            if (l.PointIds.All(id => Polygon.Contains(movingOutline, d.PointOf(id).Position) || movedPoints.Contains(id)))
                foreach (var id in l.PointIds) Move(id);
        }
        // El hilo se queda: se mueve siempre la parte que no lo lleva.
        var drills = piece.Drills.Select(x => Polygon.Contains(movingOutline, x.Position) ? x with { Position = move.Apply(x.Position) } : x).ToArray();
        var (_, movedNotes) = piece.MarksMoved(move.Apply, move.Linear);
        var notes = piece.Annotations.Select((x, i) => Polygon.Contains(movingOutline, x.Position) ? movedNotes[i] : x).ToArray();

        // Contorno nuevo: la parte fija, un puente, la parte movida y el otro puente.
        var bridges = new List<int>();
        var edges = new List<(PieceEdge Edge, double Seam)>();
        void Bridge(int from, int to, double seam)
        {
            if (from == to) return;
            var line = new LineEntity(batch.NewId(d), [from, to], LineKind.Straight, null);
            batch.AddedLines.Add(line);
            bridges.Add(line.Id);
            edges.Add((new PieceEdge(line.Id, false), seam));
        }
        var fixedChain = moveFirst ? chain2 : chain1;
        foreach (var i in fixedChain) edges.Add((directed[i].Edge, piece.SeamMm[i]));
        var seamAtEnd = piece.SeamMm[fixedChain[^1]];
        var seamAtStart = piece.SeamMm[fixedChain[0]];
        if (moveFirst)
        {
            Bridge(aId, aMoved, seamAtEnd);
            foreach (var i in moving) edges.Add((directed[i].Edge, piece.SeamMm[i]));
            Bridge(bMoved, bId, seamAtStart);
        }
        else
        {
            Bridge(bId, bMoved, seamAtEnd);
            foreach (var i in moving) edges.Add((directed[i].Edge, piece.SeamMm[i]));
            Bridge(aMoved, aId, seamAtStart);
        }
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges.Select(x => x.Edge).ToArray(), edges.Select(x => x.Seam).ToArray(),
            piece.Notches, piece.GrainStart, piece.GrainEnd, piece.Internals, drills, notes, piece.Darts, piece.Pleats, piece.Gathers));
        done?.Invoke(new OpenResult(aId, bId, aMoved, bMoved, bridges));
        return batch;
    }
}
