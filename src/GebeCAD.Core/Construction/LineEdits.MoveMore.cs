using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.30: con ancla, dos líneas a la vez, girar sobre cualquier sitio, por distancia, fijar y girar y paralela a los ejes.</summary>
public static partial class LineEdits
{
    /// <summary>Traslada varias líneas lo mismo (dos bordes de dos piezas: lo que gana una lo pierde la otra).</summary>
    public static ApplyEditCommand TranslateMany(PatternDocument doc, IReadOnlyList<int> lineIds, Vec2 delta)
    {
        if (!delta.IsFinite || delta.Length <= SameSpotMm) throw new ArgumentException("Indica cuánto mover la línea.");
        foreach (var id in lineIds) doc.LineOf(id);
        return new ApplyEditCommand(lineIds.Count == 1 ? "Mover línea" : "Mover líneas", d =>
        {
            var batch = new EditBatch();
            foreach (var id in lineIds.SelectMany(l => d.LineOf(l).PointIds).Distinct()) batch.MovedPoints[id] = d.PointOf(id).Position + delta;
            return batch;
        });
    }

    /// <summary>Desplaza varias líneas en paralelo hacia el mismo lado: el de <paramref name="sideHint"/> respecto a la primera.</summary>
    public static ICommand MoveParallelMany(PatternDocument doc, IReadOnlyList<int> lineIds, double distanceMm, Vec2 sideHint)
    {
        var first = doc.LinePolyline(doc.LineOf(lineIds[0]));
        if (lineIds.Count == 1) return MoveParallel(doc, lineIds[0], distanceMm, sideHint);
        var near = Polyline.Closest(first, sideHint);
        var tangent = Polyline.AtDistance(first, near.Along).Tangent;
        var way = new Vec2(-tangent.Y, tangent.X) * Construct.SideSign(first, sideHint);
        return new SequenceCommand("Mover paralelas", [.. lineIds.Select((id, i) => (Func<PatternDocument, ICommand>)(d =>
        {
            if (i == 0) return MoveParallel(d, id, distanceMm, sideHint);
            var poly = d.LinePolyline(d.LineOf(id));
            return MoveParallel(d, id, distanceMm, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point + way * 0.1);
        }))]);
    }

    /// <summary>
    /// Mueve la línea sin cambiar su largo ni su forma, y las vecinas la acompañan conservando su curva: enteras o solo los
    /// <paramref name="blendMm"/> más cercanos (el resto queda quieto, «anclado»).
    /// </summary>
    public static ICommand MoveAnchored(PatternDocument doc, int lineId, Vec2 delta, double? blendMm)
    {
        if (!delta.IsFinite || delta.Length <= SameSpotMm) throw new ArgumentException("Indica cuánto mover la línea.");
        if (blendMm is double b && (!double.IsFinite(b) || b <= SameSpotMm)) throw new ArgumentException("El tramo de las vecinas que cambia debe ser mayor que 0.");
        var line = doc.LineOf(lineId);
        (int LineId, bool AtStart)[] neighbours = [.. new[] { line.StartPointId, line.EndPointId }.Distinct()
            .SelectMany(p => doc.Lines.Where(l => l.Id != lineId && (l.StartPointId == p || l.EndPointId == p)).Select(l => (l.Id, l.StartPointId == p)))];
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (blendMm is double blend)
            foreach (var (id, atStart) in neighbours)
                steps.Add(d =>
                {
                    var length = d.LineLength(d.LineOf(id));
                    var along = atStart ? blend : length - blend;
                    var there = LineGeometry.VertexAlongs(d.LineVertices(d.LineOf(id)), d.LineOf(id).Corners);
                    return along <= SameSpotMm || along >= length - SameSpotMm || there.Any(a => Math.Abs(a - along) <= SameSpotMm)
                        ? new ApplyEditCommand("", _ => new EditBatch()) : InsertPoint(d, id, along);
                });
        steps.Add(d => new ApplyEditCommand("Mover línea con ancla", dd =>
        {
            var weights = new Dictionary<int, double>();
            foreach (var (id, atStart) in neighbours)
            {
                var nb = dd.LineOf(id);
                var alongs = LineGeometry.VertexAlongs(dd.LineVertices(nb), nb.Corners);
                var reach = Math.Min(blendMm ?? alongs[^1], alongs[^1]);
                for (var i = 0; i < alongs.Length; i++)
                {
                    var far = atStart ? alongs[i] : alongs[^1] - alongs[i];
                    var w = Math.Clamp(1 - far / reach, 0, 1);
                    if (w > 1e-9) weights[nb.PointIds[i]] = Math.Max(w, weights.GetValueOrDefault(nb.PointIds[i]));
                }
            }
            foreach (var id in dd.LineOf(lineId).PointIds) weights[id] = 1;
            var batch = new EditBatch();
            foreach (var (id, w) in weights) batch.MovedPoints[id] = dd.PointOf(id).Position + delta * w;
            return batch;
        }));
        return steps.Count == 1 ? steps[0](doc) : new SequenceCommand("Mover línea con ancla", [.. steps]);
    }

    /// <summary>Gira la línea alrededor de cualquier sitio (grados, positivo antihorario).</summary>
    public static ApplyEditCommand RotateAbout(PatternDocument doc, int lineId, Vec2 pivot, double angleDegrees) =>
        SetAndRotate(doc, lineId, pivot, pivot, angleDegrees);

    /// <summary>Lleva el sitio <paramref name="from"/> de la línea sobre <paramref name="to"/> y la gira alrededor de él.</summary>
    public static ApplyEditCommand SetAndRotate(PatternDocument doc, int lineId, Vec2 from, Vec2 to, double angleDegrees)
    {
        if (!from.IsFinite || !to.IsFinite || !double.IsFinite(angleDegrees)) throw new ArgumentException("El valor no es válido.");
        if (from.DistanceTo(to) <= SameSpotMm && Math.Abs(Math.IEEERemainder(angleDegrees, 360)) < 1e-9)
            throw new ArgumentException("Indica un ángulo distinto de 0°.");
        doc.LineOf(lineId);
        return new ApplyEditCommand(from == to ? "Girar línea" : "Fijar y girar", d =>
        {
            var f = Affine2.Translation(to - from).Then(Affine2.Rotation(to, angleDegrees * Math.PI / 180));
            var batch = new EditBatch();
            foreach (var id in d.LineOf(lineId).PointIds.Distinct())
                if (d.PointOf(id).Position is var p && f.Apply(p) is var q && p.DistanceTo(q) > 1e-9) batch.MovedPoints[id] = q;
            return batch;
        });
    }

    /// <summary>Grados que hay que girar para que ese sitio se separe esa distancia (en línea recta) de donde estaba.</summary>
    public static double AngleForDistance(Vec2 pivot, Vec2 reference, double distanceMm)
    {
        var r = pivot.DistanceTo(reference);
        if (r <= SameSpotMm) throw new ArgumentException("El sitio que se mueve no puede ser el mismo que el eje.");
        if (!double.IsFinite(distanceMm) || Math.Abs(distanceMm) > 2 * r) throw new ArgumentException("Girando, ese sitio no puede separarse tanto.");
        return 2 * Math.Asin(distanceMm / (2 * r)) * 180 / Math.PI;
    }

    /// <summary>
    /// Deja una recta horizontal o vertical girándola sobre un extremo; con <paramref name="shiftMm"/>, además la desplaza en
    /// paralelo (positivo, hacia fuera de la pieza).
    /// </summary>
    public static ICommand MakeParallelToAxis(PatternDocument doc, int lineId, bool horizontal, bool pivotAtStart, double shiftMm)
    {
        var line = doc.LineOf(lineId);
        if (line.PointIds.Count != 2) throw new ArgumentException("Hacer paralela solo funciona con rectas.");
        var v = doc.LineVertices(line);
        var dir = pivotAtStart ? v[1] - v[0] : v[0] - v[1];
        var angle = Math.IEEERemainder((horizontal ? 0 : Math.PI / 2) - Math.Atan2(dir.Y, dir.X), Math.PI) * 180 / Math.PI;
        var turned = Math.Abs(angle) > 1e-7;
        if (!turned && Math.Abs(shiftMm) <= SameSpotMm) throw new ArgumentException(horizontal ? "La línea ya es horizontal." : "La línea ya es vertical.");
        return ThenShift(turned ? Rotate(doc, lineId, pivotAtStart, angle) : null, lineId, shiftMm);
    }

    /// <summary>Como <see cref="MakeParallel"/>, y además la desplaza en paralelo (positivo, hacia fuera de la pieza).</summary>
    public static ICommand MakeParallelAndShift(PatternDocument doc, int referenceLineId, int lineId, bool pivotAtStart, double shiftMm) =>
        ThenShift(MakeParallel(doc, referenceLineId, lineId, pivotAtStart), lineId, shiftMm);

    private static ICommand ThenShift(ICommand? turn, int lineId, double shiftMm)
    {
        if (!double.IsFinite(shiftMm)) throw new ArgumentException("El valor no es válido.");
        if (turn is not null && Math.Abs(shiftMm) <= SameSpotMm) return turn;
        ICommand Shift(PatternDocument d)
        {
            var v = d.LineVertices(d.LineOf(lineId));
            var u = (v[1] - v[0]).Normalized();
            var side = new Vec2(-u.Y, u.X) * (LineRecut.OutwardSign(d, lineId) * Math.Sign(shiftMm));
            return MoveParallel(d, lineId, Math.Abs(shiftMm), (v[0] + v[1]) * 0.5 + side);
        }
        return turn is null ? new SequenceCommand("Mover paralela", Shift) : new SequenceCommand("Hacer paralela", _ => turn, Shift);
    }
}
