using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Ayudas para partir y unir líneas sin cambiar su forma, su escalado ni sus piezas.</summary>
public static class LineParts
{
    /// <summary>Regla de un punto nuevo a una fracción <paramref name="t"/> entre dos puntos; null si alguno no escala.</summary>
    public static IReadOnlyList<Vec2>? InterpolateGrade(PointEntity a, PointEntity b, double t) =>
        InterpolateGrade(a.Grade, b.Grade, t);

    public static IReadOnlyList<Vec2>? InterpolateGrade(IReadOnlyList<Vec2>? a, IReadOnlyList<Vec2>? b, double t)
    {
        // Un extremo sin regla no se mueve (incrementos 0): el punto nuevo mantiene el escalado del otro, repartido.
        if (a is null && b is null) return null;
        a ??= new Vec2[b!.Count];
        b ??= new Vec2[a.Count];
        if (a.Count != b.Count) return null;
        return a.Select((v, i) => v * (1 - t) + b[i] * t).ToArray();
    }

    /// <summary>
    /// Regla de un punto que se mueve con una parte de la pieza: en cada talla gira alrededor del sitio que le toca al punto de giro en
    /// esa talla (<paramref name="hinge"/>: su regla), como si se hiciera talla a talla.
    /// </summary>
    public static IReadOnlyList<Vec2>? TurnGrade(IReadOnlyList<Vec2>? grade, Affine2 move, IReadOnlyList<Vec2>? hinge)
    {
        if (hinge is null || (grade is not null && grade.Count != hinge.Count)) return grade?.Select(move.Linear).ToArray();
        var turned = hinge.Select((h, i) => (grade is null ? Vec2.Zero : move.Linear(grade[i])) + h - move.Linear(h)).ToArray();
        return grade is null && turned.All(v => v.Length < 1e-9) ? null : turned;
    }

    /// <summary>Media de dos reglas; si una falta, cuenta como que ese punto no se mueve.</summary>
    public static IReadOnlyList<Vec2>? AverageGrade(IReadOnlyList<Vec2>? a, IReadOnlyList<Vec2>? b) => InterpolateGrade(a, b, 0.5);

    /// <summary>Separación máxima entre dos polilíneas (en los dos sentidos).</summary>
    public static double Deviation(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var max = 0.0;
        foreach (var p in a) max = Math.Max(max, Polyline.Closest(b, p).Distance);
        foreach (var p in b) max = Math.Max(max, Polyline.Closest(a, p).Distance);
        return max;
    }

    /// <summary>Regla de un punto tal como quedará tras el lote (los añadidos llevan la suya).</summary>
    public static IReadOnlyList<Vec2>? GradeOf(PatternDocument doc, EditBatch batch, int pointId)
    {
        foreach (var p in batch.AddedPoints) if (p.Id == pointId) return p.Grade;
        return doc.FindPoint(pointId)?.Grade;
    }

    /// <summary>
    /// Añade a la línea (puntos <paramref name="ids"/>, esquinas <paramref name="corners"/>) los puntos
    /// nuevos que hagan falta, sobre <paramref name="target"/>, para que no se separe de ella más de la
    /// tolerancia. Los puntos nuevos se apuntan en el lote con la regla repartida entre sus vecinos.
    /// </summary>
    /// <summary>Cuánto puede separarse de la curva original cada mitad de una línea cortada (mm).</summary>
    public const double CutToleranceMm = 0.5;

    public static (int[] Ids, HashSet<int> Corners) KeepShape(PatternDocument doc, EditBatch batch,
        IReadOnlyList<int> ids, IReadOnlyCollection<int> corners, IReadOnlyList<Vec2> target, double toleranceMm = 0.1)
    {
        var list = ids.ToList();
        var cs = corners.ToHashSet();
        for (var iteration = 0; iteration < 30; iteration++)
        {
            var vertices = list.Select(id => batch.PositionOf(doc, id)).ToArray();
            var shape = LineGeometry.Sample(vertices, cs);
            // Peor sitio: el punto de la forma deseada más lejos de la actual, o al revés.
            Vec2 worst = default;
            var worstDist = 0.0;
            foreach (var p in target)
            {
                var d = Polyline.Closest(shape, p).Distance;
                if (d > worstDist) (worst, worstDist) = (p, d);
            }
            foreach (var p in shape)
            {
                var (_, onTarget, d) = Polyline.Closest(target, p);
                if (d > worstDist) (worst, worstDist) = (onTarget, d);
            }
            if (worstDist <= toleranceMm) break;
            var alongs = LineGeometry.VertexAlongs(vertices, cs);
            var at = Polyline.Closest(shape, worst).Along;
            var k = 0;
            while (k < alongs.Length - 2 && alongs[k + 1] <= at) k++;
            if (vertices[k].DistanceTo(worst) < 0.01 || vertices[k + 1].DistanceTo(worst) < 0.01) break;
            var span = alongs[k + 1] - alongs[k];
            var t = span > 0 ? Math.Clamp((at - alongs[k]) / span, 0, 1) : 0.5;
            var id = batch.NewId(doc);
            batch.AddedPoints.Add((id, worst, InterpolateGrade(GradeOf(doc, batch, list[k]), GradeOf(doc, batch, list[k + 1]), t)));
            list.Insert(k + 1, id);
            cs = cs.Select(c => c > k ? c + 1 : c).ToHashSet();
        }
        return (list.ToArray(), cs);
    }

    /// <summary>Sustituye en la pieza el tramo de una línea partida por sus dos mitades, con su margen y sus piquetes.</summary>
    public static PieceEntity SplitEdge(PieceEntity piece, int lineId, int firstId, int secondId, double firstLengthMm, double lengthMm = 0)
    {
        var edges = new List<PieceEdge>();
        var seams = new List<double>();
        for (var i = 0; i < piece.Edges.Count; i++)
        {
            var e = piece.Edges[i];
            if (e.LineId != lineId)
            {
                edges.Add(e);
                seams.Add(piece.SeamMm[i]);
                continue;
            }
            if (e.Reversed) edges.AddRange([new PieceEdge(secondId, true), new PieceEdge(firstId, true)]);
            else edges.AddRange([new PieceEdge(firstId, false), new PieceEdge(secondId, false)]);
            seams.AddRange([piece.SeamMm[i], piece.SeamMm[i]]);
        }
        var notches = piece.Notches.Select(n => n.LineId != lineId ? n
            : n.AlongMm <= firstLengthMm ? n with { LineId = firstId } : n with { LineId = secondId, AlongMm = n.AlongMm - firstLengthMm }).ToArray();
        return new PieceEntity(piece.Id, piece.Name, edges, seams, notches, piece.GrainStart, piece.GrainEnd, piece.Internals, piece.Drills, piece.Annotations, piece.Darts, piece.Pleats, piece.Gathers,
            SplitTaper(piece.Style, lineId, firstId, secondId, lengthMm > 0 ? firstLengthMm / lengthMm : 0.5));
    }

    /// <summary>El margen en cuña de una línea partida se reparte: la segunda mitad sigue donde acaba la primera.</summary>
    private static SeamStyle SplitTaper(SeamStyle style, int lineId, int firstId, int secondId, double t)
    {
        if (style.MirrorLineId == lineId) style = style with { MirrorLineId = firstId };
        if (style.TaperOf(lineId) is not { } taper) return style;
        var middle = taper.StartMm + (taper.EndMm - taper.StartMm) * t;
        return (style with { Tapers = style.Tapers.Where(x => x.LineId != lineId).ToArray() })
            .With(new SeamTaper(firstId, taper.StartMm, middle)).With(new SeamTaper(secondId, middle, taper.EndMm));
    }

    /// <summary>
    /// Sustituye en la pieza los tramos de las líneas unidas (en el orden de la línea nueva) por un solo
    /// tramo. Deben ser tramos seguidos. El margen es el de la primera línea.
    /// </summary>
    public static PieceEntity MergeEdges(PieceEntity piece, IReadOnlyList<int> lineIds, int newLineId,
        IReadOnlyList<double> lengthsMm, IReadOnlyList<bool> reversedInNew, out bool seamsDiffered)
    {
        var n = piece.Edges.Count;
        var idx = lineIds.Select(piece.EdgeIndexOf).ToArray();
        var notSeguidas = new ArgumentException($"La pieza «{piece.Name}» no tiene esas líneas seguidas.");
        if (idx.Any(i => i < 0) || lineIds.Count >= n + 1) throw notSeguidas;
        var forward = Enumerable.Range(1, idx.Length - 1).All(k => idx[k] == (idx[k - 1] + 1) % n);
        var backward = Enumerable.Range(1, idx.Length - 1).All(k => idx[k] == (idx[k - 1] - 1 + n) % n);
        if (!forward && !backward) throw notSeguidas;

        var seams = idx.Select(i => piece.SeamMm[i]).ToArray();
        seamsDiffered = seams.Any(s => Math.Abs(s - seams[0]) > 1e-9);
        var newEdge = new PieceEdge(newLineId, piece.Edges[idx[0]].Reversed ^ reversedInNew[0]);
        var first = forward ? idx[0] : idx[^1];
        var group = idx.ToHashSet();
        var edges = new List<PieceEdge>();
        var newSeams = new List<double>();
        for (var k = 0; k < n; k++)
        {
            if (k == first)
            {
                edges.Add(newEdge);
                newSeams.Add(seams[0]);
            }
            else if (!group.Contains(k))
            {
                edges.Add(piece.Edges[k]);
                newSeams.Add(piece.SeamMm[k]);
            }
        }
        var offsets = new double[lineIds.Count];
        for (var k = 1; k < offsets.Length; k++) offsets[k] = offsets[k - 1] + lengthsMm[k - 1];
        var notches = piece.Notches.Select(nt =>
        {
            var k = lineIds.ToList().IndexOf(nt.LineId);
            if (k < 0) return nt;
            var along = reversedInNew[k] ? lengthsMm[k] - nt.AlongMm : nt.AlongMm;
            var at = offsets[k] + along;
            // Una esquina que queda dentro de la línea unida ya no es esquina: el piquete pasa a ser normal.
            var stillCorner = at < 0.5 || at > offsets[^1] + lengthsMm[^1] - 0.5;
            return nt with { LineId = newLineId, AlongMm = at, Bisector = nt.Bisector && stillCorner, AngleDeg = reversedInNew[k] ? -nt.AngleDeg : nt.AngleDeg };
        }).ToArray();
        return new PieceEntity(piece.Id, piece.Name, edges, newSeams, notches, piece.GrainStart, piece.GrainEnd, piece.Internals, piece.Drills, piece.Annotations, piece.Darts, piece.Pleats, piece.Gathers);
    }

    /// <summary>La interna partida en dos pasa a ser dos internas (del mismo tipo).</summary>
    public static PieceEntity SplitInternal(PieceEntity piece, int lineId, int secondId) =>
        piece.WithInternals(piece.Internals.SelectMany(i => i.LineId == lineId ? new[] { i, i with { LineId = secondId } } : [i]).ToArray());

    /// <summary>Las internas unidas pasan a ser una sola (la de la primera línea).</summary>
    public static PieceEntity MergeInternals(PieceEntity piece, IReadOnlyList<int> lineIds, int newLineId)
    {
        var first = piece.Internals.First(i => lineIds.Contains(i.LineId));
        var rest = piece.Internals.Where(i => !lineIds.Contains(i.LineId)).ToList();
        rest.Insert(Math.Min(piece.Internals.ToList().IndexOf(first), rest.Count), first with { LineId = newLineId });
        return piece.WithInternals(rest);
    }
}
