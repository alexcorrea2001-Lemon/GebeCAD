using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Colocar piezas: mover, girar, invertir, colocar y girar, realinear hilo. Si la pieza comparte líneas
/// o puntos con otra cosa (el trazo del que salió u otra pieza), se separa sola: pasa a tener su propio
/// dibujo y lo demás se queda donde estaba.
/// </summary>
public static class PieceMoves
{
    /// <summary>Transformación afín: p ↦ L·p + T (L = giro y/o simetría).</summary>
    public readonly record struct Affine(double A, double B, double C, double D, Vec2 T)
    {
        public Vec2 Apply(Vec2 p) => Linear(p) + T;
        public Vec2 Linear(Vec2 v) => new(A * v.X + B * v.Y, C * v.X + D * v.Y);

        public static Affine Translation(Vec2 d) => new(1, 0, 0, 1, d);

        public static Affine Rotation(double radians, Vec2 pivot)
        {
            var (s, c) = Math.SinCos(radians);
            var r = new Affine(c, -s, s, c, Vec2.Zero);
            return r with { T = pivot - r.Linear(pivot) };
        }

        public static Affine Mirror(bool horizontal, bool vertical, Vec2 center)
        {
            var m = new Affine(horizontal ? -1 : 1, 0, 0, vertical ? -1 : 1, Vec2.Zero);
            return m with { T = center - m.Linear(center) };
        }
    }

    public static ApplyEditCommand Move(PatternDocument doc, int pieceId, Vec2 delta)
    {
        if (!delta.IsFinite || delta.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Indica cuánto mover la pieza.");
        doc.PieceOf(pieceId);
        return Transform("Mover pieza", pieceId, _ => Affine.Translation(delta));
    }

    /// <summary>
    /// Giro (grados, positivo = antihorario) para que un hilo que está a <paramref name="grainDeg"/> de la horizontal
    /// quede a <paramref name="targetDeg"/>. Siempre el más corto (entre −180° y 180°).
    /// </summary>
    public static double TurnToGrain(double grainDeg, double targetDeg)
    {
        var d = Math.IEEERemainder(targetDeg - grainDeg, 360);
        if (d <= -180 + 1e-12) d += 360;
        return Math.Abs(d) < 1e-9 ? 0 : d;
    }

    /// <summary>Giro en palabras: «15° en sentido antihorario», «30,5° en sentido horario».</summary>
    public static string DescribeTurn(double degrees)
    {
        var a = Math.Abs(degrees).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));
        if (Math.Abs(degrees) < 0.05) return "0°";
        return $"{a}° en sentido {(degrees > 0 ? "antihorario" : "horario")}";
    }

    /// <summary>Gira la pieza alrededor de <paramref name="pivot"/>; positivo = sentido antihorario.</summary>
    public static ApplyEditCommand Rotate(PatternDocument doc, int pieceId, double angleDegrees, Vec2 pivot)
    {
        if (!double.IsFinite(angleDegrees) || Math.Abs(Math.IEEERemainder(angleDegrees, 360)) < 1e-9)
            throw new ArgumentException("Indica un ángulo distinto de 0°.");
        doc.PieceOf(pieceId);
        return Transform("Girar pieza", pieceId, _ => Affine.Rotation(angleDegrees * Math.PI / 180, pivot));
    }

    /// <summary>Invierte la pieza respecto a su centro: izquierda ↔ derecha, arriba ↔ abajo o las dos.</summary>
    public static ApplyEditCommand Flip(PatternDocument doc, int pieceId, bool horizontal, bool vertical)
    {
        if (!horizontal && !vertical) throw new ArgumentException("Elige cómo invertir la pieza: izquierda ↔ derecha, arriba ↔ abajo o las dos.");
        doc.PieceOf(pieceId);
        return Transform("Invertir pieza", pieceId, d => Affine.Mirror(horizontal, vertical, Center(d, pieceId)));
    }

    /// <summary>Gira la pieza lo mínimo para dejar su hilo vertical (u horizontal).</summary>
    public static ApplyEditCommand AlignGrain(PatternDocument doc, int pieceId, bool horizontal)
    {
        var piece = doc.PieceOf(pieceId);
        var angle = GrainCorrection(piece, horizontal);
        if (Math.Abs(angle) < 1e-9) throw new ArgumentException(horizontal ? "El hilo ya está horizontal." : "El hilo ya está vertical.");
        return Transform("Realinear hilo", pieceId, d =>
        {
            var p = d.PieceOf(pieceId);
            return Affine.Rotation(GrainCorrection(p, horizontal), (p.GrainStart + p.GrainEnd) * 0.5);
        });
    }

    private static double GrainCorrection(PieceEntity piece, bool horizontal)
    {
        var g = piece.GrainEnd - piece.GrainStart;
        var target = horizontal ? 0 : Math.PI / 2;
        // El hilo no tiene sentido: se elige el giro más pequeño (a ±90°).
        return Math.IEEERemainder(target - Math.Atan2(g.Y, g.X), Math.PI);
    }

    /// <summary>
    /// Colocar y girar: lleva la pieza para que su punto coincida con el de destino y su línea (desde ese
    /// punto) quede en la dirección de la línea de destino (desde el suyo).
    /// </summary>
    public static ApplyEditCommand PlaceOnto(PatternDocument doc, int pieceId, int fromPointId, int fromLineId, int toPointId, int toLineId)
    {
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(fromLineId) && !piece.UsesInternal(fromLineId)) throw new ArgumentException("La primera línea tiene que ser de la pieza que se mueve.");
        var from = Direction(doc, fromPointId, fromLineId);
        var to = Direction(doc, toPointId, toLineId);
        var a = doc.PointOf(fromPointId).Position;
        var b = doc.PointOf(toPointId).Position;
        var angle = Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X);
        return Transform("Colocar y girar", pieceId, _ =>
        {
            var r = Affine.Rotation(angle, a);
            return r with { T = r.T + (b - a) };
        });
    }

    /// <summary>
    /// Casar bordes (#52): lleva la pieza, sin deformarla, hasta que su borde <paramref name="lineId"/> quede sobre el
    /// borde <paramref name="targetLineId"/> de otra pieza, extremo con extremo y por fuera de ella (no encima). Si los
    /// bordes no miden lo mismo, coinciden por el extremo del destino más cercano a <paramref name="near"/> y la diferencia queda en el otro.
    /// </summary>
    public static ApplyEditCommand MatchEdge(PatternDocument doc, int pieceId, int lineId, int targetLineId, Vec2? near = null)
    {
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(lineId)) throw new ArgumentException("Haz clic primero en un borde de la pieza que se mueve.");
        if (piece.UsesLine(targetLineId) || piece.UsesInternal(targetLineId)) throw new ArgumentException("El segundo borde tiene que ser de otra pieza.");
        var target = doc.Pieces.FirstOrDefault(p => p.UsesLine(targetLineId)) ?? throw new ArgumentException("El segundo borde tiene que ser de otra pieza.");
        var pm = doc.LinePolyline(doc.LineOf(lineId));
        var pt = doc.LinePolyline(doc.LineOf(targetLineId));
        var (t0, t1) = near is { } n && n.DistanceTo(pt[^1]) < n.DistanceTo(pt[0]) ? (pt[^1], pt[0]) : (pt[0], pt[^1]);
        if (pm[0].DistanceTo(pm[^1]) < 1 || t0.DistanceTo(t1) < 1) throw new ArgumentException("Elige bordes con sus dos extremos separados.");
        var fixedSide = Side(t0, t1, Center(doc, target.Id));
        var center = Center(doc, pieceId);

        static Affine Fit(Vec2 a0, Vec2 a1, Vec2 b0, Vec2 b1)
        {
            var angle = Math.Atan2(b1.Y - b0.Y, b1.X - b0.X) - Math.Atan2(a1.Y - a0.Y, a1.X - a0.X);
            var r = Affine.Rotation(angle, a0);
            return r with { T = r.T + (b0 - a0) };
        }
        // Las dos formas de encarar el borde: la que deja la pieza al otro lado de la que está quieta.
        var options = new[] { Fit(pm[0], pm[^1], t0, t1), Fit(pm[^1], pm[0], t0, t1) };
        var chosen = options.FirstOrDefault(o => Side(t0, t1, o.Apply(center)) * fixedSide < 0, options[0]);
        return Transform("Casar bordes", pieceId, _ => chosen);
    }

    private static double Side(Vec2 a, Vec2 b, Vec2 p) => Math.Sign((b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X));

    /// <summary>Dirección de la línea saliendo del punto (que tiene que ser uno de sus extremos o estar en ella).</summary>
    private static Vec2 Direction(PatternDocument doc, int pointId, int lineId)
    {
        var line = doc.LineOf(lineId);
        var p = doc.PointOf(pointId).Position;
        var poly = doc.LinePolyline(line);
        var (along, _, distance) = Polyline.Closest(poly, p);
        if (distance > LineEdits.SameSpotMm) throw new ArgumentException("El punto tiene que estar en su línea.");
        var length = Polyline.Length(poly);
        var (_, t) = Polyline.AtDistance(poly, along);
        // Desde el punto hacia la parte más larga de la línea.
        return along <= length / 2 ? t : t * -1;
    }

    /// <summary>Centro del contorno de costura de la pieza.</summary>
    public static Vec2 Center(PatternDocument doc, int pieceId)
    {
        var sew = doc.PieceSewLine(doc.PieceOf(pieceId));
        return new Vec2((sew.Min(p => p.X) + sew.Max(p => p.X)) / 2, (sew.Min(p => p.Y) + sew.Max(p => p.Y)) / 2);
    }

    internal static ApplyEditCommand Transform(string description, int pieceId, Func<PatternDocument, Affine> make, bool evenAnchored = false) =>
        new(description, d =>
        {
            var f = make(d);
            var piece = d.PieceOf(pieceId);
            if (!evenAnchored && d.IsAnchored(pieceId)) throw new ArgumentException($"«{piece.Name}» está anclada: suéltala con «Anclar pieza» para moverla.");
            var lineIds = piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).ToHashSet();
            var lines = lineIds.Select(d.LineOf).ToArray();
            var pointIds = lines.SelectMany(l => l.PointIds).ToHashSet();
            var shared = d.Pieces.Any(p => p.Id != pieceId && lineIds.Any(id => p.UsesLine(id) || p.UsesInternal(id)))
                || d.Lines.Any(l => !lineIds.Contains(l.Id) && l.PointIds.Any(pointIds.Contains));
            var batch = new EditBatch();
            batch.Poses[pieceId] = d.PoseOf(pieceId).Then(new Affine2(f.A, f.B, f.C, f.D, f.T));
            if (d.ShrinkOf(pieceId) is { } shrunk) batch.Shrinks[pieceId] = shrunk.Then(new Affine2(f.A, f.B, f.C, f.D, Vec2.Zero)) with { T = Vec2.Zero };
            // Un piquete en el cruce con una línea que no es de la pieza deja de seguirla: la pieza se va y la línea se queda.
            Notch Settle(Notch n) => n.CrossLineId == 0 || lineIds.Contains(n.CrossLineId) ? n : n with { CrossLineId = 0 };
            IReadOnlyList<Vec2>? Grade(PointEntity p) => p.Grade?.Select(f.Linear).ToArray();
            if (!shared)
            {
                foreach (var id in pointIds)
                {
                    var p = d.PointOf(id);
                    batch.MovedPoints[id] = f.Apply(p.Position);
                    if (p.Grade is not null) batch.Regraded[id] = Grade(p);
                    batch.Turned[id] = (id, f.Linear);
                }
                foreach (var id in d.MarksOf(piece)) batch.MovedPoints[id] = f.Apply(d.PointOf(id).Position);
                var (drills, notes) = piece.MarksMoved(f.Apply, f.Linear);
                batch.ReplacedPieces.Add(piece.WithNotches(piece.Notches.Select(Settle).ToArray()).WithGrain(f.Apply(piece.GrainStart), f.Apply(piece.GrainEnd)).WithDrills(drills).WithAnnotations(notes));
                return batch;
            }
            // Se separa. Si cuelga de un trazo (líneas sueltas que tocan sus puntos), copia todo su dibujo ya colocado
            // y el trazo se queda donde estaba. Si solo comparte líneas con otra pieza (pieza espejo), copia solo eso y
            // lo demás se mueve con ella: no deja dibujo suelto atrás.
            bool InAnyPiece(int lineId) => d.Pieces.Any(p => p.UsesLine(lineId) || p.UsesInternal(lineId));
            var fromTrace = d.Lines.Any(l => !lineIds.Contains(l.Id) && !InAnyPiece(l.Id) && l.PointIds.Any(pointIds.Contains));
            var copyLines = fromTrace ? lineIds
                : lineIds.Where(id => d.Pieces.Any(p => p.Id != pieceId && (p.UsesLine(id) || p.UsesInternal(id)))).ToHashSet();
            var copyPoints = fromTrace ? pointIds
                : pointIds.Where(id => d.Lines.Any(l => (!lineIds.Contains(l.Id) || copyLines.Contains(l.Id)) && l.Uses(id))).ToHashSet();
            var pointMap = new Dictionary<int, int>();
            foreach (var id in pointIds)
            {
                var p = d.PointOf(id);
                if (!copyPoints.Contains(id))
                {
                    batch.MovedPoints[id] = f.Apply(p.Position);
                    if (p.Grade is not null) batch.Regraded[id] = Grade(p);
                    batch.Turned[id] = (id, f.Linear);
                    continue;
                }
                var newId = batch.NewId(d);
                pointMap[id] = newId;
                batch.AddedPoints.Add((newId, f.Apply(p.Position), Grade(p)));
                batch.PointInfos[newId] = d.InfoOfPoint(id);
                batch.Turned[newId] = (id, f.Linear);
            }
            var lineMap = new Dictionary<int, int>();
            foreach (var l in lines)
            {
                var ids = l.PointIds.Select(x => pointMap.GetValueOrDefault(x, x)).ToArray();
                if (!copyLines.Contains(l.Id))
                {
                    if (!ids.SequenceEqual(l.PointIds)) batch.ReplacedLines.Add(l.WithPoints(ids, l.Corners));
                    continue;
                }
                var newId = batch.NewId(d);
                lineMap[l.Id] = newId;
                batch.AddedLines.Add(new LineEntity(newId, ids, l.Kind, l.Corners, l.Name, l.Label));
            }
            foreach (var id in batch.PointInfos.Keys.ToArray()) batch.PointInfos[id] = batch.PointInfos[id].Copied(lineMap);
            foreach (var id in d.MarksOf(piece)) batch.MovedPoints[id] = f.Apply(d.PointOf(id).Position);
            var (movedDrills, movedNotes) = piece.MarksMoved(f.Apply, f.Linear);
            batch.ReplacedPieces.Add(new PieceEntity(piece.Id, piece.Name,
                piece.Edges.Select(e => e with { LineId = lineMap.GetValueOrDefault(e.LineId, e.LineId) }).ToArray(), piece.SeamMm,
                piece.Notches.Select(Settle).Select(n => n with
                {
                    LineId = lineMap.GetValueOrDefault(n.LineId, n.LineId),
                    CrossLineId = lineMap.GetValueOrDefault(n.CrossLineId, n.CrossLineId),
                }).ToArray(),
                f.Apply(piece.GrainStart), f.Apply(piece.GrainEnd),
                piece.Internals.Select(i => i with { LineId = lineMap.GetValueOrDefault(i.LineId, i.LineId) }).ToArray(), movedDrills, movedNotes,
                piece.Darts.Select(dt => dt with
                {
                    ApexPointId = pointMap.GetValueOrDefault(dt.ApexPointId, dt.ApexPointId),
                    LegALineId = lineMap.GetValueOrDefault(dt.LegALineId, dt.LegALineId),
                    LegBLineId = lineMap.GetValueOrDefault(dt.LegBLineId, dt.LegBLineId),
                }).ToArray(),
                piece.Pleats.Select(pl => pl with { LineIds = pl.LineIds.Select(l => lineMap.GetValueOrDefault(l, l)).ToArray() }).ToArray(),
                piece.Gathers.Select(g => g with
                {
                    StartPointId = pointMap.GetValueOrDefault(g.StartPointId, g.StartPointId),
                    EndPointId = pointMap.GetValueOrDefault(g.EndPointId, g.EndPointId),
                    BastingLineIds = g.BastingLineIds.Select(l => lineMap.GetValueOrDefault(l, l)).ToArray(),
                }).ToArray(), piece.Style.Mapped(id => pointMap.GetValueOrDefault(id, id), id => lineMap.GetValueOrDefault(id, id))));
            return batch;
        });
}
