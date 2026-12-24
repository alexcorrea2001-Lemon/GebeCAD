using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Operaciones de Modificar sobre líneas. Cada una devuelve un comando deshacible que valida todo
/// antes de tocar el documento.
/// </summary>
public static partial class LineEdits
{
    /// <summary>Distancia por debajo de la cual dos sitios de una línea se consideran el mismo (mm).</summary>
    public const double SameSpotMm = 0.01;

    // ---------- Cortar ----------

    /// <summary>Corta la línea en dos a una distancia medida desde el inicio o desde el fin.</summary>
    public static ApplyEditCommand Split(PatternDocument doc, int lineId, bool fromStart, double distanceMm)
    {
        var line = doc.LineOf(lineId);
        var length = doc.LineLength(line);
        if (!double.IsFinite(distanceMm) || distanceMm <= SameSpotMm || distanceMm >= length - SameSpotMm)
            throw new ArgumentException($"La distancia debe ser mayor que 0 y menor que la longitud de la línea ({InputParser.FormatCm(length)} cm).");
        var along = fromStart ? distanceMm : length - distanceMm;
        return new ApplyEditCommand("Cortar línea", d => SplitBatch(d, d.LineOf(lineId), along, null));
    }

    /// <summary>Corta la línea a un porcentaje de su largo.</summary>
    public static ApplyEditCommand SplitPercent(PatternDocument doc, int lineId, bool fromStart, double percent)
    {
        if (!double.IsFinite(percent) || percent <= 0 || percent >= 100)
            throw new ArgumentException("El porcentaje debe estar entre 0 y 100.");
        return Split(doc, lineId, fromStart, doc.LineLength(doc.LineOf(lineId)) * percent / 100);
    }

    /// <summary>Corta la línea por un punto que ya está en ella.</summary>
    public static ApplyEditCommand SplitAtPoint(PatternDocument doc, int lineId, int pointId)
    {
        var line = doc.LineOf(lineId);
        var point = doc.PointOf(pointId);
        if (point.Id == line.StartPointId || point.Id == line.EndPointId)
            throw new ArgumentException("Ese punto es un extremo de la línea; elige un punto intermedio.");
        var (along, _, distance) = Polyline.Closest(doc.LinePolyline(line), point.Position);
        if (!line.Uses(pointId) && distance > SameSpotMm) throw new ArgumentException("Ese punto no está sobre la línea.");
        return new ApplyEditCommand("Cortar línea", d => SplitBatch(d, d.LineOf(lineId), along, pointId));
    }

    private static EditBatch SplitBatch(PatternDocument doc, LineEntity line, double along, int? existingPointId)
    {
        var batch = new EditBatch();
        var vertices = doc.LineVertices(line);
        var alongs = LineGeometry.VertexAlongs(vertices, line.Corners);
        var poly = doc.LinePolyline(line);
        var ids = line.PointIds;

        // ¿Cae en un punto intermedio de la línea?
        var at = -1;
        for (var i = 1; i < ids.Count - 1; i++)
            if ((existingPointId is int e && ids[i] == e) || (existingPointId is null && Math.Abs(alongs[i] - along) <= SameSpotMm)) at = i;

        int[] firstIds, secondIds;
        int[] firstCorners, secondCorners;
        int cutId;
        if (at > 0)
        {
            cutId = ids[at];
            along = alongs[at];
            firstIds = ids.Take(at + 1).ToArray();
            secondIds = ids.Skip(at).ToArray();
            firstCorners = line.Corners.Where(c => c < at).ToArray();
            secondCorners = line.Corners.Where(c => c > at).Select(c => c - at).ToArray();
        }
        else
        {
            var k = 0;
            while (k < alongs.Length - 2 && alongs[k + 1] <= along) k++;
            if (existingPointId is int existing) cutId = existing;
            else
            {
                cutId = batch.NewId(doc);
                var span = alongs[k + 1] - alongs[k];
                var t = span > 0 ? (along - alongs[k]) / span : 0.5;
                batch.AddedPoints.Add((cutId, Polyline.AtDistance(poly, along).Point,
                    LineParts.InterpolateGrade(doc.PointOf(ids[k]), doc.PointOf(ids[k + 1]), t)));
            }
            firstIds = [.. ids.Take(k + 1), cutId];
            secondIds = [cutId, .. ids.Skip(k + 1)];
            firstCorners = line.Corners.Where(c => c <= k).ToArray();
            secondCorners = line.Corners.Where(c => c > k).Select(c => c - k).ToArray();
        }

        var (firstPoly, secondPoly) = Polyline.Split(poly, along);
        // 0.27: al cortar, cada mitad sigue a la curva a menos de medio milímetro (más fino que el trazo del lápiz);
        // antes se pedía 0,1 mm y una pinza en una curva llenaba la pieza de puntos.
        var (fIds, fCorners) = LineParts.KeepShape(doc, batch, firstIds, firstCorners, firstPoly, LineParts.CutToleranceMm);
        var (sIds, sCorners) = LineParts.KeepShape(doc, batch, secondIds, secondCorners, secondPoly, LineParts.CutToleranceMm);
        var secondId = batch.NewId(doc);
        batch.ReplacedLines.Add(line.WithPoints(fIds, fCorners));
        batch.AddedLines.Add(new LineEntity(secondId, sIds, sIds.Length == 2 ? LineKind.Straight : LineKind.Curve, sIds.Length == 2 ? null : sCorners, label: line.Label));
        foreach (var piece in doc.Pieces.Where(p => p.UsesLine(line.Id) || p.UsesInternal(line.Id)))
        {
            var updated = piece.UsesLine(line.Id) ? LineParts.SplitEdge(piece, line.Id, line.Id, secondId, along, Polyline.Length(poly)) : piece;
            if (updated.UsesInternal(line.Id)) updated = LineParts.SplitInternal(updated, line.Id, secondId);
            batch.ReplacedPieces.Add(updated);
        }
        return batch;
    }

    // ---------- Puntos de una línea ----------

    /// <summary>Añade a la línea un punto a esa distancia del inicio sin cambiar su forma.</summary>
    public static ApplyEditCommand InsertPoint(PatternDocument doc, int lineId, double alongMm)
    {
        var line = doc.LineOf(lineId);
        var length = doc.LineLength(line);
        if (!double.IsFinite(alongMm) || alongMm <= SameSpotMm || alongMm >= length - SameSpotMm)
            throw new ArgumentException("El punto tiene que caer dentro de la línea, no en un extremo.");
        var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
        if (alongs.Any(a => Math.Abs(a - alongMm) <= SameSpotMm)) throw new ArgumentException("Ya hay un punto de la línea ahí.");
        return new ApplyEditCommand("Añadir punto", d =>
        {
            var l = d.LineOf(lineId);
            var batch = new EditBatch();
            var poly = d.LinePolyline(l);
            var k = 0;
            while (k < alongs.Length - 2 && alongs[k + 1] <= alongMm) k++;
            var id = batch.NewId(d);
            var span = alongs[k + 1] - alongs[k];
            batch.AddedPoints.Add((id, Polyline.AtDistance(poly, alongMm).Point,
                LineParts.InterpolateGrade(d.PointOf(l.PointIds[k]), d.PointOf(l.PointIds[k + 1]), span > 0 ? (alongMm - alongs[k]) / span : 0.5)));
            var ids = l.PointIds.ToList();
            ids.Insert(k + 1, id);
            var corners = l.Corners.Select(c => c > k ? c + 1 : c).ToHashSet();
            // En un tramo recto el punto nuevo es esquina, así la recta sigue recta.
            if (l.IsCorner(k) && l.IsCorner(k + 1)) corners.Add(k + 1);
            var (kept, keptCorners) = LineParts.KeepShape(d, batch, ids, corners, poly);
            batch.ReplacedLines.Add(l.WithPoints(kept, keptCorners));
            return batch;
        });
    }

    /// <summary>Quita un punto intermedio de la línea. Si ninguna otra línea lo usa, se borra.</summary>
    public static ApplyEditCommand RemovePoint(PatternDocument doc, int lineId, int pointId)
    {
        var k = InteriorIndex(doc.LineOf(lineId), pointId);
        return new ApplyEditCommand("Quitar punto", d =>
        {
            var l = d.LineOf(lineId);
            var batch = new EditBatch();
            var ids = l.PointIds.Where((_, i) => i != k).ToArray();
            var corners = l.Corners.Where(c => c != k).Select(c => c > k ? c - 1 : c).ToArray();
            var updated = l.WithPoints(ids, corners);
            batch.ReplacedLines.Add(updated);
            if (!d.Lines.Any(o => o.Id != l.Id && o.Uses(pointId)) && !ids.Contains(pointId)) batch.RemovedPoints.Add(pointId);
            var newLength = Polyline.Length(LineGeometry.Sample(ids.Select(id => d.PointOf(id).Position).ToArray(), updated.Corners));
            ClampNotches(d, batch, l.Id, newLength);
            return batch;
        });
    }

    /// <summary>Puntos de en medio de las líneas (los únicos que pueden ser esquina o curva, o quitarse).</summary>
    public static IReadOnlyList<(int LineId, int PointId)> MiddlePoints(PatternDocument doc) =>
        doc.Lines.SelectMany(l => l.PointIds.Skip(1).Take(l.PointIds.Count - 2).Select(p => (l.Id, p))).ToArray();

    /// <summary>Cambia un punto intermedio de esquina a curva o al revés.</summary>
    public static ApplyEditCommand ToggleCorner(PatternDocument doc, int lineId, int pointId)
    {
        var k = InteriorIndex(doc.LineOf(lineId), pointId);
        return new ApplyEditCommand("Esquina / curva", d =>
        {
            var l = d.LineOf(lineId);
            var corners = l.Corners.ToHashSet();
            if (!corners.Remove(k)) corners.Add(k);
            var batch = new EditBatch();
            batch.ReplacedLines.Add(l.WithPoints(l.PointIds, corners));
            return batch;
        });
    }

    private static int InteriorIndex(LineEntity line, int pointId)
    {
        for (var i = 1; i < line.PointIds.Count - 1; i++)
            if (line.PointIds[i] == pointId) return i;
        if (line.StartPointId == pointId || line.EndPointId == pointId)
            throw new ArgumentException("Ese punto es un extremo; para acortar usa Cambiar largo.");
        throw new ArgumentException("Ese punto no es de esta línea.");
    }

    /// <summary>Los piquetes de las piezas en esa línea no pueden quedar más allá de su nuevo largo.</summary>
    private static void ClampNotches(PatternDocument doc, EditBatch batch, int lineId, double newLength)
    {
        foreach (var piece in doc.Pieces.Where(p => p.UsesLine(lineId)))
        {
            if (!piece.Notches.Any(n => n.LineId == lineId && n.AlongMm > newLength)) continue;
            batch.ReplacedPieces.Add(piece.WithNotches(piece.Notches
                .Select(n => n.LineId == lineId && n.AlongMm > newLength ? n with { AlongMm = newLength } : n).ToArray()));
        }
    }
}
