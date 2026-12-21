using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Salida de pinza: igualar las patas al lado más largo, al más corto, o no tocarlas.</summary>
public enum DartEqualize
{
    None,
    Longer,
    Shorter,
}

/// <summary>
/// Eje de una pinza nueva. Libro (p. 69, 76): el eje va escuadrado, paralelo al hilo (al centro), y la profundidad se
/// reparte mitad a cada lado. También perpendicular al borde, o libre (hacia el clic).
/// </summary>
public enum DartAxis
{
    Free,
    Grain,
    Square,
}

/// <summary>Pinzas: crear, trasladar y ajustar. Cada operación es un comando deshacible.</summary>
public static class Darts
{
    /// <summary>Largo mínimo de una pinza (mm).</summary>
    public const double MinLengthMm = 10;

    /// <summary>Diámetro del taladro de pinza (el libro, p. 76, lo pone en el vértice).</summary>
    public const double DrillDiameterMm = 3;

    /// <summary>
    /// Pinza nueva: la boca centrada en el sitio del borde más cercano a <paramref name="mouthClick"/> (medida a lo
    /// largo de la línea) y el ápice hacia <paramref name="apexClick"/>, a <paramref name="lengthMm"/> del centro de
    /// la boca (o hasta el clic) menos el retroceso. El tramo de borde de la boca sale del contorno.
    /// </summary>
    public static ICommand Create(PatternDocument doc, int pieceId, int lineId, Vec2 mouthClick, Vec2 apexClick,
        double mouthMm, double? lengthMm, double backoffMm, DartPress press, bool marks, DartAxis axis = DartAxis.Free)
    {
        var piece = doc.PieceOf(pieceId);
        if (!(mouthMm > 0) || !double.IsFinite(mouthMm)) throw new ArgumentException("Escribe la boca de la pinza (cm).");
        if (!double.IsFinite(backoffMm) || backoffMm < 0) throw new ArgumentException("El retroceso no puede ser negativo.");
        if (!piece.UsesLine(lineId)) throw new ArgumentException("Haz clic en el borde de la pieza.");
        if (piece.Darts.Any(x => x.LegALineId == lineId || x.LegBLineId == lineId))
            throw new ArgumentException("Haz clic en el borde, fuera de las pinzas.");
        if (doc.Pieces.Any(p => p.Id != pieceId && (p.UsesLine(lineId) || p.UsesInternal(lineId))))
            throw new ArgumentException("Ese borde es de dos piezas: sepáralas antes de poner la pinza.");

        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var length = Polyline.Length(poly);
        var s = Polyline.Closest(poly, mouthClick).Along;
        var (s1, s2) = (s - mouthMm / 2, s + mouthMm / 2);
        if (axis == DartAxis.Free && (s1 <= LineEdits.SameSpotMm || s2 >= length - LineEdits.SameSpotMm)) throw new ArgumentException("La boca no cabe en ese tramo.");

        var (center, tangent) = Polyline.AtDistance(poly, s);
        var toward = apexClick - center;
        Vec2 apex;
        if (axis == DartAxis.Free)
        {
            if (toward.Length < 1) throw new ArgumentException("Haz clic en el ápice, dentro de la pieza.");
            var reach = lengthMm ?? toward.Length;
            var final = reach - backoffMm;
            if (!double.IsFinite(final) || final <= MinLengthMm) throw new ArgumentException("La pinza es demasiado corta.");
            apex = center + toward * (final / toward.Length);
        }
        else
        {
            // Libro (p. 69, 76): eje escuadrado y la profundidad repartida mitad a cada lado del eje.
            var t = tangent.Normalized();
            var u = (axis == DartAxis.Grain ? piece.GrainEnd - piece.GrainStart : new Vec2(-t.Y, t.X)).Normalized();
            if (u.Length < 0.5) throw new ArgumentException("La pieza no tiene línea de hilo: usa el eje perpendicular al borde.");
            if (Math.Abs(u.Cross(t)) < 0.2)
                throw new ArgumentException("El hilo va casi a lo largo de ese borde: si la pieza está de pie, pon el hilo vertical (Realinear hilo) o marca «Eje perpendicular al borde».");
            var side = toward.Dot(u);
            if (Math.Abs(side) < 1) throw new ArgumentException("Haz clic hacia dentro de la pieza, donde va el ápice.");
            if (side < 0)
            {
                u = u * -1;
                side = -side;
            }
            var w = new Vec2(-u.Y, u.X);
            var c1 = CrossingAlong(poly, center, w, mouthMm / 2, s);
            var c2 = CrossingAlong(poly, center, w, -mouthMm / 2, s);
            if (c1 is not double x1 || c2 is not double x2) throw new ArgumentException("La boca no cabe en ese tramo.");
            (s1, s2) = (Math.Min(x1, x2), Math.Max(x1, x2));
            if (s1 <= LineEdits.SameSpotMm || s2 >= length - LineEdits.SameSpotMm) throw new ArgumentException("La boca no cabe en ese tramo.");
            var final = (lengthMm ?? side) - backoffMm;
            if (!double.IsFinite(final) || final <= MinLengthMm) throw new ArgumentException("La pinza es demasiado corta.");
            apex = center + u * final;
        }

        ICommand? first = null;
        ICommand? second = null;
        int Middle() => ((ApplyEditCommand)first!).Batch!.AddedLines[0].Id;
        return new SequenceCommand("Pinza",
            d => first = LineEdits.Split(d, lineId, true, s1),
            d => second = LineEdits.Split(d, Middle(), true, s2 - s1),
            d => new ApplyEditCommand("Pinza", dd => Open(dd, pieceId, Middle(), apex, press, marks)),
            d => new CheckDart(pieceId));
    }

    /// <summary>
    /// Sitio de la línea (distancia desde su inicio) donde la distancia con signo a través del eje vale
    /// <paramref name="offset"/>; si hay varios, el más cercano a <paramref name="near"/>.
    /// </summary>
    private static double? CrossingAlong(IReadOnlyList<Vec2> poly, Vec2 center, Vec2 across, double offset, double near)
    {
        double? best = null;
        var acc = 0.0;
        for (var i = 0; i + 1 < poly.Count; i++)
        {
            var (a, b) = (poly[i], poly[i + 1]);
            var seg = a.DistanceTo(b);
            var fa = (a - center).Dot(across) - offset;
            var fb = (b - center).Dot(across) - offset;
            if (seg > 0 && fa != fb && fa * fb <= 0)
            {
                var along = acc + seg * fa / (fa - fb);
                if (best is null || Math.Abs(along - near) < Math.Abs(best.Value - near)) best = along;
            }
            acc += seg;
        }
        return best;
    }

    /// <summary>
    /// Crear pinza desde sus marcas (0.20): el taladro más cercano a <paramref name="near"/> es el ápice y los dos piquetes
    /// del mismo tramo del borde más cercanos a él son la boca. Las marcas se gastan (la pinza pone las suyas) y, si se
    /// pide, las patas se igualan (salida de pinza).
    /// </summary>
    public static ICommand FromMarks(PatternDocument doc, int pieceId, Vec2 near, DartEqualize equalize, DartPress press)
    {
        var piece = doc.PieceOf(pieceId);
        if (piece.Drills.Count == 0) throw new ArgumentException("Pon primero un taladro en el ápice de la pinza (herramienta Taladro).");
        var drillIndex = Enumerable.Range(0, piece.Drills.Count).MinBy(i => piece.Drills[i].Position.DistanceTo(near));
        var apex = piece.Drills[drillIndex].Position;
        var legs = piece.Darts.SelectMany(x => new[] { x.LegALineId, x.LegBLineId }).ToHashSet();
        (int A, int B, int Line, double Score)? best = null;
        for (var i = 0; i < piece.Notches.Count; i++)
            for (var j = i + 1; j < piece.Notches.Count; j++)
            {
                var (n1, n2) = (piece.Notches[i], piece.Notches[j]);
                if (n1.LineId != n2.LineId || n1.Bisector || n2.Bisector || !piece.UsesLine(n1.LineId) || legs.Contains(n1.LineId)) continue;
                if (Math.Abs(n1.AlongMm - n2.AlongMm) < 1) continue;
                var poly = doc.LinePolyline(doc.LineOf(n1.LineId));
                var score = Polyline.AtDistance(poly, n1.AlongMm).Point.DistanceTo(apex) + Polyline.AtDistance(poly, n2.AlongMm).Point.DistanceTo(apex);
                if (best is null || score < best.Value.Score) best = (i, j, n1.LineId, score);
            }
        if (best is not { } pair) throw new ArgumentException("Pon dos piquetes en el mismo tramo del borde, uno a cada lado de la boca de la pinza.");
        var lineId = pair.Line;
        if (doc.Pieces.Any(p => p.Id != pieceId && (p.UsesLine(lineId) || p.UsesInternal(lineId))))
            throw new ArgumentException("Ese borde es de dos piezas: sepáralas antes de poner la pinza.");
        var (s1, s2) = (Math.Min(piece.Notches[pair.A].AlongMm, piece.Notches[pair.B].AlongMm), Math.Max(piece.Notches[pair.A].AlongMm, piece.Notches[pair.B].AlongMm));
        var length = Polyline.Length(doc.LinePolyline(doc.LineOf(lineId)));
        if (s1 <= LineEdits.SameSpotMm || s2 >= length - LineEdits.SameSpotMm) throw new ArgumentException("Los piquetes están en la esquina: la boca no cabe en ese tramo.");

        ICommand? first = null;
        int Middle() => ((ApplyEditCommand)first!).Batch!.AddedLines[0].Id;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            // Las marcas de partida se quitan antes de partir el borde (luego la pinza pone las suyas).
            d => new ApplyEditCommand("Crear pinza", dd =>
            {
                var pc = dd.PieceOf(pieceId);
                var batch = new EditBatch();
                batch.ReplacedPieces.Add(pc.WithNotches(pc.Notches.Where((_, k) => k != pair.A && k != pair.B).ToArray())
                    .WithDrills(pc.Drills.Where((_, k) => k != drillIndex).ToArray()));
                return batch;
            }),
            d => first = LineEdits.Split(d, lineId, true, s1),
            d => LineEdits.Split(d, Middle(), true, s2 - s1),
            d => new ApplyEditCommand("Crear pinza", dd => Open(dd, pieceId, Middle(), apex, press, marks: true)),
        };
        if (equalize != DartEqualize.None)
            steps.Add(d => new ApplyEditCommand("Igualar pinza", dd => EqualizeBatch(dd, pieceId, dd.PieceOf(pieceId).Darts.Count - 1, equalize)));
        steps.Add(d => new CheckDart(pieceId));
        return new SequenceCommand("Crear pinza", [.. steps]);
    }

    /// <summary>Salida de pinza en una pinza que ya existe: iguala sus patas al lado largo o al corto.</summary>
    public static ICommand Equalize(PatternDocument doc, int pieceId, int dartIndex, DartEqualize mode)
    {
        if (mode == DartEqualize.None) throw new ArgumentException("Elige si se iguala al lado largo o al corto.");
        var piece = doc.PieceOf(pieceId);
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        if (DartGeometry.Problem(doc, piece, piece.Darts[dartIndex]) is { } problem) throw new ArgumentException(problem);
        return new SequenceCommand("Igualar pinza",
            d => new ApplyEditCommand("Igualar pinza", dd => EqualizeBatch(dd, pieceId, dartIndex, mode)),
            d => new CheckDart(pieceId));
    }

    /// <summary>
    /// Mueve el extremo de boca de una pata, a lo largo de ella, para que mida lo mismo que la otra. El borde que llega a
    /// ese punto lo sigue (es la salida de la pinza).
    /// </summary>
    private static EditBatch EqualizeBatch(PatternDocument d, int pieceId, int dartIndex, DartEqualize mode)
    {
        var piece = d.PieceOf(pieceId);
        var dart = piece.Darts[dartIndex];
        var s = DartGeometry.Shape(d, piece, dart);
        var (la, lb) = (s.Apex.DistanceTo(s.MouthA), s.Apex.DistanceTo(s.MouthB));
        var target = mode == DartEqualize.Longer ? Math.Max(la, lb) : Math.Min(la, lb);
        var batch = new EditBatch();
        if (Math.Abs(la - lb) < 1e-9) return batch;
        var cleaned = DropCap(batch, d, piece, dart);
        if (!ReferenceEquals(cleaned, piece)) batch.ReplacedPieces.Add(cleaned);
        var (moveA, len, mouth) = Math.Abs(la - target) > Math.Abs(lb - target) ? (true, la, s.MouthA) : (false, lb, s.MouthB);
        var id = d.LineOf(moveA ? dart.LegALineId : dart.LegBLineId).PointIds.Single(q => q != dart.ApexPointId);
        batch.MovedPoints[id] = s.Apex + (mouth - s.Apex) * (target / len);
        return batch;
    }

    private const string OutsideDart = "Elige otro sitio del borde, fuera de la pinza.";

    /// <summary>
    /// Traslada la pinza (toda o una parte) a un sitio del borde: gira alrededor del ápice el tramo de contorno más
    /// corto entre la pinza y ese sitio. Con 100 % la pinza vieja se cierra; con menos quedan las dos.
    /// </summary>
    public static ICommand Transfer(PatternDocument doc, int pieceId, int dartIndex, int lineId, Vec2 target, double percent)
    {
        if (!double.IsFinite(percent) || percent <= 0 || percent > 100) throw new ArgumentException("El porcentaje debe estar entre 0 y 100.");
        var piece = doc.PieceOf(pieceId);
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        var dart = piece.Darts[dartIndex];
        if (DartGeometry.Problem(doc, piece, dart) is { } problem) throw new ArgumentException(problem);
        if (!piece.UsesLine(lineId) || piece.Darts.Any(x => x.LegALineId == lineId || x.LegBLineId == lineId))
            throw new ArgumentException(OutsideDart);
        var shape = DartGeometry.Shape(doc, piece, dart);
        var line = doc.LineOf(lineId);
        var poly = doc.LinePolyline(line);
        var (along, at, _) = Polyline.Closest(poly, target);
        if (at.DistanceTo(shape.MouthA) < 1 || at.DistanceTo(shape.MouthB) < 1) throw new ArgumentException(OutsideDart);
        int? existing = along <= LineEdits.SameSpotMm ? line.StartPointId
            : along >= Polyline.Length(poly) - LineEdits.SameSpotMm ? line.EndPointId
            : null;

        ICommand? split = null;
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (existing is null) steps.Add(d => split = LineEdits.Split(d, lineId, true, along));
        steps.Add(d => new ApplyEditCommand("Trasladar pinza", dd =>
            Pivot(dd, pieceId, dart, existing ?? ((ApplyEditCommand)split!).Batch!.AddedLines[0].PointIds[0], percent / 100)));
        steps.Add(d => new CheckDart(pieceId));
        return new SequenceCommand("Trasladar pinza", [.. steps]);
    }

    /// <summary>Gira el tramo de borde entre la pinza y el punto <paramref name="zId"/> y abre allí la pinza nueva.</summary>
    private static EditBatch Pivot(PatternDocument d, int pieceId, Dart dart, int zId, double fraction)
    {
        var piece = d.PieceOf(pieceId);
        var n = piece.Edges.Count;
        var ia = piece.EdgeIndexOf(dart.LegALineId);
        var ib = piece.EdgeIndexOf(dart.LegBLineId);
        var shape = DartGeometry.Shape(d, piece, dart);
        int StartOf(int i) => piece.Edges[i].Reversed ? d.LineOf(piece.Edges[i].LineId).EndPointId : d.LineOf(piece.Edges[i].LineId).StartPointId;
        int EndOf(int i) => piece.Edges[i].Reversed ? d.LineOf(piece.Edges[i].LineId).StartPointId : d.LineOf(piece.Edges[i].LineId).EndPointId;
        double LengthOf(IEnumerable<int> edges) => edges.Sum(i => d.LineLength(d.LineOf(piece.Edges[i].LineId)));

        // Tramos hacia delante desde la boca B, o hacia atrás desde la boca A, hasta el punto del traslado.
        var forwardArc = new List<int>();
        for (var i = (ib + 1) % n; forwardArc.Count < n; i = (i + 1) % n)
        {
            forwardArc.Add(i);
            if (EndOf(i) == zId) break;
        }
        var backwardArc = new List<int>();
        for (var i = (ia - 1 + n) % n; backwardArc.Count < n; i = (i - 1 + n) % n)
        {
            backwardArc.Add(i);
            if (StartOf(i) == zId) break;
        }
        if (forwardArc.Contains(ia) || backwardArc.Contains(ib)) throw new ArgumentException(OutsideDart);
        var forward = LengthOf(forwardArc) <= LengthOf(backwardArc);
        var arc = forward ? forwardArc : backwardArc;
        var arcLines = arc.Select(i => piece.Edges[i].LineId).ToList();
        if (d.Pieces.Any(p => p.Id != pieceId && arcLines.Any(l => p.UsesLine(l) || p.UsesInternal(l))))
            throw new ArgumentException("Esa parte del borde es de dos piezas: sepáralas antes de trasladar la pinza.");

        var va = shape.MouthA - shape.Apex;
        var vb = shape.MouthB - shape.Apex;
        var close = Math.Atan2(vb.X * va.Y - vb.Y * va.X, vb.X * va.X + vb.Y * va.Y); // lleva la pata B sobre la A
        var angle = (forward ? close : -close) * fraction;
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        Vec2 Turn(Vec2 v) => new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
        Vec2 Rotate(Vec2 p) => shape.Apex + Turn(p - shape.Apex);
        IReadOnlyList<Vec2>? TurnGrade(IReadOnlyList<Vec2>? g) => g?.Select(Turn).ToArray();

        var full = fraction >= 1 - 1e-12;
        var movingMouth = forward ? EndOf(ib) : StartOf(ia);
        var fixedMouth = forward ? StartOf(ia) : EndOf(ib);
        var batch = new EditBatch();
        var internals = DropCap(batch, d, piece, dart).Internals;

        // Punto del traslado: el fijo se queda; nace su copia girada al final del tramo que gira.
        var z = d.PointOf(zId);
        var zTurned = batch.NewId(d);
        batch.AddedPoints.Add((zTurned, Rotate(z.Position), TurnGrade(z.Grade)));
        var newPoints = arcLines.ToDictionary(id => id, id => d.LineOf(id).PointIds.ToArray());
        var zLine = arcLines[^1]; // el tramo que llega al punto del traslado (es el último del recorrido en los dos sentidos)
        newPoints[zLine] = newPoints[zLine].Select(q => q == zId ? zTurned : q).ToArray();
        if (full)
        {
            if (Rotate(d.PointOf(movingMouth).Position).DistanceTo(d.PointOf(fixedMouth).Position) > 0.5)
                throw new ArgumentException("Las patas de la pinza no miden lo mismo: ajústala antes de trasladarla entera.");
            var mouthLine = arcLines[0];
            newPoints[mouthLine] = newPoints[mouthLine].Select(q => q == movingMouth ? fixedMouth : q).ToArray();
        }
        foreach (var id in arcLines.SelectMany(l => d.LineOf(l).PointIds).Distinct())
        {
            if (id == zId || (full && id == movingMouth)) continue;
            var p = d.PointOf(id);
            batch.MovedPoints[id] = Rotate(p.Position);
            if (p.Grade is not null) batch.Regraded[id] = TurnGrade(p.Grade);
        }
        foreach (var (id, ids) in newPoints)
        {
            var l = d.LineOf(id);
            if (!ids.SequenceEqual(l.PointIds)) batch.ReplacedLines.Add(l.WithPoints(ids, l.Corners));
        }

        // Patas nuevas.
        var (fromId, toId) = forward ? (zTurned, zId) : (zId, zTurned);
        var newA = new LineEntity(batch.NewId(d), [fromId, dart.ApexPointId], LineKind.Straight, null);
        var newB = new LineEntity(batch.NewId(d), [dart.ApexPointId, toId], LineKind.Straight, null);
        batch.AddedLines.Add(newA);
        batch.AddedLines.Add(newB);

        var zEdge = arc[^1];
        var edges = piece.Edges.Select((e, i) => (Edge: e, Seam: piece.SeamMm[i])).ToList();
        var legSeam = piece.SeamMm[zEdge];
        var insertAt = forward ? zEdge + 1 : zEdge;
        edges.InsertRange(insertAt, [(new PieceEdge(newA.Id, false), legSeam), (new PieceEdge(newB.Id, false), legSeam)]);
        var oldLegs = new[] { dart.LegALineId, dart.LegBLineId };
        var hadMarks = piece.Notches.Any(x => oldLegs.Contains(x.LineId));
        var notches = piece.Notches.ToList();
        var darts = piece.Darts.ToList();
        if (full)
        {
            edges.RemoveAll(x => oldLegs.Contains(x.Edge.LineId));
            notches.RemoveAll(x => oldLegs.Contains(x.LineId));
            darts.Remove(dart);
            foreach (var leg in oldLegs) batch.RemovedLines.Add(leg);
            var keep = new HashSet<int>(oldLegs.Concat(arcLines));
            if (!d.Lines.Any(l => !keep.Contains(l.Id) && l.Uses(movingMouth))) batch.RemovedPoints.Add(movingMouth);
        }
        if (hadMarks)
        {
            notches.Add(new Notch(newA.Id, 0));
            var toPosition = forward ? z.Position : Rotate(z.Position);
            notches.Add(new Notch(newB.Id, shape.Apex.DistanceTo(toPosition)));
        }
        darts.Add(new Dart(dart.ApexPointId, newA.Id, newB.Id, dart.Press));
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges.Select(x => x.Edge).ToArray(), edges.Select(x => x.Seam).ToArray(),
            notches, piece.GrainStart, piece.GrainEnd, internals, piece.Drills, piece.Annotations, darts, piece.Pleats, piece.Gathers));
        return batch;
    }

    /// <summary>
    /// Cambia la boca y/o el largo de la pinza (null = no cambiar). Se conservan el centro de la boca y la dirección
    /// de la línea central; el resultado vuelve a ser geometría normal con la misma marca.
    /// </summary>
    public static ICommand Adjust(PatternDocument doc, int pieceId, int dartIndex, double? mouthMm, double? lengthMm)
    {
        if (mouthMm is null && lengthMm is null) throw new ArgumentException("Escribe la boca o el largo de la pinza.");
        if (mouthMm is double m && (!double.IsFinite(m) || m <= 0)) throw new ArgumentException("Escribe la boca de la pinza (cm).");
        if (lengthMm is double l && (!double.IsFinite(l) || l <= MinLengthMm)) throw new ArgumentException("La pinza es demasiado corta.");
        var piece = doc.PieceOf(pieceId);
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        var dart = piece.Darts[dartIndex];
        if (DartGeometry.Problem(doc, piece, dart) is { } problem) throw new ArgumentException(problem);
        var s = DartGeometry.Shape(doc, piece, dart);
        var chord = (s.MouthB - s.MouthA) * (1 / s.MouthMm);
        var axis = (s.Apex - s.MouthCenter) * (1 / s.LengthMm);
        var half = (mouthMm ?? s.MouthMm) / 2;
        var mouthA = doc.LineOf(dart.LegALineId).PointIds.Single(q => q != dart.ApexPointId);
        var mouthB = doc.LineOf(dart.LegBLineId).PointIds.Single(q => q != dart.ApexPointId);
        return new SequenceCommand("Ajustar pinza",
            d => new ApplyEditCommand("Ajustar pinza", dd =>
            {
                var batch = new EditBatch();
                var pc = dd.PieceOf(pieceId);
                var cleaned = DropCap(batch, dd, pc, dart);
                if (!ReferenceEquals(cleaned, pc)) batch.ReplacedPieces.Add(cleaned);
                batch.MovedPoints[mouthA] = s.MouthCenter - chord * half;
                batch.MovedPoints[mouthB] = s.MouthCenter + chord * half;
                batch.MovedPoints[dart.ApexPointId] = s.MouthCenter + axis * (lengthMm ?? s.LengthMm);
                return batch;
            }),
            d => new CheckDart(pieceId));
    }

    /// <summary>Quita del contorno la línea de la boca y pone las dos patas, el ápice y la marca.</summary>
    private static EditBatch Open(PatternDocument d, int pieceId, int mouthLineId, Vec2 apex, DartPress press, bool marks)
    {
        var piece = d.PieceOf(pieceId);
        var mouth = d.LineOf(mouthLineId);
        var index = piece.EdgeIndexOf(mouthLineId);
        var reversed = piece.Edges[index].Reversed;
        var (a, b) = reversed ? (mouth.EndPointId, mouth.StartPointId) : (mouth.StartPointId, mouth.EndPointId);

        var batch = new EditBatch();
        var apexId = batch.NewId(d);
        batch.AddedPoints.Add((apexId, apex, null));
        var legA = new LineEntity(batch.NewId(d), [a, apexId], LineKind.Straight, null);
        var legB = new LineEntity(batch.NewId(d), [apexId, b], LineKind.Straight, null);
        batch.AddedLines.Add(legA);
        batch.AddedLines.Add(legB);
        batch.RemovedLines.Add(mouthLineId);
        // 0.27: los puntos de en medio de la boca se van con ella si ninguna otra línea los usa (antes quedaban sueltos).
        foreach (var id in mouth.PointIds.Skip(1).SkipLast(1))
            if (!d.Lines.Any(l => l.Id != mouthLineId && l.Uses(id))) batch.RemovedPoints.Add(id);

        var edges = piece.Edges.ToList();
        var seams = piece.SeamMm.ToList();
        edges.RemoveAt(index);
        edges.InsertRange(index, [new PieceEdge(legA.Id, false), new PieceEdge(legB.Id, false)]);
        seams.Insert(index, seams[index]);
        var notches = piece.Notches.Where(n => n.LineId != mouthLineId).ToList();
        var drills = piece.Drills.ToList();
        if (marks)
        {
            var pb = d.PointOf(b).Position;
            notches.Add(new Notch(legA.Id, 0));
            notches.Add(new Notch(legB.Id, apex.DistanceTo(pb)));
            drills.Add(new Drill(apex, DrillDiameterMm));
        }
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, seams, notches, piece.GrainStart, piece.GrainEnd,
            piece.Internals, drills, piece.Annotations, [.. piece.Darts, new Dart(apexId, legA.Id, legB.Id, press)], piece.Pleats, piece.Gathers));
        return batch;
    }

    // ---------- 0.24: pinzas según el libro ----------

    /// <summary>
    /// Salida de pinza (libro p. 75), con la pinza ya igualada: 2 es la boca del lado hacia el que se carga la pinza
    /// (lado de planchado) y 3 la otra; 1 el centro de la boca y 0 el ápice. Se escuadra el eje 0-2 por 1 (0'), se lleva
    /// 0'-1 al otro lado (1'), la recta 0-1' corta el contorno en 4 y la distancia 0-4 se lleva a la bisectriz: 4'. Se
    /// dibujan 2-4' y 3-4' como líneas interiores de la pieza.
    /// </summary>
    public static ICommand Cap(PatternDocument doc, int pieceId, int dartIndex)
    {
        CapPeak(doc, pieceId, dartIndex);
        return new ApplyEditCommand("Salida de pinza", d =>
        {
            var (old, dart, peak) = CapPeak(d, pieceId, dartIndex);
            var batch = new EditBatch();
            var piece = DropCap(batch, d, old, dart);
            var mouthA = d.LineOf(dart.LegALineId).PointIds.Single(q => q != dart.ApexPointId);
            var mouthB = d.LineOf(dart.LegBLineId).PointIds.Single(q => q != dart.ApexPointId);
            var peakId = batch.NewId(d);
            batch.AddedPoints.Add((peakId, peak, AverageGrade(d.PointOf(mouthA).Grade, d.PointOf(mouthB).Grade)));
            var toA = new LineEntity(batch.NewId(d), [mouthA, peakId], LineKind.Straight, null);
            var toB = new LineEntity(batch.NewId(d), [peakId, mouthB], LineKind.Straight, null);
            batch.AddedLines.Add(toA);
            batch.AddedLines.Add(toB);
            batch.ReplacedPieces.Add(piece.WithInternals([.. piece.Internals, new InternalLine(toA.Id, false), new InternalLine(toB.Id, false)]));
            return batch;
        });
    }

    private static (PieceEntity Piece, Dart Dart, Vec2 Peak) CapPeak(PatternDocument d, int pieceId, int dartIndex)
    {
        var piece = d.PieceOf(pieceId);
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        var dart = piece.Darts[dartIndex];
        if (DartGeometry.Problem(d, piece, dart) is { } problem) throw new ArgumentException(problem);
        var s = DartGeometry.Shape(d, piece, dart);
        var (o, la, lb) = (s.Apex, s.Apex.DistanceTo(s.MouthA), s.Apex.DistanceTo(s.MouthB));
        if (Math.Abs(la - lb) > 0.5) throw new ArgumentException("Iguala antes la pinza: sus patas miden distinto (paso 1 de la salida).");
        var two = dart.Press == DartPress.TowardA ? s.MouthA : s.MouthB;
        var one = s.MouthCenter;
        var axis = two - o;
        var foot = o + axis * ((one - o).Dot(axis) / axis.Dot(axis));
        var dir = foot + (foot - one) - o; // de 0 hacia 1'
        double? hit = null;
        var polys = d.PieceEdgePolylines(piece);
        var legs = new[] { piece.EdgeIndexOf(dart.LegALineId), piece.EdgeIndexOf(dart.LegBLineId) };
        for (var i = 0; i < polys.Count; i++)
        {
            if (legs.Contains(i)) continue;
            for (var k = 0; k + 1 < polys[i].Count; k++)
            {
                var (p, q) = (polys[i][k], polys[i][k + 1]);
                var den = dir.Cross(q - p);
                if (Math.Abs(den) < 1e-12) continue;
                var t = (p - o).Cross(q - p) / den;
                var r = (p - o).Cross(dir) / den;
                if (t > 1e-9 && r >= -1e-9 && r <= 1 + 1e-9 && (hit is null || t < hit)) hit = t;
            }
        }
        if (hit is not double th) throw new ArgumentException("No se encuentra el contorno al otro lado de la pinza.");
        var reach = dir.Length * th;
        var bisector = ((s.MouthA - o).Normalized() + (s.MouthB - o).Normalized()).Normalized();
        return (piece, dart, o + bisector * reach);
    }

    /// <summary>
    /// Quita la salida de la pinza (las líneas interiores que salen de sus bocas y su pico): si la pinza cambia, la
    /// salida ya no vale. Devuelve la pieza sin esas líneas.
    /// </summary>
    private static PieceEntity DropCap(EditBatch batch, PatternDocument d, PieceEntity piece, Dart dart)
    {
        if (d.FindLine(dart.LegALineId) is not { } la || d.FindLine(dart.LegBLineId) is not { } lb) return piece;
        var mouths = new[] { la.PointIds.First(q => q != dart.ApexPointId), lb.PointIds.First(q => q != dart.ApexPointId) };
        var capLines = piece.Internals.Select(i => i.LineId).Where(id => d.FindLine(id) is { } l && l.PointIds.Count == 2 && l.PointIds.Any(mouths.Contains)).ToArray();
        if (capLines.Length == 0) return piece;
        foreach (var id in capLines) batch.RemovedLines.Add(id);
        foreach (var peak in capLines.SelectMany(id => d.LineOf(id).PointIds).Where(q => !mouths.Contains(q)).Distinct())
            if (!d.Lines.Any(l => !capLines.Contains(l.Id) && l.Uses(peak))) batch.RemovedPoints.Add(peak);
        return piece.WithInternals(piece.Internals.Where(i => !capLines.Contains(i.LineId)).ToArray());
    }

    private static IReadOnlyList<Vec2>? AverageGrade(IReadOnlyList<Vec2>? a, IReadOnlyList<Vec2>? b) =>
        a is null || b is null || a.Count != b.Count ? a ?? b : a.Zip(b, (x, y) => (x + y) * 0.5).ToArray();

    /// <summary>
    /// Anular pinza (libro p. 91): la pinza se cierra (la boca queda recta) y su ancho se quita en el punto
    /// costado-cintura (<paramref name="cornerPointId"/>), y su largo se lleva por el costado desde ese mismo punto;
    /// el costado se vuelve a trazar recto entre los dos puntos nuevos.
    /// </summary>
    public static ICommand Remove(PatternDocument doc, int pieceId, int dartIndex, int cornerPointId)
    {
        var piece = doc.PieceOf(pieceId);
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        var dart = piece.Darts[dartIndex];
        if (DartGeometry.Problem(doc, piece, dart) is { } problem) throw new ArgumentException(problem);
        var shape = DartGeometry.Shape(doc, piece, dart);
        var (waist, side, waistFromStart, sideFromStart) = CornerEdges(doc, piece, dart, cornerPointId);
        if (doc.Pieces.Any(p => p.Id != pieceId && new[] { waist, side }.Any(l => p.UsesLine(l) || p.UsesInternal(l))))
            throw new ArgumentException("Ese borde es de dos piezas: sepáralas antes de anular la pinza.");
        if (shape.MouthMm >= doc.LineLength(doc.LineOf(waist)) - LineEdits.SameSpotMm)
            throw new ArgumentException("El ancho de la pinza no cabe en la cintura hasta el costado.");
        if (shape.LengthMm >= doc.LineLength(doc.LineOf(side)) - LineEdits.SameSpotMm)
            throw new ArgumentException("El largo de la pinza no cabe en el costado.");

        return new SequenceCommand("Anular pinza",
            d => new ApplyEditCommand("Anular pinza", dd => CloseFlat(dd, pieceId, dart)),
            d => LineEdits.Split(d, waist, waistFromStart, shape.MouthMm),
            d => LineEdits.Split(d, side, sideFromStart, shape.LengthMm),
            d => new ApplyEditCommand("Anular pinza", dd => CutCorner(dd, pieceId, cornerPointId)));
    }

    /// <summary>Las dos líneas del contorno que llegan a la esquina: la de cintura (hacia la pinza) y la del costado.</summary>
    private static (int Waist, int Side, bool WaistFromStart, bool SideFromStart) CornerEdges(PatternDocument doc, PieceEntity piece, Dart dart, int corner)
    {
        var n = piece.Edges.Count;
        int EndOf(int i) => piece.Edges[i].Reversed ? doc.LineOf(piece.Edges[i].LineId).StartPointId : doc.LineOf(piece.Edges[i].LineId).EndPointId;
        var into = Enumerable.Range(0, n).Where(i => EndOf(i) == corner).ToArray();
        if (into.Length != 1 || doc.LineOf(piece.Edges[into[0]].LineId).PointIds.Count(q => q == corner) != 1)
            throw new ArgumentException("Haz clic en la esquina costado-cintura de la pieza.");
        var before = into[0];
        var after = (before + 1) % n;
        var legs = new[] { dart.LegALineId, dart.LegBLineId };
        if (legs.Contains(piece.Edges[before].LineId) || legs.Contains(piece.Edges[after].LineId))
            throw new ArgumentException("Elige la esquina costado-cintura, no una esquina de la pinza.");
        // La cintura es el lado por el que se llega antes a la pinza.
        double Walk(int start, int step)
        {
            var total = 0.0;
            for (int i = start, k = 0; k < n; i = (i + step + n) % n, k++)
            {
                if (legs.Contains(piece.Edges[i].LineId)) return total;
                total += doc.LineLength(doc.LineOf(piece.Edges[i].LineId));
            }
            return double.MaxValue;
        }
        var waistIsBefore = Walk(before, -1) <= Walk(after, 1);
        var (w, sd) = waistIsBefore ? (before, after) : (after, before);
        bool FromStart(int i) => doc.LineOf(piece.Edges[i].LineId).StartPointId == corner;
        return (piece.Edges[w].LineId, piece.Edges[sd].LineId, FromStart(w), FromStart(sd));
    }

    /// <summary>Quita la pinza: las patas y el ápice salen y la boca se une con una recta; fuera sus marcas.</summary>
    private static EditBatch CloseFlat(PatternDocument d, int pieceId, Dart dart)
    {
        var piece = d.PieceOf(pieceId);
        var shape = DartGeometry.Shape(d, piece, dart);
        var ia = piece.EdgeIndexOf(dart.LegALineId);
        var mouthA = d.LineOf(dart.LegALineId).PointIds.Single(q => q != dart.ApexPointId);
        var mouthB = d.LineOf(dart.LegBLineId).PointIds.Single(q => q != dart.ApexPointId);
        var batch = new EditBatch();
        var internals = DropCap(batch, d, piece, dart).Internals;
        var bridge = new LineEntity(batch.NewId(d), [mouthA, mouthB], LineKind.Straight, null);
        batch.AddedLines.Add(bridge);
        batch.RemovedLines.Add(dart.LegALineId);
        batch.RemovedLines.Add(dart.LegBLineId);
        if (!d.Lines.Any(l => l.Id != dart.LegALineId && l.Id != dart.LegBLineId && l.Uses(dart.ApexPointId))) batch.RemovedPoints.Add(dart.ApexPointId);
        var edges = piece.Edges.ToList();
        var seams = piece.SeamMm.ToList();
        var ib = piece.EdgeIndexOf(dart.LegBLineId);
        edges[ia] = new PieceEdge(bridge.Id, false);
        edges.RemoveAt(ib);
        seams.RemoveAt(ib);
        var legs = new[] { dart.LegALineId, dart.LegBLineId };
        var drills = piece.Drills.Where(x => x.Position.DistanceTo(shape.Apex) > 10 + 1e-6).ToArray();
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, seams, piece.Notches.Where(x => !legs.Contains(x.LineId)).ToArray(),
            piece.GrainStart, piece.GrainEnd, internals, drills, piece.Annotations, piece.Darts.Where(x => x != dart).ToArray(), piece.Pleats, piece.Gathers));
        return batch;
    }

    /// <summary>Quita la esquina: los dos trocitos que llegan a ella se cambian por una recta entre sus otros extremos.</summary>
    private static EditBatch CutCorner(PatternDocument d, int pieceId, int corner)
    {
        var piece = d.PieceOf(pieceId);
        var n = piece.Edges.Count;
        int StartOf(int i) => piece.Edges[i].Reversed ? d.LineOf(piece.Edges[i].LineId).EndPointId : d.LineOf(piece.Edges[i].LineId).StartPointId;
        int EndOf(int i) => piece.Edges[i].Reversed ? d.LineOf(piece.Edges[i].LineId).StartPointId : d.LineOf(piece.Edges[i].LineId).EndPointId;
        var before = Enumerable.Range(0, n).Single(i => EndOf(i) == corner);
        var after = (before + 1) % n;
        var batch = new EditBatch();
        var line = new LineEntity(batch.NewId(d), [StartOf(before), EndOf(after)], LineKind.Straight, null);
        batch.AddedLines.Add(line);
        var gone = new[] { piece.Edges[before].LineId, piece.Edges[after].LineId };
        foreach (var g in gone) batch.RemovedLines.Add(g);
        if (!d.Lines.Any(l => !gone.Contains(l.Id) && l.Uses(corner))) batch.RemovedPoints.Add(corner);
        var edges = piece.Edges.ToList();
        var seams = piece.SeamMm.ToList();
        var seam = Math.Max(seams[before], seams[after]);
        edges[before] = new PieceEdge(line.Id, false);
        seams[before] = seam;
        edges.RemoveAt(after);
        seams.RemoveAt(after);
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, seams, piece.Notches.Where(x => !gone.Contains(x.LineId)).ToArray(),
            piece.GrainStart, piece.GrainEnd, piece.Internals, piece.Drills, piece.Annotations, piece.Darts, piece.Pleats, piece.Gathers));
        return batch;
    }

    /// <summary>
    /// Pinza de doble punta o de entalle (libro p. 171–175): un rombo dentro de la pieza, con el eje paralelo al hilo,
    /// el vaciado repartido mitad a cada lado del centro y un vértice arriba y otro abajo. Con marcas, taladro en cada vértice.
    /// </summary>
    public static ICommand Diamond(PatternDocument doc, int pieceId, Vec2 center, double depthMm, double upMm, double downMm, bool marks)
    {
        if (!(depthMm > 0) || !double.IsFinite(depthMm)) throw new ArgumentException("Escribe el vaciado de la pinza (cm).");
        if (!(upMm > MinLengthMm) || !(downMm > MinLengthMm) || !double.IsFinite(upMm) || !double.IsFinite(downMm))
            throw new ArgumentException("Escribe el largo hacia arriba y hacia abajo (cm).");
        var piece = doc.PieceOf(pieceId);
        var corners = DiamondCorners(piece, center, depthMm, upMm, downMm);
        var sew = doc.PieceSewLine(piece);
        if (corners.Any(c => !Polygon.Contains(sew, c))) throw new ArgumentException("La pinza no cabe dentro de la pieza.");
        return new ApplyEditCommand("Pinza de doble punta", d =>
        {
            var pc = d.PieceOf(pieceId);
            var batch = new EditBatch();
            var ids = corners.Select(c =>
            {
                var id = batch.NewId(d);
                batch.AddedPoints.Add((id, c, null));
                return id;
            }).ToArray();
            var lines = Enumerable.Range(0, 4).Select(i => new LineEntity(batch.NewId(d), [ids[i], ids[(i + 1) % 4]], LineKind.Straight, null)).ToArray();
            batch.AddedLines.AddRange(lines);
            var updated = pc.WithInternals([.. pc.Internals, .. lines.Select(l => new InternalLine(l.Id, false))]);
            if (marks) updated = updated.WithDrills([.. pc.Drills, .. corners.Select(c => new Drill(c, DrillDiameterMm))]);
            batch.ReplacedPieces.Add(updated);
            return batch;
        });
    }

    /// <summary>Vértices del rombo: arriba, un lado, abajo y el otro lado.</summary>
    public static Vec2[] DiamondCorners(PieceEntity piece, Vec2 center, double depthMm, double upMm, double downMm)
    {
        var u = (piece.GrainEnd - piece.GrainStart).Normalized();
        if (u.Length < 0.5) u = new Vec2(0, 1);
        if (u.Y < 0 || (Math.Abs(u.Y) < 1e-12 && u.X < 0)) u = u * -1;
        var w = new Vec2(u.Y, -u.X);
        return [center + u * upMm, center + w * (depthMm / 2), center - u * downMm, center - w * (depthMm / 2)];
    }

    /// <summary>
    /// Pinzas de refrenado (libro p. 217–219): <paramref name="count"/> pinzas pequeñas iguales repartidas a partes
    /// iguales por la línea del borde (por ejemplo el escote).
    /// </summary>
    public static ICommand Series(PatternDocument doc, int pieceId, int lineId, int count, double depthMm, double lengthMm, DartAxis axis, bool marks)
    {
        if (count < 1 || count > 20) throw new ArgumentException("Escribe cuántas pinzas (de 1 a 20).");
        if (!(depthMm > 0) || !double.IsFinite(depthMm)) throw new ArgumentException("Escribe la profundidad de cada pinza (cm).");
        if (!(lengthMm > MinLengthMm) || !double.IsFinite(lengthMm)) throw new ArgumentException("La pinza es demasiado corta.");
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(lineId)) throw new ArgumentException("Haz clic en el borde de la pieza.");
        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var length = Polyline.Length(poly);
        if (length / (count + 1) <= depthMm) throw new ArgumentException("No caben tantas pinzas en ese borde.");
        var sew = doc.PieceSewLine(piece);
        // De la última a la primera: al partir la línea, la parte que queda con su número es la del principio.
        var steps = Enumerable.Range(1, count).Reverse().Select<int, Func<PatternDocument, ICommand>>(i =>
        {
            var (at, tangent) = Polyline.AtDistance(poly, length * i / (count + 1));
            var t = tangent.Normalized();
            var normal = new Vec2(-t.Y, t.X);
            var inside = Polygon.Contains(sew, at + normal * 1) ? normal : normal * -1;
            return d => Create(d, pieceId, lineId, at, at + inside * Math.Min(lengthMm, 5), depthMm, lengthMm, 0, DartPress.TowardA, marks, axis);
        }).ToArray();
        return new SequenceCommand("Pinzas de refrenado", steps);
    }

    /// <summary>Comprueba que las pinzas de la pieza son válidas; si no, falla y la operación se deshace.</summary>
    private sealed class CheckDart(int pieceId) : ICommand
    {
        public string Description => "Pinza";

        public void Do(PatternDocument doc)
        {
            var piece = doc.PieceOf(pieceId);
            if (piece.Darts.Count == 0) throw new ArgumentException("No se pudo crear la pinza.");
            foreach (var dart in piece.Darts)
                if (DartGeometry.Problem(doc, piece, dart) is { } problem) throw new ArgumentException(problem);
        }

        public void Undo(PatternDocument doc)
        {
        }
    }
}
