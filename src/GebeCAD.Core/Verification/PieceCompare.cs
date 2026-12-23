using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Verification;

/// <summary>Una línea de la pieza antes y ahora. <c>Moved</c>: lo más que se separa la de ahora de como era el contorno. Sin antes, es nueva; sin ahora, ya no está.</summary>
public sealed record LineChange(string? Name, bool Inside, int? LineId, double? Before, double? Now, double? SeamBefore, double? SeamNow, double Moved, Vec2 At);

/// <summary>La pieza antes y ahora. <c>Old</c> y <c>OldInside</c>: como estaba, puesta encima de la de ahora.</summary>
public sealed record PieceChanges(IReadOnlyList<LineChange> Lines, IReadOnlyList<Vec2> Old, IReadOnlyList<IReadOnlyList<Vec2>> OldInside, IReadOnlyList<Vec2> OldNotches,
    double PerimeterBefore, double PerimeterNow, double AreaBefore, double AreaNow, double Furthest, Vec2 FurthestAt, int NotchesBefore, int NotchesNow, bool NotchesMoved)
{
    /// <summary>¿Ha cambiado algo? Moverla o girarla entera no cuenta.</summary>
    public bool Changed => Furthest > 0.05 || NotchesMoved || Lines.Any(l => l.SeamBefore is double b && l.SeamNow is double n && Math.Abs(b - n) > 0.01 || l.Inside && (l.Moved > 0.05 || l.Before is null || l.Now is null));
}

/// <summary>0.48: guardar cómo está una pieza y compararla más tarde con cómo ha quedado. Con las medidas de la talla base, por la línea de costura.</summary>
public static class PieceCompare
{
    public static ICommand Take(PatternDocument doc, IReadOnlyList<int> pieceIds, string when)
    {
        if (pieceIds.Count == 0) throw new ArgumentException("Elige la pieza.");
        return new SetSnapshotsCommand("Guardar cómo está", pieceIds.Distinct().ToDictionary(id => id, id => (PieceSnapshot?)Of(doc, doc.PieceOf(id), when)));
    }

    public static ICommand Forget(PatternDocument doc, IReadOnlyList<int> pieceIds) =>
        new SetSnapshotsCommand("Olvidar cómo estaba", pieceIds.Distinct().ToDictionary(id => doc.PieceOf(id).Id, _ => (PieceSnapshot?)null));

    private static PieceSnapshot Of(PatternDocument doc, PieceEntity piece, string when)
    {
        SnapshotLine Line(int id, bool reversed, double? seam)
        {
            var line = doc.LineOf(id);
            var (points, corners) = (doc.LineVertices(line), line.Corners);
            return reversed ? new(id, line.Name, [.. points.Reverse()], [.. corners.Select(c => points.Count - 1 - c).Order()], seam) : new(id, line.Name, points, [.. corners], seam);
        }
        return new PieceSnapshot(when, doc.PoseOf(piece.Id),
            [.. piece.Edges.Select((e, i) => Line(e.LineId, e.Reversed, piece.SeamMm[i])), .. piece.Internals.Select(i => Line(i.LineId, false, null))], Notches(doc, piece));
    }

    private static Vec2[] Notches(PatternDocument doc, PieceEntity piece) =>
        [.. piece.Notches.Where(n => piece.UsesLine(n.LineId)).Select(n => Polyline.AtDistance(doc.LinePolyline(doc.LineOf(n.LineId)), doc.NotchPosition(n)).Point)];

    public static PieceChanges Compare(PatternDocument doc, int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        var saved = doc.SnapshotOf(pieceId) ?? throw new ArgumentException($"De «{piece.Name}» no se ha guardado cómo estaba.");
        var move = saved.Pose.Inverse().Then(doc.PoseOf(pieceId));
        IReadOnlyList<Vec2> Then(IReadOnlyList<Vec2> path) => [.. path.Select(move.Apply)];
        var before = saved.Lines.Select(l => (Line: l, Path: Then(l.Path))).ToList();
        var old = Ring(before.Where(b => b.Line.SeamMm is not null).Select(b => b.Path));
        var now = piece.Edges.Select((e, i) => (e.LineId, Inside: false, Seam: (double?)piece.SeamMm[i]))
            .Concat(piece.Internals.Select(i => (i.LineId, Inside: true, Seam: (double?)null)))
            .Select(x => (x.LineId, x.Inside, x.Seam, Line: doc.LineOf(x.LineId), Path: doc.LinePolyline(doc.LineOf(x.LineId)))).ToArray();
        var ring = Ring(doc.PieceEdgePolylines(piece));

        // Primero por su número; al separarse de su trazo la pieza estrena líneas, y entonces cada una con la que más se le parece.
        var pairs = new Dictionary<int, int>();
        for (var i = 0; i < now.Length; i++)
            if (before.FindIndex(b => b.Line.LineId == now[i].LineId && b.Line.SeamMm is null == now[i].Inside) is >= 0 and var k) pairs[i] = k;
        for (var i = 0; i < now.Length; i++)
        {
            if (pairs.ContainsKey(i)) continue;
            var middle = Middle(now[i].Path);
            var left = Enumerable.Range(0, before.Count).Where(k => !pairs.ContainsValue(k) && before[k].Line.SeamMm is null == now[i].Inside)
                .Select(k => (Index: k, Off: Middle(before[k].Path).DistanceTo(middle) + Math.Abs(Polyline.Length(before[k].Path) - Polyline.Length(now[i].Path)))).OrderBy(x => x.Off).FirstOrDefault((Index: -1, Off: double.MaxValue));
            if (left.Off < 50) pairs[i] = left.Index;
        }

        var lines = new List<LineChange>();
        var (furthest, where) = (0.0, piece.GrainStart);
        // Se mira de aquí para allá y de allá para acá: si falta un trozo, también cuenta.
        foreach (var (from, to) in new[] { (ring, old), (old, ring) })
            foreach (var p in from)
                if (Polyline.Closest(to, p).Distance is var d && d > furthest) (furthest, where) = (d, p);
        for (var i = 0; i < now.Length; i++)
        {
            var n = now[i];
            var b = pairs.TryGetValue(i, out var k) ? before[k] : default;
            var to = n.Inside ? b.Path : old;
            var moved = to is null ? 0 : n.Path.Max(p => Polyline.Closest(to, p).Distance);
            // Una línea que sigue pasando por el mismo sitio pero llega más lejos también se ha movido: cuentan sus puntas.
            if (b.Path is { } path) moved = Math.Max(moved, Ends(path, n.Path));
            lines.Add(new LineChange(n.Line.Name, n.Inside, n.LineId, b.Path is null ? null : Polyline.Length(b.Path), Polyline.Length(n.Path), b.Line?.SeamMm, n.Seam, moved, Middle(n.Path)));
        }
        for (var k = 0; k < before.Count; k++)
            if (!pairs.ContainsValue(k))
                lines.Add(new LineChange(before[k].Line.Name, before[k].Line.SeamMm is null, null, Polyline.Length(before[k].Path), null, before[k].Line.SeamMm, null, 0, Middle(before[k].Path)));

        Vec2[] oldNotches = [.. saved.Notches.Select(move.Apply)];
        var newNotches = Notches(doc, piece);
        var notchesMoved = oldNotches.Length != newNotches.Length || newNotches.Any(n => oldNotches.All(o => o.DistanceTo(n) > 0.05));
        return new PieceChanges(lines, old, [.. before.Where(b => b.Line.SeamMm is null).Select(b => b.Path)], oldNotches,
            Polyline.Length(old), Polyline.Length(ring), Math.Abs(Polygon.SignedArea(old)), Math.Abs(Polygon.SignedArea(ring)), furthest, where, oldNotches.Length, newNotches.Length, notchesMoved);
    }

    /// <summary>Lo más que se ha movido una punta, emparejándolas como mejor casan (la línea puede haberse dado la vuelta).</summary>
    private static double Ends(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b) => Math.Min(
        Math.Max(a[0].DistanceTo(b[0]), a[^1].DistanceTo(b[^1])), Math.Max(a[0].DistanceTo(b[^1]), a[^1].DistanceTo(b[0])));

    private static Vec2 Middle(IReadOnlyList<Vec2> path) => Polyline.AtDistance(path, Polyline.Length(path) / 2).Point;

    /// <summary>El contorno cerrado (el primer punto, también al final).</summary>
    private static IReadOnlyList<Vec2> Ring(IEnumerable<IReadOnlyList<Vec2>> edges)
    {
        var ring = new List<Vec2>();
        foreach (var p in edges.SelectMany(e => e))
            if (ring.Count == 0 || ring[^1].DistanceTo(p) > 1e-6) ring.Add(p);
        if (ring.Count > 0 && ring[^1].DistanceTo(ring[0]) > 1e-6) ring.Add(ring[0]);
        return ring;
    }
}
