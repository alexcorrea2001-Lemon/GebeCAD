using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

public static partial class Fullness
{
    /// <summary>
    /// Holgura de una línea del contorno hasta otra de dentro (0.54): la del contorno crece desde el lado quieto, y lo que se añade se va perdiendo hasta la de
    /// dentro. De ella para allá no cambia nada: por eso el lado que se mueve se parte donde la cruza.
    /// </summary>
    private static ICommand ToInner(PatternDocument doc, int pieceId, int lineId, int innerId, int holdLineId, double amountMm, Vec2? fromPoint, Vec2? toPoint)
    {
        var way = Inner.Of(doc, pieceId, lineId, innerId, holdLineId, amountMm, fromPoint, toPoint);
        var cut = way.CutAt;
        return new SequenceCommand("Holgura en línea",
            d => cut is { } c ? LineEdits.Split(d, c.LineId, true, c.Along) : Nothing(),
            d => new ApplyEditCommand("Holgura en línea", dd => InnerBatch(dd, Inner.Of(dd, pieceId, lineId, innerId, holdLineId, amountMm, fromPoint, toPoint))));
    }

    /// <summary>La zona que cambia: entre la línea del contorno y la de dentro, del lado quieto al que se mueve.</summary>
    private sealed record Inner(PieceEntity Piece, int LineId, IReadOnlyList<Vec2> Line, IReadOnlyList<Vec2> Toward, double LineFrom, double TowardFrom, double Amount, int[] Moving, (int LineId, double Along)? CutAt)
    {
        private const double Near = 0.05;

        private double LineRange => Polyline.Length(Line) - LineFrom;

        private double TowardRange => Polyline.Length(Toward) - TowardFrom;

        private (Vec2 A, Vec2 B) Fan(double u) => (Polyline.AtDistance(Line, LineFrom + LineRange * u).Point, Polyline.AtDistance(Toward, TowardFrom + TowardRange * u).Point);

        public Vec2 Apply(Vec2 p)
        {
            var u = Across(p);
            if (u <= 0) return p;
            var (a, b) = Fan(u);
            var arm = a - b;
            var depth = Math.Clamp((p - b).Dot(arm) / arm.Dot(arm), 0, 1);
            return p + (a - Fan(0).A) * (Amount / LineRange * depth);
        }

        /// <summary>La línea que cambia: crece entera, sin perder su forma.</summary>
        public Vec2 ApplyOnLine(Vec2 p)
        {
            var from = Fan(0).A;
            return Polyline.Closest(Line, p).Along <= LineFrom ? p : p + (p - from) * (Amount / LineRange);
        }

        /// <summary>En qué parte de la zona está un punto: 0 en el lado quieto, 1 en el que se mueve.</summary>
        private double Across(Vec2 p)
        {
            double Side(double u)
            {
                var (a, b) = Fan(u);
                var forward = Polyline.AtDistance(Line, LineFrom + LineRange * u).Tangent;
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

        public static Inner Of(PatternDocument d, int pieceId, int lineId, int innerId, int holdLineId, double amount, Vec2? fromPoint, Vec2? toPoint)
        {
            var piece = d.PieceOf(pieceId);
            var polys = d.PieceEdgePolylines(piece);
            var (n, iLine, iHold) = (piece.Edges.Count, piece.EdgeIndexOf(lineId), piece.EdgeIndexOf(holdLineId));
            var toward = ToBorder(d.PieceSewLine(piece), d.LinePolyline(d.LineOf(innerId)));
            var ends = new[] { toward[0], toward[^1] };

            // Los lados que van de la línea a la de dentro, por delante y por detrás.
            (int[] Edges, Vec2 End) Walk(int step)
            {
                var edges = new List<int>();
                for (var k = 1; k < n; k++)
                {
                    var i = ((iLine + step * k) % n + n) % n;
                    edges.Add(i);
                    foreach (var e in ends)
                        if (Polyline.Closest(polys[i], e).Distance < Near) return ([.. edges], e);
                }
                throw new ArgumentException("La línea de dentro tiene que ir de un lado a otro de la pieza.");
            }
            if (ends.Any(e => Polyline.Closest(polys[iLine], e).Distance < Near)) throw new ArgumentException("La línea de dentro toca la que cambia: elige otra.");
            var (after, before) = (Walk(1), Walk(-1));
            if (after.End.DistanceTo(before.End) < Near) throw new ArgumentException("La línea de dentro tiene que ir de un lado a otro de la pieza.");
            var holdAfter = after.Edges.Contains(iHold);
            if (holdAfter == before.Edges.Contains(iHold)) throw new ArgumentException("El que no se mueve tiene que ser uno de los dos lados que van de la línea a la de dentro.");
            var moving = holdAfter ? before : after;

            IReadOnlyList<Vec2> line = holdAfter ? [.. polys[iLine].Reverse()] : polys[iLine];
            if (toward[^1].DistanceTo(moving.End) > toward[0].DistanceTo(moving.End)) toward = [.. toward.Reverse()];
            var (lineFrom, towardFrom) = (0.0, 0.0);
            if (fromPoint is { } fp)
            {
                lineFrom = Polyline.Closest(line, fp).Along;
                towardFrom = toPoint is { } tp ? Polyline.Closest(toward, tp).Along : Polyline.Length(toward) * lineFrom / Polyline.Length(line);
            }
            var range = Polyline.Length(line) - lineFrom;
            if (range < 1) throw new ArgumentException("Desde ese punto no queda línea que cambiar.");
            if (amount < -0.9 * range) throw new ArgumentException("No se puede quitar tanto: la línea se quedaría sin largo.");

            // Dónde se parte el último lado, si la de dentro no llega justo a una punta.
            var last = d.LineOf(piece.Edges[moving.Edges[^1]].LineId);
            var hit = Polyline.Closest(d.LinePolyline(last), moving.End).Along;
            (int, double)? cut = hit > Near && hit < d.LineLength(last) - Near ? (last.Id, hit) : null;
            return new Inner(piece, lineId, line, toward, lineFrom, towardFrom, amount, moving.Edges, cut);
        }

        /// <summary>La línea de dentro, alargada en recta por cada punta hasta el borde de la pieza.</summary>
        private static IReadOnlyList<Vec2> ToBorder(IReadOnlyList<Vec2> sew, IReadOnlyList<Vec2> inner)
        {
            Vec2[] ring = [.. sew, sew[0]];
            var list = inner.ToList();
            for (var side = 0; side < 2; side++)
            {
                list.Reverse();
                var (end, u) = (list[^1], (list[^1] - list[^2]).Normalized());
                if (Polyline.Closest(ring, end) is { Distance: < 0.5 } touch)
                {
                    list[^1] = touch.Point;
                    continue;
                }
                if (!Polygon.Contains(sew, end)) throw new ArgumentException("La línea de dentro se sale de la pieza.");
                var hits = Polyline.Intersections([end, end + u * LineRecut.Far], ring);
                if (!hits.Any()) throw new ArgumentException("La línea de dentro tiene que ir de un lado a otro de la pieza.");
                list.Add(hits.MinBy(h => h.DistanceTo(end)));
            }
            return list;
        }
    }

    private static EditBatch InnerBatch(PatternDocument d, Inner zone)
    {
        var piece = zone.Piece;
        var batch = new EditBatch();
        var moved = new HashSet<int>();
        void Move(int id, Func<Vec2, Vec2> to)
        {
            if (!moved.Add(id)) return;
            var at = d.PointOf(id).Position;
            var next = to(at);
            if (!next.NearlyEquals(at, 1e-9)) batch.MovedPoints[id] = next;
        }
        var notches = piece.Notches.ToArray();
        void Reshape(int lineId, Func<Vec2, Vec2> to)
        {
            var l = d.LineOf(lineId);
            foreach (var id in l.PointIds) Move(id, to);
            var old = d.LinePolyline(l);
            var (ids, corners) = LineParts.KeepShape(d, batch, l.PointIds, l.Corners, [.. Dense(old).Select(to)]);
            if (ids.Length > l.PointIds.Count)
                batch.ReplacedLines.Add(new LineEntity(l.Id, ids, ids.Length == 2 ? LineKind.Straight : LineKind.Curve, ids.Length == 2 ? null : corners, l.Name, l.Label));
            var shape = LineGeometry.Sample(ids.Select(x => batch.PositionOf(d, x)).ToArray(), corners);
            for (var k = 0; k < notches.Length; k++)
                if (notches[k].LineId == lineId)
                    notches[k] = notches[k] with { AlongMm = Polyline.Closest(shape, to(Polyline.AtDistance(old, notches[k].AlongMm).Point)).Along };
        }
        Reshape(zone.LineId, zone.ApplyOnLine);
        foreach (var i in zone.Moving) Reshape(piece.Edges[i].LineId, zone.Apply);
        foreach (var e in piece.Edges)
            foreach (var id in d.LineOf(e.LineId).PointIds) moved.Add(id);
        foreach (var inner in piece.Internals)
            if (!d.Pieces.Any(p => p.Id != piece.Id && (p.UsesLine(inner.LineId) || p.UsesInternal(inner.LineId))))
                foreach (var id in d.LineOf(inner.LineId).PointIds) Move(id, zone.Apply);
        var next = piece.MarksMoved(zone.Apply, v => v);
        batch.ReplacedPieces.Add(piece.WithNotches(notches).WithDrills(next.Drills).WithAnnotations(next.Annotations));
        return batch;
    }
}
