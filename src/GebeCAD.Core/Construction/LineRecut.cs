using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Recortar y alargar líneas por los dos extremos dentro de un lote, y cuidar de sus piezas (0.30).</summary>
internal static class LineRecut
{
    /// <summary>Largo con el que se prolonga una línea para buscar dónde llega (mm).</summary>
    public const double Far = 100_000;

    /// <summary>La polilínea con sus dos extremos prolongados en línea recta. Las distancias empiezan en −<see cref="Far"/>.</summary>
    public static IReadOnlyList<Vec2> Extended(IReadOnlyList<Vec2> poly) =>
        [poly[0] - Polyline.AtDistance(poly, 0).Tangent * Far, .. poly, poly[^1] + Polyline.AtDistance(poly, Polyline.Length(poly)).Tangent * Far];

    /// <summary>
    /// Deja la línea entre <paramref name="a"/> y <paramref name="b"/> (medidos desde su inicio): menos de 0 o más de su largo
    /// la alarga en línea recta. <paramref name="startId"/> y <paramref name="endId"/>: puntos ya creados que serán sus
    /// extremos. No borra puntos: eso lo hace <see cref="DropUnused"/> al acabar el lote.
    /// </summary>
    public static LineEntity Between(PatternDocument doc, EditBatch batch, LineEntity line, double a, double b, int? startId = null, int? endId = null)
    {
        const double same = LineEdits.SameSpotMm;
        var ids = line.PointIds;
        var n = ids.Count;
        var vertices = doc.LineVertices(line);
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        if (b - a <= same) throw new ArgumentException("La línea quedaría sin largo.");
        var alongs = LineGeometry.VertexAlongs(vertices, line.Corners);
        if (Math.Abs(a) <= same) a = 0;
        if (Math.Abs(b - length) <= same) b = length;

        var target = new List<Vec2>();
        if (a < 0) target.Add(poly[0] + Polyline.AtDistance(poly, 0).Tangent * a);
        var from = Math.Clamp(a, 0, length);
        var to = Math.Clamp(b, 0, length);
        if (to - from > 1e-9) target.AddRange(Polyline.Split(Polyline.Split(poly, to).First, from).Second);
        if (b > length) target.Add(poly[^1] + Polyline.AtDistance(poly, length).Tangent * (b - length));

        int End(double along, int? given, int own, Vec2 at)
        {
            if (given is int id) return id;
            if (along == 0 || along == length) return own;
            var made = batch.NewId(doc);
            batch.AddedPoints.Add((made, at, GradeAt(doc, line, alongs, along)));
            return made;
        }

        var list = new List<int> { End(a, startId, ids[0], target[0]) };
        var corners = new HashSet<int>();
        for (var i = 0; i < n; i++)
        {
            if (alongs[i] <= a + same || alongs[i] >= b - same) continue;
            // Un extremo prolongado: si ahí la línea ya era recta, el punto viejo sobra.
            if ((i == 0 && line.IsCorner(1)) || (i == n - 1 && line.IsCorner(n - 2))) continue;
            if (line.IsCorner(i)) corners.Add(list.Count);
            list.Add(ids[i]);
        }
        list.Add(End(b, endId, ids[^1], target[^1]));
        var (kept, keptCorners) = LineParts.KeepShape(doc, batch, list, corners, target, LineParts.CutToleranceMm);
        var updated = line.WithPoints(kept, keptCorners);
        batch.ReplacedLines.RemoveAll(l => l.Id == line.Id);
        batch.ReplacedLines.Add(updated);
        ShiftNotches(doc, batch, line.Id, a, b - a);
        return updated;
    }

    /// <summary>Regla de un punto nuevo en ese sitio de la línea: repartida entre sus vecinos; prolongada, la del extremo.</summary>
    /// <summary>Lo que crece ese sitio del contorno de la pieza en cada talla.</summary>
    internal static IReadOnlyList<Vec2>? GradeOnContour(PatternDocument doc, PieceEntity piece, Vec2 at)
    {
        var line = piece.Edges.Select(e => doc.LineOf(e.LineId)).MinBy(l => Polyline.Closest(doc.LinePolyline(l), at).Distance)!;
        return GradeAt(doc, line, LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners), Polyline.Closest(doc.LinePolyline(line), at).Along);
    }

    private static IReadOnlyList<Vec2>? GradeAt(PatternDocument doc, LineEntity line, double[] alongs, double along)
    {
        if (along <= 0) return doc.PointOf(line.StartPointId).Grade;
        if (along >= alongs[^1]) return doc.PointOf(line.EndPointId).Grade;
        var k = 0;
        while (k < alongs.Length - 2 && alongs[k + 1] <= along) k++;
        var span = alongs[k + 1] - alongs[k];
        return LineParts.InterpolateGrade(doc.PointOf(line.PointIds[k]), doc.PointOf(line.PointIds[k + 1]), span > 0 ? (along - alongs[k]) / span : 0.5);
    }

    /// <summary>Pieza tal como va quedando en el lote.</summary>
    public static PieceEntity PieceIn(PatternDocument doc, EditBatch batch, int pieceId) =>
        batch.ReplacedPieces.FindLast(p => p.Id == pieceId) ?? doc.PieceOf(pieceId);

    public static void Put(EditBatch batch, PieceEntity piece)
    {
        batch.ReplacedPieces.RemoveAll(p => p.Id == piece.Id);
        batch.ReplacedPieces.Add(piece);
    }

    /// <summary>La línea empieza ahora <paramref name="shift"/> mm más allá: los piquetes siguen en su sitio y los que quedan fuera se quitan.</summary>
    private static void ShiftNotches(PatternDocument doc, EditBatch batch, int lineId, double shift, double newLength)
    {
        foreach (var id in doc.Pieces.Where(p => p.UsesLine(lineId)).Select(p => p.Id))
        {
            var piece = PieceIn(doc, batch, id);
            if (!piece.Notches.Any(n => n.LineId == lineId)) continue;
            Put(batch, piece.WithNotches(piece.Notches
                .Select(n => n.LineId == lineId ? n with { AlongMm = n.AlongMm - shift } : n)
                .Where(n => n.LineId != lineId || (n.AlongMm >= -1e-6 && n.AlongMm <= newLength + 1e-6)).ToArray()));
        }
    }

    /// <summary>La pieza con otro contorno y otras internas; lo demás, igual.</summary>
    public static PieceEntity WithContour(PieceEntity p, IReadOnlyList<PieceEdge> edges, IReadOnlyList<double> seams,
        IReadOnlyList<Notch> notches, IReadOnlyList<InternalLine> internals) =>
        new(p.Id, p.Name, edges, seams, notches, p.GrainStart, p.GrainEnd, internals, p.Drills, p.Annotations, p.Darts, p.Pleats, p.Gathers);

    /// <summary>Quita los puntos de la lista que ya no usa ninguna línea (salvo las marcas X).</summary>
    public static void DropUnused(PatternDocument doc, EditBatch batch, IEnumerable<int> candidates)
    {
        var used = doc.Lines.Select(l => batch.LineOf(doc, l.Id)).OfType<LineEntity>().Concat(batch.AddedLines).SelectMany(l => l.PointIds)
            .Concat(doc.MarkedPoints).ToHashSet();
        foreach (var id in candidates)
            if (!used.Contains(id) && doc.FindPoint(id) is not null)
            {
                batch.MovedPoints.Remove(id);
                batch.RemovedPoints.Add(id);
            }
    }

    /// <summary>
    /// Hacia qué lado de la línea queda fuera de su pieza: 1 = a la izquierda según su sentido, −1 = a la derecha. Sin pieza,
    /// 1.
    /// </summary>
    public static int OutwardSign(PatternDocument doc, int lineId)
    {
        if (doc.PiecesOnTable.FirstOrDefault(p => p.UsesLine(lineId)) is not { } piece) return 1;
        var outward = Polygon.SignedArea(doc.PieceSewLine(piece)) >= 0 ? -1 : 1;
        return piece.Edges[piece.EdgeIndexOf(lineId)].Reversed ? -outward : outward;
    }
}
