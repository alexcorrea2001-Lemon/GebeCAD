using System.Text.Json;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Verification;

/// <summary>
/// Terminado (0.23): revisa cada pieza antes de dar el patrón por bueno. Contorno que se cruza o que no cierra con sus
/// márgenes, sin margen, sin hilo o con el hilo fuera, piquetes fuera del contorno, pinzas mal hechas, piezas repetidas
/// o con el mismo nombre y piezas sin nombre propio.
/// </summary>
public static class PieceCheck
{
    public static IReadOnlyDictionary<int, IReadOnlyList<string>> Issues(PatternDocument doc)
    {
        var result = new Dictionary<int, IReadOnlyList<string>>();
        var pieces = doc.PiecesOnTable.ToArray();
        var shapes = new Dictionary<int, (double Perimeter, double Area)>();
        foreach (var p in pieces)
        {
            try
            {
                var sew = Contour.Sew(doc, p);
                shapes[p.Id] = (Polyline.Length(sew), Math.Abs(Polygon.SignedArea(sew)));
            }
            catch (ArgumentException)
            {
            }
        }
        foreach (var piece in pieces)
        {
            var list = new List<string>();
            IReadOnlyList<Vec2>? cut = null;
            try
            {
                cut = doc.PieceCutLine(piece);
            }
            catch (ArgumentException)
            {
                list.Add("el contorno no cierra con sus márgenes");
            }
            if (shapes.ContainsKey(piece.Id) && SelfCrossing(Contour.Sew(doc, piece))) list.Add("el contorno se cruza consigo mismo");
            if (piece.SeamMm.All(s => s <= 0)) list.Add("sin margen de costura");
            var grain = piece.GrainEnd - piece.GrainStart;
            if (grain.Length < 1) list.Add("sin línea de hilo");
            else if (cut is not null && !Polygon.Contains(cut, (piece.GrainStart + piece.GrainEnd) * 0.5)) list.Add("el hilo está fuera de la pieza");
            for (var k = 0; k < doc.Sizes.Count; k++)
                if (doc.ForSize(k) is var sized && sized.WholeHolesOf(sized.PieceOf(piece.Id)).Any(h => h.Problem is not null))
                {
                    list.Add($"en la talla {doc.Sizes.Names[k]}, un hueco es demasiado pequeño para su margen: se cortaría por la costura");
                    break;
                }
            if (piece.Internals.Count(i => doc.FindLine(i.LineId)?.Label == LineLabels.Hole) > 0
                && piece.Internals.Select(i => i.LineId).Any(id => doc.FindLine(id)?.Label == LineLabels.Hole && doc.WholeHolesOf(piece).All(h => !h.LineIds.Contains(id))))
                list.Add("un hueco no está cerrado");
            if (piece.Notches.Any(n => !piece.UsesLine(n.LineId))) list.Add("hay un piquete fuera del contorno");
            foreach (var d in piece.Darts)
                if (DartGeometry.Problem(doc, piece, d) is { } why) list.Add("pinza: " + why.TrimEnd('.'));
            if (System.Text.RegularExpressions.Regex.IsMatch(piece.Name, @"^Pieza \d+$")) list.Add($"sin nombre propio (se llama «{piece.Name}»)");
            foreach (var other in pieces.Where(o => o.Id != piece.Id && string.Equals(o.Name.Trim(), piece.Name.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                var same = shapes.TryGetValue(piece.Id, out var s1) && shapes.TryGetValue(other.Id, out var s2)
                    && Math.Abs(s1.Perimeter - s2.Perimeter) < 0.5 && Math.Abs(s1.Area - s2.Area) < 1;
                list.Add(same ? $"repetida: hay otra «{other.Name}» igual" : $"hay otra pieza que también se llama «{other.Name}»");
                break;
            }
            if (list.Count > 0) result[piece.Id] = list;
        }
        return result;
    }

    internal static bool SelfCrossing(IReadOnlyList<Vec2> closed)
    {
        var n = closed.Count - 1;
        for (var i = 0; i < n; i++)
            for (var j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                if (Cross(closed[i], closed[i + 1], closed[j], closed[j + 1])) return true;
            }
        return false;
    }

    private static bool Cross(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2)
    {
        var r = p2 - p;
        var s = q2 - q;
        var den = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(den) < 1e-12) return false;
        var qp = q - p;
        var t = (qp.X * s.Y - qp.Y * s.X) / den;
        var u = (qp.X * r.Y - qp.Y * r.X) / den;
        return t > 1e-6 && t < 1 - 1e-6 && u > 1e-6 && u < 1 - 1e-6;
    }
}

/// <summary>Limpiar: lo que se pidió quitar y cuántos puntos y líneas.</summary>
public sealed record CleanupResult(ICommand Command, int Points, int Lines);

/// <summary>
/// Limpiar (0.23): quita los puntos sueltos (sin línea, sin cota y sin regla) y las líneas sin largo que no son de
/// ninguna pieza. Se deshace con Ctrl+Z.
/// </summary>
public static class Cleanup
{
    public static CleanupResult? Command(PatternDocument doc)
    {
        var usedByPieces = doc.Pieces.SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))
            .Concat(p.Pleats.SelectMany(pl => pl.LineIds)).Concat(p.Gathers.SelectMany(g => g.BastingLineIds))).ToHashSet();
        var deadLines = doc.Lines.Where(l => !usedByPieces.Contains(l.Id) && Polyline.Length(doc.LinePolyline(l)) < 0.01).Select(l => l.Id).ToHashSet();
        var onLines = doc.Lines.Where(l => !deadLines.Contains(l.Id)).SelectMany(l => l.PointIds).ToHashSet();
        var inDimensions = doc.Dimensions.SelectMany(d => new[] { d.Start.PointId, d.End.PointId }).OfType<int>().ToHashSet();
        var gatherPoints = doc.Pieces.SelectMany(p => p.Gathers.SelectMany(g => new[] { g.StartPointId, g.EndPointId })).ToHashSet();
        var loose = doc.Points.Where(p => !onLines.Contains(p.Id) && !inDimensions.Contains(p.Id) && !gatherPoints.Contains(p.Id) && doc.RuleNumberOf(p.Id) is null)
            .Select(p => p.Id).ToHashSet();
        if (loose.Count == 0 && deadLines.Count == 0) return null;
        var command = new ApplyEditCommand("Limpiar", _ =>
        {
            var batch = new EditBatch();
            batch.RemovedLines.UnionWith(deadLines);
            batch.RemovedPoints.UnionWith(loose);
            return batch;
        });
        return new CleanupResult(command, loose.Count, deadLines.Count);
    }
}

/// <summary>
/// Portapapeles de piezas (0.23): copiar piezas (con sus líneas, puntos, escalado, piquetes, taladros, textos,
/// pinzas, pliegues y fruncidos) y pegarlas en este proyecto o en otro.
/// </summary>
public static class PieceClipboard
{
    private const string Tag = "gebecad-piezas";

    public static string Copy(PatternDocument doc, IReadOnlyCollection<int> pieceIds)
    {
        var ids = pieceIds.Where(id => doc.FindPiece(id) is not null).ToArray();
        if (ids.Length == 0) throw new ArgumentException("Elige la pieza que quieres copiar.");
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("tipo", Tag);
            w.WriteStartArray("piezas");
            foreach (var id in ids) w.WriteNumberValue(id);
            w.WriteEndArray();
            w.WriteString("proyecto", GbcSerializer.Serialize(doc));
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>¿Es un texto copiado con <see cref="Copy"/>?</summary>
    public static bool IsPieces(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('{')) return false;
        try
        {
            using var json = JsonDocument.Parse(text);
            return json.RootElement.TryGetProperty("tipo", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == Tag;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Rectángulo que ocupan las piezas copiadas (con sus márgenes), para pegarlas donde no tapen nada.</summary>
    public static (Vec2 Min, Vec2 Max) Extent(string text)
    {
        if (!IsPieces(text)) throw new ArgumentException("En el portapapeles no hay piezas de GEBECAD.");
        using var json = JsonDocument.Parse(text);
        var source = GbcSerializer.Deserialize(json.RootElement.GetProperty("proyecto").GetString() ?? "");
        var pts = json.RootElement.GetProperty("piezas").EnumerateArray().Select(v => source.FindPiece(v.GetInt32())).OfType<PieceEntity>()
            .SelectMany(p => source.PieceCutLine(p)).ToArray();
        if (pts.Length == 0) throw new ArgumentException("Las piezas copiadas ya no están.");
        return (new Vec2(pts.Min(p => p.X), pts.Min(p => p.Y)), new Vec2(pts.Max(p => p.X), pts.Max(p => p.Y)));
    }

    /// <summary>Pega las piezas copiadas movidas <paramref name="offset"/> (mm), con identificadores nuevos.</summary>
    public static ApplyEditCommand Paste(PatternDocument doc, string text, Vec2 offset)
    {
        if (!IsPieces(text)) throw new ArgumentException("En el portapapeles no hay piezas de GEBECAD.");
        PatternDocument source;
        int[] ids;
        using (var json = JsonDocument.Parse(text))
        {
            source = GbcSerializer.Deserialize(json.RootElement.GetProperty("proyecto").GetString() ?? "");
            ids = json.RootElement.GetProperty("piezas").EnumerateArray().Select(v => v.GetInt32()).ToArray();
        }
        var pieces = ids.Select(source.FindPiece).OfType<PieceEntity>().ToArray();
        if (pieces.Length == 0) throw new ArgumentException("Las piezas copiadas ya no están.");
        // De un proyecto con otras tallas: se pasan a las de aquí (la talla base de aquí y los saltos de las que se llaman igual).
        if (!source.Sizes.Equals(doc.Sizes))
        {
            new SetSizeTableCommand(doc.Sizes.Names, doc.Sizes.BaseIndex, keepShapes: true).Do(source);
            pieces = pieces.Select(p => source.PieceOf(p.Id)).ToArray();
        }
        return new ApplyEditCommand(pieces.Length == 1 ? "Pegar pieza" : "Pegar piezas", d =>
        {
            var batch = new EditBatch();
            CopyInto(d, batch, source, pieces, offset, out _);
            return batch;
        });
    }

    /// <summary>Copia piezas de un documento a otro (o al mismo) con identificadores nuevos. <paramref name="lineMap"/>: línea de antes → línea nueva.</summary>
    internal static void CopyInto(PatternDocument d, EditBatch batch, PatternDocument source, IReadOnlyList<PieceEntity> pieces, Vec2 offset, out Dictionary<int, int> lineMap)
    {
                var lines = pieces.SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))
            .Concat(p.Pleats.SelectMany(pl => pl.LineIds)).Concat(p.Gathers.SelectMany(g => g.BastingLineIds))
            .Concat(p.Gathers.Select(g => g.TargetLineId).OfType<int>())).Distinct().Where(id => source.FindLine(id) is not null).ToArray();
        var points = lines.SelectMany(id => source.FindLine(id)!.PointIds).Distinct().ToArray();
        var pointMap = new Dictionary<int, int>();
        foreach (var id in points)
        {
            var p = source.FindPoint(id)!;
            pointMap[id] = batch.NewId(d);
            batch.AddedPoints.Add((pointMap[id], p.Position + offset, p.Grade));
            batch.PointInfos[pointMap[id]] = source.InfoOfPoint(id);
        }
        lineMap = [];
        foreach (var id in lines)
        {
            var l = source.FindLine(id)!;
            lineMap[id] = batch.NewId(d);
            batch.AddedLines.Add(new LineEntity(lineMap[id], l.PointIds.Select(x => pointMap[x]).ToArray(), l.Kind, l.Corners, l.Name, l.Label));
        }
        foreach (var id in pointMap.Values) batch.PointInfos[id] = batch.PointInfos[id].Copied(lineMap);
        var map = lineMap;
        int L(int id) => map[id];
        foreach (var p in pieces)
        {
            var gathers = p.Gathers.Where(g => pointMap.ContainsKey(g.StartPointId) && pointMap.ContainsKey(g.EndPointId))
                .Select(g => g with
                {
                    StartPointId = pointMap[g.StartPointId],
                    EndPointId = pointMap[g.EndPointId],
                    TargetLineId = g.TargetLineId is int t && map.TryGetValue(t, out var nt) ? nt : null,
                    BastingLineIds = g.BastingLineIds.Select(L).ToArray(),
                }).ToArray();
            var newPiece = batch.NewId(d);
            batch.PieceInfos[newPiece] = source.InfoOfPiece(p.Id);
            batch.AddedPieces.Add(new PieceEntity(newPiece, p.Name,
                p.Edges.Select(e => e with { LineId = L(e.LineId) }).ToArray(), p.SeamMm,
                p.Notches.Select(n => n with
                {
                    LineId = L(n.LineId),
                    Type = Math.Min(n.Type, d.NotchTypes.Count),
                    CrossLineId = map.TryGetValue(n.CrossLineId, out var crossing) ? crossing : 0,
                }).ToArray(),
                p.GrainStart + offset, p.GrainEnd + offset,
                p.Internals.Select(i => i with { LineId = L(i.LineId) }).ToArray(),
                p.Drills.Select(x => x with { Position = x.Position + offset }).ToArray(),
                p.Annotations.Select(a => a with { Position = a.Position + offset }).ToArray(),
                p.Darts.Where(x => pointMap.ContainsKey(x.ApexPointId)).Select(x => x with { ApexPointId = pointMap[x.ApexPointId], LegALineId = L(x.LegALineId), LegBLineId = L(x.LegBLineId) }).ToArray(),
                p.Pleats.Select(pl => pl with { LineIds = pl.LineIds.Select(L).ToArray() }).ToArray(),
                gathers, (p.Style with { Corners = p.Style.Corners.Where(c => !c.IsMatch && pointMap.ContainsKey(c.PointId)).Select(c => c with { NotchType = Math.Min(c.NotchType, d.NotchTypes.Count) }).ToArray() })
                    .Mapped(id => pointMap.GetValueOrDefault(id, id), id => map.GetValueOrDefault(id, id))));
        }
    }
}
