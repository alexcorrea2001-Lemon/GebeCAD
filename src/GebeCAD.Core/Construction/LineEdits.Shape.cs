using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.30: suavizar, aplanar, paralela desigual, empalme y esquina redondeada.</summary>
public static partial class LineEdits
{
    /// <summary>Tramo elegido de la línea, medido desde su inicio (null = hasta el extremo).</summary>
    private static (double From, double To) Range(double length, double? from, double? to)
    {
        var (a, b) = (from ?? 0, to ?? length);
        if (!double.IsFinite(a) || !double.IsFinite(b) || a < -SameSpotMm || b > length + SameSpotMm)
            throw new ArgumentException($"La línea mide {InputParser.FormatCm(length)} cm: ese tramo se sale.");
        if (b - a <= SameSpotMm) throw new ArgumentException("El tramo no tiene largo: separa las dos chinchetas.");
        return (Math.Max(a, 0), Math.Min(b, length));
    }

    /// <summary>
    /// Alisa la línea: cada punto de en medio se acerca a la recta que une a sus vecinos. Los extremos no se mueven. Se puede
    /// repetir; cada vez queda más plana.
    /// </summary>
    public static ApplyEditCommand Smooth(PatternDocument doc, int lineId, double? fromMm, double? toMm)
    {
        doc.LineOf(lineId);
        return new ApplyEditCommand("Suavizar", d =>
        {
            var line = d.LineOf(lineId);
            var v = d.LineVertices(line);
            var alongs = LineGeometry.VertexAlongs(v, line.Corners);
            var (from, to) = Range(alongs[^1], fromMm, toMm);
            var inside = Enumerable.Range(1, Math.Max(v.Count - 2, 0)).Where(i => alongs[i] > from + SameSpotMm && alongs[i] < to - SameSpotMm).ToArray();
            if (inside.Length == 0) throw new ArgumentException("En ese tramo la línea no tiene puntos de en medio que alisar.");
            var batch = new EditBatch();
            var moved = v.ToArray();
            foreach (var i in inside)
            {
                var (a, b) = (v[i - 1], v[i + 1]);
                var (da, db) = (v[i].DistanceTo(a), v[i].DistanceTo(b));
                var chord = a + (b - a) * (da + db > 0 ? da / (da + db) : 0.5);
                moved[i] = (v[i] + chord) * 0.5;
                batch.MovedPoints[line.PointIds[i]] = moved[i];
            }
            if (inside.All(i => moved[i].DistanceTo(v[i]) < 0.005) && !inside.Any(line.Corners.Contains)) throw new ArgumentException("Ese tramo ya está liso.");
            var updated = line.WithPoints(line.PointIds, line.Corners.Except(inside).ToArray());
            batch.ReplacedLines.Add(updated);
            ClampNotches(d, batch, lineId, Polyline.Length(LineGeometry.Sample(moved, updated.Corners)));
            return batch;
        });
    }

    /// <summary>
    /// Deja recto un tramo de la línea (o toda) quitando sus puntos de en medio. Los piquetes del tramo se quitan o se pasan a
    /// la recta. Un punto que también usa otra línea no se quita: se lleva a la recta.
    /// </summary>
    public static ApplyEditCommand Flatten(PatternDocument doc, int lineId, double? fromMm, double? toMm, bool deleteNotches)
    {
        doc.LineOf(lineId);
        return new ApplyEditCommand("Aplanar", d =>
        {
            var line = d.LineOf(lineId);
            var poly = d.LinePolyline(line);
            var alongs = LineGeometry.VertexAlongs(d.LineVertices(line), line.Corners);
            var (from, to) = Range(alongs[^1], fromMm, toMm);
            var (start, end) = (Polyline.AtDistance(poly, from).Point, Polyline.AtDistance(poly, to).Point);
            if (start.DistanceTo(end) <= SameSpotMm) throw new ArgumentException("Los dos lados del tramo están en el mismo sitio: no hay recta.");
            if (to - from - start.DistanceTo(end) < 1e-4 && !Enumerable.Range(1, line.PointIds.Count - 2).Any(i => alongs[i] > from + SameSpotMm && alongs[i] < to - SameSpotMm))
                throw new ArgumentException("Ese tramo ya es recto.");
            var batch = new EditBatch();
            var ids = new List<int>();
            var corners = new HashSet<int>();
            var n = line.PointIds.Count;
            void Add(int id, bool corner)
            {
                if (corner && ids.Count > 0) corners.Add(ids.Count);
                ids.Add(id);
            }
            void Edge(double along, Vec2 at)
            {
                var k = Array.FindIndex(alongs, a => Math.Abs(a - along) <= SameSpotMm);
                if (k >= 0)
                {
                    Add(line.PointIds[k], true);
                    return;
                }
                k = 0;
                while (k < n - 2 && alongs[k + 1] <= along) k++;
                var id = batch.NewId(d);
                batch.AddedPoints.Add((id, at, LineParts.InterpolateGrade(d.PointOf(line.PointIds[k]), d.PointOf(line.PointIds[k + 1]), (along - alongs[k]) / (alongs[k + 1] - alongs[k]))));
                Add(id, true);
            }
            for (var i = 0; i < n && alongs[i] < from - SameSpotMm; i++) Add(line.PointIds[i], line.IsCorner(i));
            Edge(from, start);
            for (var i = 1; i < n - 1; i++)
            {
                if (alongs[i] <= from + SameSpotMm || alongs[i] >= to - SameSpotMm) continue;
                var id = line.PointIds[i];
                if (!d.Lines.Any(o => o.Id != lineId && o.Uses(id))) continue;
                batch.MovedPoints[id] = Polyline.Closest([start, end], d.PointOf(id).Position).Point;
                Add(id, true);
            }
            Edge(to, end);
            for (var i = 0; i < n; i++) if (alongs[i] > to + SameSpotMm) Add(line.PointIds[i], line.IsCorner(i));
            corners.Remove(ids.Count - 1);

            Vec2[] target = [.. Polyline.Split(poly, from).First, .. Polyline.Split(poly, to).Second];
            var (kept, keptCorners) = LineParts.KeepShape(d, batch, ids, corners, target, LineParts.CutToleranceMm);
            batch.ReplacedLines.Add(line.WithPoints(kept, keptCorners));
            var shape = LineGeometry.Sample(kept.Select(id => batch.PositionOf(d, id)).ToArray(), keptCorners);
            foreach (var piece in d.Pieces.Where(p => p.Notches.Any(x => x.LineId == lineId)))
                LineRecut.Put(batch, piece.WithNotches(piece.Notches
                    .Where(x => x.LineId != lineId || !deleteNotches || x.AlongMm < from - SameSpotMm || x.AlongMm > to + SameSpotMm)
                    .Select(x => x.LineId != lineId ? x : x with { AlongMm = Polyline.Closest(shape, Polyline.AtDistance(poly, x.AlongMm).Point).Along }).ToArray()));
            LineRecut.DropUnused(d, batch, line.PointIds);
            return batch;
        });
    }

    /// <summary>
    /// Paralela desigual: cada punto elegido se desplaza lo suyo y los de en medio se reparten. La línea nueva va del primero al
    /// último de los elegidos. Positivo, hacia fuera de la pieza (sin pieza, a la izquierda de la línea).
    /// </summary>
    public static ICommand OffsetUneven(PatternDocument doc, int lineId, IReadOnlyList<(int PointId, double Mm)> offsets, bool replace, bool extend)
    {
        var line = doc.LineOf(lineId);
        var ids = line.PointIds.ToList();
        var given = offsets.Select(o => (Index: ids.IndexOf(o.PointId), o.Mm)).OrderBy(o => o.Index).ToArray();
        if (given.Any(o => o.Index < 0)) throw new ArgumentException("Elige puntos de la misma línea.");
        if (given.Any(o => !double.IsFinite(o.Mm))) throw new ArgumentException("El valor no es válido.");
        if (given.Select(o => o.Index).Distinct().Count() < 2) throw new ArgumentException("Elige al menos dos puntos de la línea, cada uno con su distancia.");
        if (given.All(o => Math.Abs(o.Mm) <= SameSpotMm)) throw new ArgumentException("Escribe alguna distancia distinta de 0.");
        var vertices = doc.LineVertices(line);
        var alongs = LineGeometry.VertexAlongs(vertices, line.Corners);
        var unit = LineGeometry.OffsetVertices(vertices, line.Corners, LineRecut.OutwardSign(doc, lineId));
        var (first, last) = (given[0].Index, given[^1].Index);
        var moved = Enumerable.Range(first, last - first + 1).Select(i =>
        {
            var next = Array.FindIndex(given, o => o.Index >= i);
            var mm = given[next].Mm;
            if (given[next].Index != i)
            {
                var (a, b) = (given[next - 1], given[next]);
                mm = a.Mm + (b.Mm - a.Mm) * (alongs[i] - alongs[a.Index]) / (alongs[b.Index] - alongs[a.Index]);
            }
            return vertices[i] + (unit[i] - vertices[i]) * mm;
        }).ToArray();
        if (replace)
            return new ApplyEditCommand("Paralela desigual", d =>
            {
                var batch = new EditBatch();
                for (var i = 0; i < moved.Length; i++) batch.MovedPoints[ids[first + i]] = moved[i];
                return batch;
            });
        var corners = line.Corners.Where(c => c > first && c < last).Select(c => c - first).ToArray();
        var add = AddGeometryCommand.WithCorners(moved,
            [(moved.Length == 2 ? LineKind.Straight : LineKind.Curve, moved.Select((_, i) => VertexRef.New(i)).ToArray(), corners)], "Paralela desigual");
        return extend ? new SequenceCommand("Paralela desigual", _ => add, d => ToNeighbours(d, lineId, add.CreatedLineIds)) : add;
    }

    /// <summary>Paralelas que llegan justo hasta las líneas vecinas de la original (o su prolongación).</summary>
    public static ICommand ParallelsToNeighbours(PatternDocument doc, int lineId, double distanceMm, Vec2 sideHint, int count)
    {
        var add = Construct.Parallels(doc, doc.LineOf(lineId), distanceMm, sideHint, count);
        return new SequenceCommand(add.Description, _ => add, d => ToNeighbours(d, lineId, add.CreatedLineIds));
    }

    private static ApplyEditCommand ToNeighbours(PatternDocument doc, int originalId, IReadOnlyList<int> lineIds) =>
        new("Hasta las vecinas", d =>
        {
            var original = d.LineOf(originalId);
            var contour = d.Pieces.FirstOrDefault(p => p.UsesLine(originalId));
            IReadOnlyList<Vec2>? Neighbour(int pointId)
            {
                var all = d.Lines.Where(l => l.Id != originalId && !lineIds.Contains(l.Id) && (l.StartPointId == pointId || l.EndPointId == pointId)).ToArray();
                return (all.FirstOrDefault(l => contour?.UsesLine(l.Id) == true) ?? all.FirstOrDefault()) is { } nb ? LineRecut.Extended(d.LinePolyline(nb)) : null;
            }
            var (atStart, atEnd) = (Neighbour(original.StartPointId), Neighbour(original.EndPointId));
            if (atStart is null && atEnd is null) throw new ArgumentException("Esa línea no tiene líneas vecinas hasta las que llegar.");
            var batch = new EditBatch();
            foreach (var id in lineIds)
            {
                var line = d.LineOf(id);
                var poly = d.LinePolyline(line);
                var length = Polyline.Length(poly);
                var extended = LineRecut.Extended(poly);
                double Reach(IReadOnlyList<Vec2>? neighbour, double own)
                {
                    if (neighbour is null) return own;
                    var hits = Polyline.Intersections(extended, neighbour).Select(h => Polyline.Closest(extended, h).Along - LineRecut.Far).ToArray();
                    return hits.Length == 0 ? own : hits.MinBy(h => Math.Abs(h - own));
                }
                var (a, b) = (Reach(atStart, 0), Reach(atEnd, length));
                if (b - a <= SameSpotMm) throw new ArgumentException("A esa distancia las líneas vecinas se cruzan: la paralela no cabe.");
                if (Math.Abs(a) <= SameSpotMm && Math.Abs(b - length) <= SameSpotMm) continue;
                LineRecut.Between(d, batch, line, a, b);
                LineRecut.DropUnused(d, batch, line.PointIds);
            }
            return batch;
        });

    /// <summary>
    /// Empalme: copia la línea desde el sitio donde empalma hasta el extremo del lado de <paramref name="mouse"/> y la abre
    /// girándola sobre el empalme hasta que ese extremo se separa <paramref name="openMm"/>, hacia el lado del ratón.
    /// </summary>
    public static AddGeometryCommand Blend(PatternDocument doc, int lineId, double alongMm, double openMm, Vec2 mouse)
    {
        var line = doc.LineOf(lineId);
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        if (!double.IsFinite(alongMm) || alongMm <= SameSpotMm || alongMm >= length - SameSpotMm)
            throw new ArgumentException("El empalme tiene que caer dentro de la línea, no en un extremo.");
        if (!double.IsFinite(openMm) || openMm <= SameSpotMm) throw new ArgumentException("Indica cuánto se abre el extremo.");
        var toEnd = mouse.DistanceTo(poly[^1]) <= mouse.DistanceTo(poly[0]);
        var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
        var vertices = doc.LineVertices(line);
        var pivot = Polyline.AtDistance(poly, alongMm).Point;
        var part = new List<Vec2>();
        var corners = new List<int>();
        if (toEnd) part.Add(pivot);
        for (var i = 0; i < vertices.Count; i++)
        {
            if (toEnd ? alongs[i] <= alongMm + SameSpotMm : alongs[i] >= alongMm - SameSpotMm) continue;
            if (line.Corners.Contains(i)) corners.Add(part.Count);
            part.Add(vertices[i]);
        }
        if (!toEnd) part.Add(pivot);
        var end = toEnd ? part[^1] : part[0];
        var side = (end - pivot).Cross(mouse - pivot) >= 0 ? 1 : -1;
        var turn = Affine2.Rotation(pivot, AngleForDistance(pivot, end, openMm) * side * Math.PI / 180);
        var made = part.Select(p => p == pivot ? p : turn.Apply(p)).ToArray();
        return AddGeometryCommand.WithCorners(made,
            [(made.Length == 2 ? LineKind.Straight : LineKind.Curve, made.Select((_, i) => VertexRef.New(i)).ToArray(), corners)], "Empalme");
    }

    /// <summary>
    /// Redondea la esquina que hay en ese punto: donde se unen dos líneas (si es de una pieza, las de su contorno) o en medio
    /// de una línea.
    /// </summary>
    public static ICommand RoundCorner(PatternDocument doc, int pointId, double radiusMm)
    {
        doc.PointOf(pointId);
        CheckCornerRadius(radiusMm);
        var piece = doc.PiecesOnTable.FirstOrDefault(p => p.Edges.Count(e => doc.LineOf(e.LineId) is var l && (l.StartPointId == pointId || l.EndPointId == pointId)) == 2);
        if (piece is not null)
        {
            var two = piece.Edges.Select(e => doc.LineOf(e.LineId)).Where(l => l.StartPointId == pointId || l.EndPointId == pointId).ToArray();
            return RoundCorner(doc, two[0].Id, two[1].Id, radiusMm);
        }
        if (doc.Lines.FirstOrDefault(l => l.StartPointId != pointId && l.EndPointId != pointId && l.Uses(pointId)) is { } through)
        {
            var split = SplitAtPoint(doc, through.Id, pointId);
            return new SequenceCommand("Redondear esquina", _ => split, d => RoundCorner(d, through.Id, split.Batch!.AddedLines[0].Id, radiusMm));
        }
        var ends = doc.Lines.Where(l => l.StartPointId == pointId || l.EndPointId == pointId).ToArray();
        if (ends.Length > 2) throw new ArgumentException("Ahí se juntan más de dos líneas: haz clic en las dos que forman la esquina.");
        if (ends.Length < 2) throw new ArgumentException("Ahí no hay esquina: tienen que juntarse dos líneas.");
        return RoundCorner(doc, ends[0].Id, ends[1].Id, radiusMm);
    }

    private static void CheckCornerRadius(double radiusMm)
    {
        if (!double.IsFinite(radiusMm) || radiusMm < 0.5) throw new ArgumentException("El radio debe ser mayor que 0.");
    }

    /// <summary>Cambia la esquina que forman dos líneas por un arco tangente a las dos.</summary>
    public static ApplyEditCommand RoundCorner(PatternDocument doc, int lineA, int lineB, double radiusMm)
    {
        CheckCornerRadius(radiusMm);
        if (lineA == lineB) throw new ArgumentException("Elige dos líneas distintas.");
        doc.LineOf(lineA);
        doc.LineOf(lineB);
        return new ApplyEditCommand("Redondear esquina", d =>
        {
            var (a, b) = (d.LineOf(lineA), d.LineOf(lineB));
            int[] shared = [.. new[] { a.StartPointId, a.EndPointId }.Intersect([b.StartPointId, b.EndPointId])];
            if (shared.Length == 0) throw new ArgumentException("Esas dos líneas no se juntan en una esquina.");
            var corner = shared[0];
            var at = d.PointOf(corner).Position;
            var (center, onA, onB) = CornerCircle(d, a, b, corner, radiusMm);
            var grade = d.PointOf(corner).Grade;
            var batch = new EditBatch();
            int Added(Vec2 p)
            {
                var id = batch.NewId(d);
                // Toda la esquina se mueve junta al escalar: así el arco sale con el mismo radio en todas las tallas.
                batch.AddedPoints.Add((id, p, grade));
                return id;
            }
            LineEntity Trim(LineEntity line, double along, int id) => line.StartPointId == corner
                ? LineRecut.Between(d, batch, line, along, d.LineLength(line), id)
                : LineRecut.Between(d, batch, line, 0, d.LineLength(line) - along, null, id);
            var (idA, idB) = (Added(onA.Point), Added(onB.Point));
            Trim(a, onA.Along, idA);
            Trim(b, onB.Along, idB);
            var a0 = Math.Atan2(onA.Point.Y - center.Y, onA.Point.X - center.X);
            var a1 = Math.Atan2(onB.Point.Y - center.Y, onB.Point.X - center.X);
            var arcPoints = Construct.ArcPoints(center, radiusMm, a0, Math.IEEERemainder(a1 - a0, 2 * Math.PI));
            int[] arcIds = [idA, .. arcPoints.Skip(1).SkipLast(1).Select(Added), idB];
            var arc = new LineEntity(batch.NewId(d), arcIds, LineKind.Curve);
            batch.AddedLines.Add(arc);
            foreach (var pieceId in d.Pieces.Where(p => p.UsesLine(lineA) || p.UsesLine(lineB)).Select(p => p.Id))
            {
                var p = LineRecut.PieceIn(d, batch, pieceId);
                var (i, j) = (p.EdgeIndexOf(lineA), p.EdgeIndexOf(lineB));
                if (i < 0 || j < 0) throw new ArgumentException($"La pieza «{p.Name}» usa solo una de esas dos líneas; no se puede redondear.");
                // ¿La pieza llega a la esquina por la línea A?
                var aFirst = (p.Edges[i].Reversed ? a.StartPointId : a.EndPointId) == corner && (i + 1) % p.Edges.Count == j;
                var after = aFirst ? i : j;
                var edges = p.Edges.ToList();
                var seams = p.SeamMm.ToList();
                edges.Insert(after + 1, new PieceEdge(arc.Id, !aFirst));
                seams.Insert(after + 1, p.SeamMm[after]);
                LineRecut.Put(batch, LineRecut.WithContour(p, edges, seams, p.Notches, p.Internals));
            }
            foreach (var pieceId in d.Pieces.Where(p => p.UsesInternal(lineA) && p.UsesInternal(lineB)).Select(p => p.Id))
            {
                var p = LineRecut.PieceIn(d, batch, pieceId);
                LineRecut.Put(batch, p.WithInternals([.. p.Internals, new InternalLine(arc.Id, false)]));
            }
            LineRecut.DropUnused(d, batch, a.PointIds.Concat(b.PointIds).Distinct());
            return batch;
        });
    }

    /// <summary>Radio con el que el arco de la esquina pasaría más cerca del ratón (para elegirlo moviéndolo).</summary>
    public static double CornerRadiusAt(PatternDocument doc, int lineA, int lineB, Vec2 mouse) =>
        (Polyline.Closest(doc.LinePolyline(doc.LineOf(lineA)), mouse).Distance + Polyline.Closest(doc.LinePolyline(doc.LineOf(lineB)), mouse).Distance) / 2;

    /// <summary>Círculo de ese radio que toca las dos líneas por dentro del ángulo; distancias medidas desde la esquina.</summary>
    private static (Vec2 Center, (double Along, Vec2 Point, double Distance) OnA, (double Along, Vec2 Point, double Distance) OnB) CornerCircle(
        PatternDocument doc, LineEntity a, LineEntity b, int cornerId, double radius)
    {
        IReadOnlyList<Vec2> Outward(LineEntity l) => l.StartPointId == cornerId ? doc.LinePolyline(l) : doc.LinePolyline(l).Reverse().ToArray();
        var (pa, pb) = (Outward(a), Outward(b));
        var turn = Polyline.AtDistance(pa, 0).Tangent.Cross(Polyline.AtDistance(pb, 0).Tangent);
        if (Math.Abs(turn) < 0.01) throw new ArgumentException("Esas dos líneas siguen rectas: no hay esquina que redondear.");
        var side = turn > 0 ? 1 : -1;
        var hits = Polyline.Intersections(Polyline.Offset(pa, side * radius), Polyline.Offset(pb, -side * radius));
        foreach (var center in hits.OrderBy(h => h.DistanceTo(pa[0])))
        {
            var (onA, onB) = (Polyline.Closest(pa, center), Polyline.Closest(pb, center));
            if (Math.Abs(onA.Distance - radius) > 0.05 || Math.Abs(onB.Distance - radius) > 0.05) continue;
            if (onA.Along <= SameSpotMm || onB.Along <= SameSpotMm || onA.Along >= Polyline.Length(pa) - SameSpotMm || onB.Along >= Polyline.Length(pb) - SameSpotMm) continue;
            return (center, onA, onB);
        }
        throw new ArgumentException("Ese radio no cabe en la esquina: prueba con uno más pequeño.");
    }
}
