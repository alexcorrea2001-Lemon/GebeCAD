using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Operaciones sobre piezas: crear trazo (normal o en lomo), desdoblar, espejo, cortar y unir.</summary>
public static partial class PieceEdits
{
    /// <summary>
    /// Crea una pieza con las líneas del contorno (en cualquier orden) y, si se dan, líneas internas.
    /// Con <paramref name="foldLineId"/> la pieza sale entera, reflejada sobre esa recta del contorno,
    /// que queda como línea interna de lomo.
    /// </summary>
    public static ICommand CreateTrace(PatternDocument doc, IReadOnlyList<int> contourLineIds, IReadOnlyList<int> internalLineIds,
        int? foldLineId, double seamMm, string? name = null)
    {
        if (foldLineId is int f)
        {
            if (!contourLineIds.Contains(f)) throw new ArgumentException("El lomo tiene que ser una de las líneas del contorno.");
            if (doc.LineOf(f).PointIds.Count != 2) throw new ArgumentException("El lomo tiene que ser una recta.");
        }
        foreach (var id in internalLineIds) doc.LineOf(id);
        if (internalLineIds.Any(contourLineIds.Contains)) throw new ArgumentException("Una línea no puede ser a la vez del contorno e interna.");
        if (internalLineIds.Distinct().Count() != internalLineIds.Count) throw new ArgumentException("Has elegido una línea interna dos veces.");

        var create = new CreatePieceCommand(contourLineIds, name, seamMm);
        var steps = new List<Func<PatternDocument, ICommand>> { _ => create };
        if (internalLineIds.Count > 0)
        {
            var internals = internalLineIds.Select(id => new InternalLine(id, false)).ToArray();
            steps.Add(d => new ApplyEditCommand("Líneas internas", dd =>
            {
                var b = new EditBatch();
                b.ReplacedPieces.Add(dd.PieceOf(create.CreatedId).WithInternals(internals));
                return b;
            }));
        }
        if (foldLineId is int fold) steps.Add(d => Unfold(d, create.CreatedId, fold));
        return new SequenceCommand("Crear trazo", steps.ToArray());
    }

    /// <summary>Completa la pieza reflejándola sobre un tramo recto de su contorno, que pasa a ser línea de lomo.</summary>
    public static ApplyEditCommand Unfold(PatternDocument doc, int pieceId, int foldLineId)
    {
        var piece = doc.PieceOf(pieceId);
        var k = piece.EdgeIndexOf(foldLineId);
        if (k < 0) throw new ArgumentException("El lomo tiene que ser un tramo del contorno de la pieza.");
        if (doc.LineOf(foldLineId).PointIds.Count != 2) throw new ArgumentException("El lomo tiene que ser un tramo recto.");
        if (piece.Edges.Count < 2) throw new ArgumentException("La pieza no tiene nada que desdoblar.");
        return new ApplyEditCommand("Desdoblar", d =>
        {
            var p = d.PieceOf(pieceId);
            var foldIndex = p.EdgeIndexOf(foldLineId);
            var axis = d.LineVertices(d.LineOf(foldLineId));
            var batch = new EditBatch();
            var mirror = new Mirrorer(d, batch, axis[0], axis[1]);
            var n = p.Edges.Count;
            // Tramos del contorno que caen sobre el lomo (p. ej. un bajo ya partido por otro desdoblado):
            // forman parte del lomo, seguidos al tramo elegido.
            bool OnAxis(int edge) => d.LineVertices(d.LineOf(p.Edges[edge].LineId)).All(v => Distance(v, axis[0], axis[1]) <= LineEdits.SameSpotMm);
            var first = foldIndex;
            var last = foldIndex;
            while ((last + 1) % n != first && OnAxis((last + 1) % n)) last = (last + 1) % n;
            while ((first - 1 + n) % n != last && OnAxis((first - 1 + n) % n)) first = (first - 1 + n) % n;
            var runLength = (last - first + n) % n + 1;
            if (runLength >= n) throw new ArgumentException("La pieza no tiene nada que desdoblar.");
            var run = Enumerable.Range(0, runLength).Select(k => (first + k) % n).ToHashSet();
            var order = Enumerable.Range(1, n - runLength).Select(i => (last + i) % n).ToArray();
            if (order.Any(OnAxis)) throw new ArgumentException("El contorno toca el lomo en otro sitio; no se puede desdoblar por ahí.");
            var runLines = run.Select(i => p.Edges[i].LineId).ToHashSet();
            var edges = new List<PieceEdge>();
            var seams = new List<double>();
            foreach (var i in order)
            {
                edges.Add(p.Edges[i]);
                seams.Add(p.SeamMm[i]);
            }
            foreach (var i in order.Reverse())
            {
                edges.Add(new PieceEdge(mirror.Line(p.Edges[i].LineId), !p.Edges[i].Reversed));
                seams.Add(p.SeamMm[i]);
            }
            var notches = p.Notches.Concat(p.Notches.Where(nt => !runLines.Contains(nt.LineId))
                .Select(nt => nt with { LineId = mirror.Line(nt.LineId), AngleDeg = -nt.AngleDeg, CrossLineId = 0 })).ToList();
            notches.RemoveAll(nt => runLines.Contains(nt.LineId));
            var internals = p.Internals.ToList();
            foreach (var i in p.Internals)
                if (mirror.Line(i.LineId) is var m && m != i.LineId) internals.Add(i with { LineId = m });
            foreach (var id in runLines) internals.Add(new InternalLine(id, true));
            // Los taladros salen también en la mitad nueva; los textos se quedan donde estaban.
            var drills = p.Drills.Concat(p.MarksMoved(mirror.Reflect, v => mirror.Reflect(v) - mirror.Reflect(Vec2.Zero)).Drills).ToArray();
            // Las pinzas salen también en la mitad nueva. Se recorre al revés: la pata que llega al ápice es la
            // reflejada de la B, y el planchado se refleja con ella (sigue hacia la misma pata física).
            var darts = p.Darts.Concat(p.Darts.Select(dt => new Dart(mirror.Point(dt.ApexPointId), mirror.Line(dt.LegBLineId), mirror.Line(dt.LegALineId),
                dt.Press == DartPress.TowardA ? DartPress.TowardB : DartPress.TowardA))).ToArray();
            // Pliegues y fruncidos también salen en la mitad nueva (el fruncido se recorre al revés: sus extremos se cambian).
            var pleats = p.Pleats.Concat(p.Pleats.Select(pl => pl with { LineIds = pl.LineIds.Select(mirror.Line).ToArray() })).ToArray();
            var gathers = p.Gathers.Concat(p.Gathers.Select(g => g with
            {
                StartPointId = mirror.Point(g.EndPointId),
                EndPointId = mirror.Point(g.StartPointId),
                BastingLineIds = g.BastingLineIds.Select(mirror.Line).ToArray(),
            })).ToArray();
            batch.ReplacedPieces.Add(new PieceEntity(p.Id, p.Name, edges, seams, notches, p.GrainStart, p.GrainEnd, internals, drills, p.Annotations, darts, pleats, gathers,
                p.Style.Merged(p.Style.Mapped(mirror.Point, mirror.Line) is var half ? half with { Corners = half.Corners.Where(c => p.Style.Corners.All(x => x.PointId != c.PointId)).ToArray(), Tapers = half.Tapers.Where(t => p.Style.TaperOf(t.LineId) is null).ToArray() } : half)));
            return batch;
        });
    }

    /// <summary>Copia la pieza reflejada respecto a una recta (izquierda / derecha), con costuras, piquetes, internas e hilo.</summary>
    public static ApplyEditCommand Mirror(PatternDocument doc, int pieceId, int axisLineId)
    {
        doc.PieceOf(pieceId);
        if (doc.LineOf(axisLineId).PointIds.Count != 2) throw new ArgumentException("El eje del espejo tiene que ser una recta.");
        return new ApplyEditCommand("Pieza espejo", d =>
        {
            var p = d.PieceOf(pieceId);
            var axis = d.LineVertices(d.LineOf(axisLineId));
            var batch = new EditBatch();
            var mirror = new Mirrorer(d, batch, axis[0], axis[1]);
            var edges = p.Edges.Select(e => e with { LineId = mirror.Line(e.LineId) }).ToArray();
            var notches = p.Notches.Select(nt => nt with { LineId = mirror.Line(nt.LineId), CrossLineId = 0 }).ToArray();
            var internals = p.Internals.Select(i => i with { LineId = mirror.Line(i.LineId) }).ToArray();
            var name = p.Name + " espejo";
            if (name.Length > PieceEntity.MaxNameLength) name = p.Name;
            var (drills, notes) = p.MarksMoved(mirror.Reflect, v => mirror.Reflect(v) - mirror.Reflect(Vec2.Zero));
            batch.AddedPieces.Add(new PieceEntity(batch.NewId(d), name, edges, p.SeamMm, notches,
                mirror.Reflect(p.GrainStart), mirror.Reflect(p.GrainEnd), internals, drills, notes,
                p.Darts.Select(dt => dt with { ApexPointId = mirror.Point(dt.ApexPointId), LegALineId = mirror.Line(dt.LegALineId), LegBLineId = mirror.Line(dt.LegBLineId) }).ToArray(),
                p.Pleats.Select(pl => pl with { LineIds = pl.LineIds.Select(mirror.Line).ToArray() }).ToArray(),
                p.Gathers.Select(g => g with
                {
                    StartPointId = mirror.Point(g.StartPointId),
                    EndPointId = mirror.Point(g.EndPointId),
                    BastingLineIds = g.BastingLineIds.Select(mirror.Line).ToArray(),
                }).ToArray(), p.Style.Mapped(mirror.Point, mirror.Line)));
            return batch;
        });
    }

    private static double Distance(Vec2 p, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        var rel = p - a;
        return Math.Abs(ab.X * rel.Y - ab.Y * rel.X) / ab.Length;
    }

    /// <summary>Refleja líneas respecto a una recta, creando cada punto reflejado una sola vez.</summary>
    internal sealed class Mirrorer(PatternDocument doc, EditBatch batch, Vec2 a, Vec2 b)
    {
        private readonly Dictionary<int, int> points = [];
        private readonly Dictionary<int, int> lines = [];
        private readonly Vec2 u = (b - a) * (1 / b.DistanceTo(a));

        public Vec2 Reflect(Vec2 p)
        {
            var rel = p - a;
            var foot = a + u * (rel.X * u.X + rel.Y * u.Y);
            return foot * 2 - p;
        }

        /// <summary>Un vector (incremento de escalado) reflejado: sin traslación.</summary>
        private Vec2 ReflectVector(Vec2 v) => u * (2 * (v.X * u.X + v.Y * u.Y)) - v;

        public int Point(int id)
        {
            if (points.TryGetValue(id, out var known)) return known;
            var p = doc.PointOf(id);
            var r = Reflect(p.Position);
            if (r.DistanceTo(p.Position) <= LineEdits.SameSpotMm) return points[id] = id;
            var newId = batch.NewId(doc);
            batch.AddedPoints.Add((newId, r, p.Grade?.Select(ReflectVector).ToArray()));
            batch.Turned[newId] = (p.Id, ReflectVector);
            return points[id] = newId;
        }

        /// <summary>Id de la línea reflejada (la misma si la línea está entera sobre el eje).</summary>
        public int Line(int id)
        {
            if (lines.TryGetValue(id, out var known)) return known;
            var line = doc.LineOf(id);
            var ids = line.PointIds.Select(Point).ToArray();
            if (ids.SequenceEqual(line.PointIds)) return lines[id] = id;
            var newId = batch.NewId(doc);
            batch.AddedLines.Add(new LineEntity(newId, ids, line.Kind, line.Corners, line.Name, line.Label));
            return lines[id] = newId;
        }
    }
}
