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
    /// en el segundo (iguales: en paralelo; distintas: girando; una a 0: con bisagra en ese extremo).
    /// </summary>
    public static SequenceCommand Open(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, double amountStartMm, double amountEndMm,
        Action<OpenResult>? done = null)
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
            d => new ApplyEditCommand("Abrir pieza", dd => Separate(dd, pieceId, p1, p2, amountStartMm, amountEndMm, done)));
    }

    public static SequenceCommand OpenToPoint(PatternDocument doc, int pieceId, Vec2 from, Vec2 pivot, double amountMm,
        Action<OpenResult>? done = null) => throw new NotImplementedException();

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

    private static EditBatch Separate(PatternDocument d, int pieceId, Vec2 p1, Vec2 p2, double aStart, double aEnd, Action<OpenResult>? done)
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
        var moving = moveFirst ? chain1 : chain2;
        var movingOutline = Outline(moving);
        var movingLines = moving.Select(i => directed[i].Edge.LineId).ToHashSet();
        if (d.Pieces.Any(p => p.Id != pieceId && movingLines.Any(l => p.UsesLine(l) || p.UsesInternal(l))))
            throw new ArgumentException("Esa parte de la pieza comparte borde con otra pieza: sepáralas antes de abrir.");

        // Movimiento rígido que abre aStart en p1 y aEnd en p2, hacia el lado de la parte que se mueve.
        var axis = p2 - p1;
        var u = axis * (1 / axis.Length);
        var normal = new Vec2(-u.Y, u.X);
        var side = Polygon.Centroid(movingOutline) - p1;
        if (side.X * normal.X + side.Y * normal.Y < 0) normal = normal * -1;
        Affine2 move;
        if (Math.Abs(aStart - aEnd) < 1e-9)
            move = Affine2.Translation(normal * aStart);
        else
        {
            var (far, aFar, near, aNear) = aStart > aEnd ? (p1, aStart, p2, aEnd) : (p2, aEnd, p1, aStart);
            var toNear = (near - far) * (1 / axis.Length);
            var pivot = near + toNear * (axis.Length * aNear / (aFar - aNear));
            var radius = pivot.DistanceTo(far);
            if (aFar >= 2 * radius) throw new ArgumentException("La apertura es demasiado grande para esa línea.");
            var angle = 2 * Math.Asin(aFar / (2 * radius));
            move = Affine2.Rotation(pivot, angle);
            var shift = move.Apply(far) - far;
            if (shift.X * normal.X + shift.Y * normal.Y < 0) move = Affine2.Rotation(pivot, -angle);
        }

        var batch = new EditBatch();
        IReadOnlyList<Vec2>? Turn(IReadOnlyList<Vec2>? g) => g?.Select(move.Linear).ToArray();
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
            if (p.Grade is not null) batch.Regraded[id] = Turn(p.Grade);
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
            piece.Notches, piece.GrainStart, piece.GrainEnd, piece.Internals, drills, notes, piece.Darts));
        done?.Invoke(new OpenResult(aId, bId, aMoved, bMoved, bridges));
        return batch;
    }
}
