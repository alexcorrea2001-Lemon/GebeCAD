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

    /// <summary>Distancia del taladro de pinza al ápice (mm) y su diámetro.</summary>
    public const double DrillFromApexMm = 10;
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
        if (s1 <= LineEdits.SameSpotMm || s2 >= length - LineEdits.SameSpotMm) throw new ArgumentException("La boca no cabe en ese tramo.");

        var center = Polyline.AtDistance(poly, s).Point;
        var toward = apexClick - center;
        if (toward.Length < 1) throw new ArgumentException("Haz clic en el ápice, dentro de la pieza.");
        var reach = lengthMm ?? toward.Length;
        var final = reach - backoffMm;
        if (!double.IsFinite(final) || final <= MinLengthMm) throw new ArgumentException("La pinza es demasiado corta.");
        var apex = center + toward * (final / toward.Length);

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
            notches, piece.GrainStart, piece.GrainEnd, piece.Internals, piece.Drills, piece.Annotations, darts, piece.Pleats, piece.Gathers));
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
            d => new ApplyEditCommand("Ajustar pinza", _ =>
            {
                var batch = new EditBatch();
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

        var edges = piece.Edges.ToList();
        var seams = piece.SeamMm.ToList();
        edges.RemoveAt(index);
        edges.InsertRange(index, [new PieceEdge(legA.Id, false), new PieceEdge(legB.Id, false)]);
        seams.Insert(index, seams[index]);
        var notches = piece.Notches.Where(n => n.LineId != mouthLineId).ToList();
        var drills = piece.Drills.ToList();
        if (marks)
        {
            var (pa, pb) = (d.PointOf(a).Position, d.PointOf(b).Position);
            notches.Add(new Notch(legA.Id, 0));
            notches.Add(new Notch(legB.Id, apex.DistanceTo(pb)));
            var toMouth = (pa + pb) * 0.5 - apex;
            drills.Add(new Drill(apex + toMouth * (DrillFromApexMm / toMouth.Length), DrillDiameterMm));
        }
        batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name, edges, seams, notches, piece.GrainStart, piece.GrainEnd,
            piece.Internals, drills, piece.Annotations, [.. piece.Darts, new Dart(apexId, legA.Id, legB.Id, press)], piece.Pleats, piece.Gathers));
        return batch;
    }

    public static ICommand Cap(PatternDocument doc, int pieceId, int dartIndex) => throw new NotImplementedException();

    public static ICommand Remove(PatternDocument doc, int pieceId, int dartIndex, int cornerPointId) => throw new NotImplementedException();

    public static ICommand Diamond(PatternDocument doc, int pieceId, Vec2 center, double depthMm, double upMm, double downMm, bool marks) =>
        throw new NotImplementedException();

    public static ICommand Series(PatternDocument doc, int pieceId, int lineId, int count, double depthMm, double lengthMm, DartAxis axis, bool marks) =>
        throw new NotImplementedException();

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
