using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Letras de los puntos que cambian el escalado (0.54): A, la media de los dos de los lados; P y X, a la misma distancia del anterior o del siguiente
/// en todas las tallas. «Anterior» y «siguiente», en el sentido de las agujas del reloj, como al digitalizar.
/// </summary>
public sealed partial class PatternDocument
{
    /// <summary>Cuánto se mueve en cada talla cada punto que lleva una de esas letras. Se calcula al pedirlo.</summary>
    private Dictionary<int, Vec2[]>? lettered;

    /// <summary>Lo que se mueve ese punto en cada talla por su letra, o null si no la lleva o no le toca.</summary>
    public IReadOnlyList<Vec2>? LetterTotals(int pointId)
    {
        if (pointInfos.IsEmpty) return null;
        lettered ??= FindLettered();
        return lettered.GetValueOrDefault(pointId);
    }

    private Dictionary<int, Vec2[]> FindLettered()
    {
        var result = new Dictionary<int, Vec2[]>();
        var marked = pointInfos.Where(x => x.Value.Attributes.AsSpan().ContainsAny('A', 'P', 'X') && FindPoint(x.Key) is not null).Select(x => x.Key).ToArray();
        if (marked.Length == 0 || Sizes.StepCount == 0) return result;
        var paths = new List<(IReadOnlyList<int> Ids, bool Closed)>();
        var ends = lines.SelectMany(l => new[] { l.StartPointId, l.EndPointId }).ToHashSet();
        foreach (var piece in pieces)
        {
            var ring = piece.Edges.SelectMany(e => FindLine(e.LineId) is { } l ? (e.Reversed ? l.PointIds.Reverse() : l.PointIds).SkipLast(1) : []).ToList();
            if (Polygon.SignedArea([.. ring.Select(id => PointOf(id).Position)]) > 0) ring.Reverse();
            paths.Add((ring, true));
        }
        paths.AddRange(lines.Select(l => (l.PointIds, false)));

        var busy = new HashSet<int>();
        bool Has(int id, char letter) => InfoOfPoint(id).Attributes.Contains(letter);
        // Escala por su cuenta: tiene regla y no la A, que manda sobre ella.
        bool Ruled(int id) => PointOf(id).Grade is { } g && g.Count == Sizes.StepCount && !Has(id, 'A');
        Vec2[] Of(int id)
        {
            if (result.TryGetValue(id, out var done)) return done;
            if (marked.Contains(id) && busy.Add(id))
            {
                var made = Lettered(id);
                busy.Remove(id);
                if (made is not null) return result[id] = made;
            }
            return PointOf(id).Grade is { } g && g.Count == Sizes.StepCount ? Grading.ToTotals(g, Sizes) : new Vec2[Sizes.Count];
        }
        Vec2[]? Lettered(int id)
        {
            foreach (var (ids, closed) in paths)
            {
                var at = -1;
                for (var i = 0; i < ids.Count && at < 0; i++) if (ids[i] == id) at = i;
                if (at < 0) continue;
                // El primero en esa dirección que cumpla; en una línea abierta, como mucho la punta.
                int? Toward(int step, Func<int, bool> wanted)
                {
                    int? last = null;
                    for (var k = 1; k < ids.Count; k++)
                    {
                        var i = at + step * k;
                        if (!closed && (i < 0 || i >= ids.Count)) return last;
                        var next = ids[(i % ids.Count + ids.Count) % ids.Count];
                        if (next == id) return null;
                        if (wanted(next)) return next;
                        if (!closed) last = next;
                    }
                    return closed ? null : last;
                }
                if (Has(id, 'A'))
                {
                    var (a, b) = (Toward(-1, Ruled), Toward(1, Ruled));
                    if (a is not int one || b is not int two) return null;
                    var (ta, tb) = (Of(one), Of(two));
                    return [.. ta.Select((t, k) => (t + tb[k]) * 0.5)];
                }
                if (PointOf(id).Grade is not null) return null; // ya escala: la letra no cuenta
                var way = Has(id, 'P') ? -1 : 1;
                if (Toward(way, _ => true) is not int near || Toward(-way, i => Ruled(i) || ends.Contains(i)) is not int far || near == far) return null;
                var (p, q, f) = (PointOf(id).Position, PointOf(near).Position, PointOf(far).Position);
                var (tq, tf) = (Of(near), Of(far));
                return [.. Enumerable.Range(0, Sizes.Count).Select(k =>
                {
                    // Va con el de al lado, y gira lo que gira el tramo: así sigue sobre la línea.
                    var (from, to) = (f - q, f + tf[k] - (q + tq[k]));
                    var turn = from.Length < 1e-9 || to.Length < 1e-9 ? 0 : Math.Atan2(from.Cross(to), from.Dot(to));
                    return q + tq[k] + Affine2.Rotation(Vec2.Zero, turn).Linear(p - q) - p;
                })];
            }
            return null;
        }
        foreach (var id in marked) Of(id);
        return result;
    }

    // ---------- Letras que valen para toda la pieza ----------

    private IEnumerable<int> PointsOf(PieceEntity piece) =>
        piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(id => FindLine(id)?.PointIds ?? []).Distinct();

    /// <summary>Puntos de la pieza con esa letra, por orden del contorno y luego los de dentro.</summary>
    public IReadOnlyList<int> PointsWith(PieceEntity piece, char letter) =>
        pointInfos.IsEmpty || !pointInfos.Any(x => x.Value.Attributes.Contains(letter)) ? [] : [.. PointsOf(piece).Where(id => InfoOfPoint(id).Attributes.Contains(letter))];

    /// <summary>Hacia dónde va la pieza en la marcada: la recta de sus dos puntos F, en el sentido del hilo; sin ellos, el hilo.</summary>
    public Vec2 FacingOf(PieceEntity piece)
    {
        var grain = piece.GrainEnd - piece.GrainStart;
        if (PointsWith(piece, 'F') is not [var a, var b]) return grain;
        var facing = PointOf(b).Position - PointOf(a).Position;
        return facing.Length < 1 ? grain : facing.Dot(grain) >= 0 ? facing : facing * -1;
    }

    /// <summary>Tramos del borde que se separan de las demás en la marcada (de cada B a la Q siguiente, en el sentido del reloj): las dos puntas de cada uno.</summary>
    public IReadOnlyList<(Vec2 From, Vec2 To)> SpacedStretches(PieceEntity piece)
    {
        if (PointsWith(piece, 'B').Count == 0) return [];
        var ring = piece.Edges.SelectMany(e => FindLine(e.LineId) is { } l ? (e.Reversed ? l.PointIds.Reverse() : l.PointIds).SkipLast(1) : []).ToList();
        if (Polygon.SignedArea([.. ring.Select(id => PointOf(id).Position)]) > 0) ring.Reverse();
        var list = new List<(Vec2, Vec2)>();
        for (var i = 0; i < ring.Count; i++)
        {
            if (!InfoOfPoint(ring[i]).Attributes.Contains('B')) continue;
            for (var k = 1; k < ring.Count; k++)
            {
                var next = InfoOfPoint(ring[(i + k) % ring.Count]).Attributes;
                if (next.Contains('Q')) list.Add((PointOf(ring[i]).Position, PointOf(ring[(i + k) % ring.Count]).Position));
                if (next.Contains('Q') || next.Contains('B')) break;
            }
        }
        return list;
    }
}
