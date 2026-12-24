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
    /// que queda como línea interna de lomo; con <paramref name="mirrored"/> (0.49) queda como pieza simétrica, de la que se trabaja media.
    /// </summary>
    public static ICommand CreateTrace(PatternDocument doc, IReadOnlyList<int> contourLineIds, IReadOnlyList<int> internalLineIds,
        int? foldLineId, double seamMm, string? name = null, bool mirrored = false)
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
        if (foldLineId is int fold) steps.Add(d => mirrored ? MakeMirrored(d, create.CreatedId, fold, MirrorNotches.None) : Unfold(d, create.CreatedId, fold));
        return new SequenceCommand("Crear trazo", steps.ToArray());
    }

    /// <summary>Completa la pieza reflejándola sobre un tramo recto de su contorno, que pasa a ser línea de lomo.</summary>
    public static ApplyEditCommand Unfold(PatternDocument doc, int pieceId, int foldLineId)
    {
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(foldLineId)) throw new ArgumentException("El lomo tiene que ser un tramo del contorno de la pieza.");
        var ends = doc.LineVertices(doc.LineOf(foldLineId));
        if (!doc.RunsAlong(foldLineId, ends[0], ends[^1])) throw new ArgumentException("El lomo tiene que ser un tramo recto.");
        if (piece.Edges.Count < 2) throw new ArgumentException("La pieza no tiene nada que desdoblar.");
        return new ApplyEditCommand("Desdoblar", d =>
        {
            var batch = new EditBatch();
            Unfold(d, batch, d.PieceOf(pieceId), foldLineId, null, graded: true);
            return batch;
        });
    }

    /// <summary>La pieza entera, en <paramref name="batch"/>. <paramref name="ids"/>: qué número lleva cada punto («p») y línea («l») de la otra mitad.</summary>
    internal static void Unfold(PatternDocument d, EditBatch batch, PieceEntity p, int foldLineId, Func<char, int, int>? ids, bool graded)
    {
        var ends = d.LineVertices(d.LineOf(foldLineId));
        var (a, b) = (ends[0], ends[^1]);
        var mirror = new Mirrorer(d, batch, a, b, ids, graded ? d.LineOf(foldLineId) : null);
        var n = p.Edges.Count;
        // Tramos del contorno que caen sobre el lomo (p. ej. un bajo ya partido por otro desdoblado): forman parte del lomo, seguidos al tramo elegido.
        var run = d.RunOf(p, p.EdgeIndexOf(foldLineId), a, b);
        if (run.Count >= n) throw new ArgumentException("La pieza no tiene nada que desdoblar.");
        var order = Enumerable.Range(1, n - run.Count).Select(i => (run[^1] + i) % n).ToArray();
        if (order.Any(i => d.RunsAlong(p.Edges[i].LineId, a, b))) throw new ArgumentException("El contorno toca el lomo en otro sitio; no se puede desdoblar por ahí.");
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
        bool OnFold(Vec2 v) => mirror.Reflect(v).DistanceTo(v) <= LineEdits.SameSpotMm;
        // Lo que está justo en el lomo sale una vez, no dos.
        bool NotchOnFold(Notch nt) => d.LinePolyline(d.LineOf(nt.LineId)) is var poly && OnFold(Polyline.AtDistance(poly, Math.Clamp(d.NotchPosition(nt), 0, Polyline.Length(poly))).Point);
        var notches = p.Notches.Where(nt => !runLines.Contains(nt.LineId)).ToList();
        notches.AddRange(notches.Where(nt => !NotchOnFold(nt)).Select(nt => nt with { LineId = mirror.Line(nt.LineId), AngleDeg = -nt.AngleDeg, CrossLineId = 0 }).ToArray());
        // Un piquete puesto en la punta del propio lomo pasa a la esquina del tramo de al lado.
        foreach (var nt in p.Notches.Where(nt => nt.Bisector && runLines.Contains(nt.LineId)))
            if (AtNextEdge(d, p, nt, order) is { } moved) notches.Add(moved);
        var internals = p.Internals.ToList();
        foreach (var i in p.Internals.Where(i => !p.Style.OneSide.Contains(i.LineId)))
            if (mirror.Line(i.LineId) is var m && m != i.LineId) internals.Add(i with { LineId = m });
        foreach (var i in run) internals.Add(new InternalLine(p.Edges[i].LineId, true));
        // Los taladros salen también en la mitad nueva; los textos se quedan donde estaban.
        var turned = p.MarksMoved(mirror.Reflect, v => mirror.Reflect(v) - mirror.Reflect(Vec2.Zero)).Drills;
        var drills = p.Drills.Concat(turned.Where((_, i) => !p.Drills[i].OneSide && !OnFold(p.Drills[i].Position))).Select(d => d with { OneSide = false }).ToArray();
        // Las pinzas salen también en la mitad nueva. Se recorre al revés: la pata que llega al ápice es la
        // reflejada de la B, y el planchado se refleja con ella (sigue hacia la misma pata física).
        var darts = p.Darts.Concat(p.Darts.Select(dt => new Dart(mirror.Point(dt.ApexPointId), mirror.Line(dt.LegBLineId), mirror.Line(dt.LegALineId),
            dt.Press == DartPress.TowardA ? DartPress.TowardB : DartPress.TowardA))).ToArray();
        // Pliegues y fruncidos también salen en la mitad nueva (el fruncido se recorre al revés: sus extremos se cambian).
        var pleats = p.Pleats.Concat(p.Pleats.Where(pl => !pl.LineIds.Any(p.Style.OneSide.Contains)).Select(pl => pl with { LineIds = pl.LineIds.Select(mirror.Line).ToArray() })).ToArray();
        var gathers = p.Gathers.Concat(p.Gathers.Select(g => g with
        {
            StartPointId = mirror.Point(g.EndPointId),
            EndPointId = mirror.Point(g.StartPointId),
            BastingLineIds = g.BastingLineIds.Select(mirror.Line).ToArray(),
        })).ToArray();
        var own = p.Style with { MirrorLineId = 0, OneSide = [] };
        var half = own.Mapped(mirror.Point, mirror.Line) with { LineTexts = [] }; // los textos se quedan donde estaban
        batch.ReplacedPieces.Add(new PieceEntity(p.Id, p.Name, edges, seams, notches, p.GrainStart, p.GrainEnd, internals, drills, p.Annotations, darts, pleats, gathers,
            own.Merged(half with { Corners = half.Corners.Where(c => own.Corners.All(x => x.PointId != c.PointId)).ToArray(), Tapers = half.Tapers.Where(t => own.TaperOf(t.LineId) is null).ToArray() })));
    }

    private static Notch? AtNextEdge(PatternDocument d, PieceEntity p, Notch notch, int[] order)
    {
        var line = d.LineOf(notch.LineId);
        var point = notch.AlongMm < d.LineLength(line) / 2 ? line.StartPointId : line.EndPointId;
        foreach (var i in new[] { order[0], order[^1] })
        {
            var next = d.LineOf(p.Edges[i].LineId);
            if (next.StartPointId == point) return notch with { LineId = next.Id, AlongMm = 0 };
            if (next.EndPointId == point) return notch with { LineId = next.Id, AlongMm = d.LineLength(next) };
        }
        return null;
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
    /// <remarks>
    /// <paramref name="ids"/>: qué número lleva lo reflejado (si no, uno nuevo del documento). <paramref name="axisLine"/> (0.49): la línea del eje. Si se
    /// mueve al cambiar de talla, cada punto se refleja en el eje de cada talla; si no, bastaba con reflejar su regla.
    /// </remarks>
    internal sealed class Mirrorer(PatternDocument doc, EditBatch batch, Vec2 a, Vec2 b, Func<char, int, int>? ids = null, LineEntity? axisLine = null)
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

        private (Vec2 A, Vec2 B)[]? axes;

        private (Vec2 A, Vec2 B)[] Axes => axes ??= axisLine is null || doc.Sizes.StepCount == 0 ? []
            : [.. Enumerable.Range(0, doc.Sizes.Count).Select(k => (doc.GradedPosition(doc.PointOf(axisLine.StartPointId), k), doc.GradedPosition(doc.PointOf(axisLine.EndPointId), k)))];

        private IReadOnlyList<Vec2>? GradeOf(PointEntity p, Vec2 reflected)
        {
            // Lo normal: el lomo no se mueve de su recta en ninguna talla.
            if (Axes.All(x => Math.Abs(u.Cross(x.A - a)) < 1e-9 && Math.Abs(u.Cross(x.B - a)) < 1e-9)) return p.Grade?.Select(ReflectVector).ToArray();
            Vec2 At(int k)
            {
                var (from, to) = Axes[k];
                var v = (to - from).Normalized();
                var at = doc.GradedPosition(p, k);
                return (from + v * v.Dot(at - from)) * 2 - at;
            }
            return Grading.FromTotals([.. Enumerable.Range(0, doc.Sizes.Count).Select(k => At(k) - reflected)], doc.Sizes);
        }

        public int Point(int id)
        {
            if (points.TryGetValue(id, out var known)) return known;
            var p = doc.PointOf(id);
            var r = Reflect(p.Position);
            if (r.DistanceTo(p.Position) <= LineEdits.SameSpotMm) return points[id] = id;
            var newId = ids?.Invoke('p', id) ?? batch.NewId(doc);
            batch.AddedPoints.Add((newId, r, ids is not null ? null : GradeOf(p, r)));
            batch.Turned[newId] = (p.Id, ReflectVector);
            return points[id] = newId;
        }

        /// <summary>Id de la línea reflejada (la misma si la línea está entera sobre el eje).</summary>
        public int Line(int id)
        {
            if (lines.TryGetValue(id, out var known)) return known;
            var line = doc.LineOf(id);
            var points = line.PointIds.Select(Point).ToArray();
            if (points.SequenceEqual(line.PointIds)) return lines[id] = id;
            var newId = ids?.Invoke('l', id) ?? batch.NewId(doc);
            batch.AddedLines.Add(new LineEntity(newId, points, line.Kind, line.Corners, line.Name, line.Label));
            return lines[id] = newId;
        }
    }
}
