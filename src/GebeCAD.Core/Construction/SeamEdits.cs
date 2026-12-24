using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Esquinas del margen y cambiar costura por corte (0.31).</summary>
public static class SeamEdits
{
    /// <summary>Pone una esquina. Las medidas dependen del tipo (véase <see cref="CornerKind"/>).</summary>
    public static ICommand Corner(PatternDocument doc, int pieceId, int pointId, CornerKind kind, double size = 0, double size2 = 0, int lineId = 0,
        CornerNotch notch = CornerNotch.None, int notchType = 1)
    {
        var piece = doc.PieceOf(pieceId);
        CheckSizes(kind, size, size2);
        var corner = new SeamCorner(pointId, kind, size, size2, SeamCorner.UsesLine(kind) ? lineId : 0, notch, notchType);
        CheckCorner(doc, piece, corner);
        return new SetCornersCommand(pieceId, [corner]);
    }

    private static void CheckSizes(CornerKind kind, double size, double size2)
    {
        if (!double.IsFinite(size) || !double.IsFinite(size2) || size < 0 || size2 < 0 || size > PieceEntity.MaxSeamMm || size2 > PieceEntity.MaxSeamMm)
            throw new ArgumentException("Las medidas de la esquina van de 0 a 100 cm.");
        if (kind == CornerKind.Miter && size < 0.01) throw new ArgumentException("Escribe el margen que queda en la esquina.");
        if (kind == CornerKind.DoubleMiter && (size < 0.01 || size2 < 0.01)) throw new ArgumentException("Escribe lo que se recorta de cada lado.");
        if (kind is CornerKind.Tab or CornerKind.Extension && size < 0.01) throw new ArgumentException("Escribe el largo.");
    }

    private static void CheckCorner(PatternDocument doc, PieceEntity piece, SeamCorner corner)
    {
        var i = doc.CornerIndex(piece, corner.PointId);
        if (i < 0) throw new ArgumentException("Haz clic en una esquina del contorno de la pieza.");
        var j = (i + 1) % piece.Edges.Count;
        if (corner.LineId != 0 && corner.LineId != piece.Edges[i].LineId && corner.LineId != piece.Edges[j].LineId)
            throw new ArgumentException("Elige una de las dos líneas que forman la esquina.");
        if (piece.SeamMm[i] <= 0 && piece.SeamMm[j] <= 0) throw new ArgumentException("Esa esquina no tiene margen de costura: ponlo antes con «Margen de costura».");
        if (corner.Kind == CornerKind.TrimmedMirror && doc.CornerWorks(piece, corner) && !doc.CornerTrims(piece, corner))
            throw new ArgumentException(corner.SizeMm > 0 ? "Con esa medida no sobra nada que recortar: escribe menos." : "Ahí no sobra nada: pon «Espejo».");
        if (doc.CornerWorks(piece, corner)) return;
        throw new ArgumentException(corner.Kind switch
        {
            CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.SlantStep => "El escalón es para donde el contorno sigue casi recto: corta antes la línea en el sitio donde cambia el margen.",
            CornerKind.Miter => "Con ese margen no hay nada que recortar: escribe menos.",
            CornerKind.MatchSeam or CornerKind.MatchSquared => "Con esas dos esquinas no se puede casar el margen.",
            _ when !doc.IsOuterCorner(piece, corner.PointId) => "Esa esquina no sale hacia fuera: ahí el margen solo puede ser normal.",
            _ => "Con ese margen no se puede hacer esa esquina.",
        });
    }

    /// <summary>La misma esquina en toda la pieza: en las que salen hacia fuera y la admiten.</summary>
    public static ICommand AllCorners(PatternDocument doc, int pieceId, CornerKind kind, double size = 0, double size2 = 0, CornerNotch notch = CornerNotch.None, int notchType = 1)
    {
        var piece = doc.PieceOf(pieceId);
        CheckSizes(kind, size, size2);
        var points = piece.Edges.Select(e => doc.LineOf(e.LineId) is var l && e.Reversed ? l.StartPointId : l.EndPointId).ToArray();
        // Quitarlas quita todas, también los escalones.
        var corners = kind == CornerKind.Regular && notch == CornerNotch.None
            ? points.Select(p => new SeamCorner(p, kind)).ToArray()
            : points.Where(p => doc.IsOuterCorner(piece, p) && !piece.Darts.Any(d => d.ApexPointId == p))
                .Select(p => new SeamCorner(p, kind, size, size2, 0, notch, notchType)).Where(c => doc.CornerWorks(piece, c)).ToArray();
        if (corners.Length == 0) throw new ArgumentException("Esa pieza no tiene ninguna esquina que la admita.");
        return new SetCornersCommand(pieceId, corners);
    }

    /// <summary>Vuelta: espejo en los dos extremos de la línea por la que se dobla (el bajo de una manga o de un pantalón).</summary>
    public static ICommand Turnback(PatternDocument doc, int pieceId, int lineId, CornerNotch notch, int notchType)
    {
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(lineId)) throw new ArgumentException("Elige la línea del contorno por la que se dobla el margen.");
        var line = doc.LineOf(lineId);
        SeamCorner[] both = [.. new[] { line.StartPointId, line.EndPointId }.Select(p => new SeamCorner(p, CornerKind.Mirrored, 0, 0, lineId, notch, notchType))];
        foreach (var c in both) CheckCorner(doc, piece, c);
        return new SetCornersCommand(pieceId, both);
    }

    /// <summary>
    /// Escalón: una de las dos líneas pasa a llevar otro margen, y el corte cambia de uno a otro a escuadra con
    /// <paramref name="perpendicularTo"/> o por la mitad del ángulo. El inclinado, además, en diagonal: sube en <paramref name="slantMm"/> por la otra
    /// línea (0 = tanto como cambia el margen, a 45°).
    /// </summary>
    public static ICommand Step(PatternDocument doc, int pieceId, int pointId, CornerKind kind, int changedLineId, double? seamMm, int perpendicularTo, CornerNotch notch, int notchType,
        double slantMm = 0)
    {
        if (kind is not (CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.SlantStep)) throw new ArgumentException("Ese tipo no es un escalón.");
        var edge = doc.PieceOf(pieceId).EdgeIndexOf(changedLineId);
        if (edge < 0) throw new ArgumentException("Elige una de las dos líneas que forman la esquina.");
        ICommand Set(PatternDocument d) => Corner(d, pieceId, pointId, kind, kind == CornerKind.SlantStep ? slantMm : 0, 0, perpendicularTo, notch, notchType);
        return seamMm is double mm ? new SequenceCommand("Escalón del margen", _ => new SetSeamCommand(pieceId, edge, mm), Set) : Set(doc);
    }

    /// <summary>
    /// Casar: en la segunda pieza, el margen de su línea acaba igual que el de la línea de la primera, para que al coserlas
    /// juntas los cortes coincidan. Sigue a la primera si cambia.
    /// </summary>
    public static ICommand Match(PatternDocument doc, int firstPieceId, int firstPointId, int firstLineId, int secondPieceId, int secondPointId, int secondLineId,
        bool squared, CornerNotch notch, int notchType)
    {
        if (firstPieceId == secondPieceId) throw new ArgumentException("Elige una esquina de otra pieza.");
        var first = doc.PieceOf(firstPieceId);
        var i = doc.CornerIndex(first, firstPointId);
        if (i < 0 || (first.Edges[i].LineId != firstLineId && first.Edges[(i + 1) % first.Edges.Count].LineId != firstLineId))
            throw new ArgumentException("Elige una de las dos líneas que forman la esquina de la primera pieza.");
        var corner = new SeamCorner(secondPointId, squared ? CornerKind.MatchSquared : CornerKind.MatchSeam, 0, 0, secondLineId, notch, notchType, firstPieceId, firstPointId, firstLineId);
        CheckCorner(doc, doc.PieceOf(secondPieceId), corner);
        var own = first.Style.Corners.FirstOrDefault(c => c.PointId == firstPointId);
        if (own.IsMatch) throw new ArgumentException("La esquina de la primera pieza ya se casa con otra: elige aquella.");
        var match = new SetCornersCommand(secondPieceId, [corner]);
        // Cuadrada: también se pone cuadrada la de la primera, y la otra acaba con el mismo largo.
        return squared && own.Kind != CornerKind.Squared
            ? new SequenceCommand("Casar esquinas", d => Corner(d, firstPieceId, firstPointId, CornerKind.Squared, 0, 0, firstLineId, notch, notchType), _ => match)
            : match;
    }

    // ---------- Costura por corte ----------

    /// <summary>
    /// Lo dibujado era el corte: el contorno se mete hacia dentro lo que mide el margen, y el corte queda donde estaba el dibujo.
    /// <paramref name="seamMm"/>: margen para toda la pieza (null = el que ya tiene cada línea).
    /// </summary>
    public static ICommand DrawnIsCut(PatternDocument doc, int pieceId, double? seamMm)
    {
        var piece = doc.PieceOf(pieceId);
        if (seamMm is double mm && PieceEntity.ValidateSeam(mm) is { } error) throw new ArgumentException(error);
        if (seamMm is null or 0 && piece.SeamMm.All(s => s <= 0)) throw new ArgumentException("Escribe el margen: esa pieza no tiene ninguno.");
        ICommand Inset(PatternDocument d) => new ApplyEditCommand("", x => Shift(x, x.PieceOf(pieceId), -1));
        return seamMm is double all ? new SequenceCommand("Cambiar costura y corte", _ => new SetSeamCommand(pieceId, null, all), Inset) : new SequenceCommand("Cambiar costura y corte", Inset);
    }

    /// <summary>Lo dibujado pasa a ser el corte: el contorno sale hasta él, la pieza se queda sin margen y la costura, como línea de dentro.</summary>
    public static ICommand DrawTheCut(PatternDocument doc, int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        if (piece.SeamMm.All(s => s <= 0)) throw new ArgumentException("Esa pieza no tiene margen: lo dibujado ya es el corte.");
        return new ApplyEditCommand("Cambiar costura y corte", d =>
        {
            var p = d.PieceOf(pieceId);
            var batch = Shift(d, p, 1);
            var points = new Dictionary<int, int>();
            int Copy(int id)
            {
                if (points.TryGetValue(id, out var made)) return made;
                made = batch.NewId(d);
                batch.AddedPoints.Add((made, d.PointOf(id).Position, d.PointOf(id).Grade));
                return points[id] = made;
            }
            var sew = new List<InternalLine>();
            var fold = d.MirrorEdges(p);
            foreach (var e in p.Edges.Where((_, i) => !fold.Contains(i)))
            {
                var l = d.LineOf(e.LineId);
                var ids = l.PointIds.Select(Copy).ToArray();
                var line = new LineEntity(batch.NewId(d), ids, l.Kind, l.Corners);
                batch.AddedLines.Add(line);
                sew.Add(new InternalLine(line.Id, false));
            }
            batch.ReplacedPieces.Add(p.WithSeams(p.SeamMm.Select(_ => 0.0).ToArray()).WithInternals([.. p.Internals, .. sew])
                .WithStyle(SeamStyle.None with { MirrorLineId = p.MirrorLineId, OneSide = p.Style.OneSide, HoleSeams = p.Style.HoleSeams, LineTexts = p.Style.LineTexts }));
            return batch;
        });
    }

    /// <summary>Mueve el contorno su margen hacia fuera (1) o hacia dentro (−1), conservando sus líneas y sus puntos.</summary>
    private static EditBatch Shift(PatternDocument d, PieceEntity piece, int way)
    {
        var contour = piece.Edges.Select(e => e.LineId).ToHashSet();
        if (d.Pieces.FirstOrDefault(o => o.Id != piece.Id && o.Edges.Any(e => contour.Contains(e.LineId))) is { } other)
            throw new ArgumentException($"El contorno lo comparte «{other.Name}»: mueve antes una de las dos piezas para separarlas.");
        var outward = Polygon.SignedArea(d.PieceSewLine(piece)) >= 0 ? -1.0 : 1.0;
        var batch = new EditBatch();
        var n = piece.Edges.Count;
        var polys = d.PieceEdgePolylines(piece).Select(p => Polyline.Dedupe(p)).ToArray();
        Vec2 Out(Vec2 t) => new Vec2(-t.Y, t.X) * outward;
        for (var i = 0; i < n; i++)
        {
            var e = piece.Edges[i];
            var line = d.LineOf(e.LineId);
            var vertices = d.LineVertices(line);
            var alongs = LineGeometry.VertexAlongs(vertices, line.Corners);
            // Desplazamiento de 1 mm hacia fuera, en el sentido de la línea.
            var unit = LineGeometry.OffsetVertices(vertices, line.Corners, e.Reversed ? -outward : outward);
            for (var k = 1; k < vertices.Count - 1; k++)
                batch.MovedPoints[line.PointIds[k]] = vertices[k] + (unit[k] - vertices[k]) * (way * d.SeamAt(piece, i, alongs[k] / alongs[^1]));

            // La esquina con el tramo siguiente: donde se cruzan los dos desplazados.
            var j = (i + 1) % n;
            var (ta, tb) = ((polys[i][^1] - polys[i][^2]).Normalized(), (polys[j][1] - polys[j][0]).Normalized());
            var at = polys[i][^1];
            var pa = at + Out(ta) * (way * d.SeamAt(piece, i, e.Reversed ? 0 : 1));
            var pb = at + Out(tb) * (way * d.SeamAt(piece, j, piece.Edges[j].Reversed ? 1 : 0));
            var cross = ta.Cross(tb);
            var corner = Math.Abs(cross) < 0.02 ? (pa + pb) * 0.5 : pa + ta * ((pb - pa).Cross(tb) / cross);
            batch.MovedPoints[e.Reversed ? line.StartPointId : line.EndPointId] = corner;
        }
        // Un margen que no cabe deja alguna línea del revés.
        for (var i = 0; i < n; i++)
        {
            var line = d.LineOf(piece.Edges[i].LineId);
            var before = d.PointOf(line.EndPointId).Position - d.PointOf(line.StartPointId).Position;
            var after = batch.MovedPoints[line.EndPointId] - batch.MovedPoints[line.StartPointId];
            if (before.Dot(after) <= 0 || after.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Ese margen no cabe por dentro de la pieza.");
        }
        return batch;
    }
}

/// <summary>Tabla de costuras (0.31): cada línea del contorno toma el margen de su nombre.</summary>
public static class SeamTable
{
    private static double? For(PatternDocument doc, int lineId)
    {
        if (doc.FindLine(lineId)?.Name is not { } name) return null;
        foreach (var r in doc.SeamTable) if (string.Equals(r.Name, name, StringComparison.CurrentCultureIgnoreCase)) return r.SeamMm;
        return null;
    }

    /// <summary>Cuántas líneas del contorno de esas piezas están en la tabla.</summary>
    public static int Matches(PatternDocument doc, IReadOnlyList<int> pieceIds) =>
        pieceIds.Sum(id => doc.PieceOf(id).Edges.Count(e => For(doc, e.LineId) is not null));

    public static ICommand Apply(PatternDocument doc, IReadOnlyList<int> pieceIds)
    {
        if (Matches(doc, pieceIds) == 0) throw new ArgumentException("Ninguna línea del contorno tiene un nombre de la tabla. Ponlos con «Nombre de línea».");
        return new ApplyEditCommand("Margen de la tabla", d =>
        {
            var batch = new EditBatch();
            foreach (var id in pieceIds)
            {
                var p = d.PieceOf(id);
                var seams = p.Edges.Select((e, i) => For(d, e.LineId) ?? p.SeamMm[i]).ToArray();
                batch.ReplacedPieces.Add(p.WithSeams(seams));
            }
            var count = Matches(d, pieceIds);
            batch.Note = count == 1 ? "1 línea con el margen de la tabla." : $"{count} líneas con el margen de la tabla.";
            return batch;
        });
    }
}
