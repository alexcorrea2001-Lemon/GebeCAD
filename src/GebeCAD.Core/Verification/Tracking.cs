using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Verification;

public enum PointFilter
{
    All,
    Graded,
    LineEnds,
    Intermediate,
    Notches,
    Loose,
}

public enum LineFilter
{
    All,
    Contour,
    Internal,
}

/// <summary>Sitio por el que pasa el seguimiento: un punto, un piquete, o los dos si el piquete está en el punto.</summary>
public readonly record struct TrackPoint(int? PieceId, int? LineId, int? PointId, int? NotchIndex, Vec2 At);

/// <summary>
/// Seguimiento (0.37): puntos y líneas de una pieza en orden, en el sentido del reloj, y al final los de dentro. Sin pieza (null), los
/// que no son de ninguna.
/// </summary>
public static class Tracking
{
    private const double SameSpotMm = 0.05;

    public static IReadOnlyList<TrackPoint> Points(PatternDocument doc, int? pieceId, PointFilter filter)
    {
        var list = new List<TrackPoint>();
        var seen = new HashSet<int>();
        var ends = new HashSet<int>();
        void Walk(int lineId, bool backwards, IReadOnlyList<(int Index, double Along, Vec2 At)> notches)
        {
            var line = doc.LineOf(lineId);
            ends.Add(line.StartPointId);
            ends.Add(line.EndPointId);
            var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
            var stops = line.PointIds.Select((id, i) => (Along: alongs[i], Point: (int?)id, Notch: (int?)null, At: doc.PointOf(id).Position))
                .Concat(notches.Where(n => line.PointIds.All(id => doc.PointOf(id).Position.DistanceTo(n.At) > SameSpotMm)).Select(n => (n.Along, Point: (int?)null, Notch: (int?)n.Index, n.At)))
                .OrderBy(s => s.Along);
            foreach (var s in backwards ? stops.Reverse() : stops)
                if (s.Point is not int id || seen.Add(id)) list.Add(new TrackPoint(pieceId, lineId, s.Point, s.Notch, s.At));
        }

        if (pieceId is int owner)
        {
            var piece = doc.PieceOf(owner);
            var notches = piece.Notches.Select((n, i) => (Notch: n, Index: i, At: NotchAt(doc, n))).Where(x => x.At is not null).ToArray();
            foreach (var (line, backwards) in Clockwise(doc, piece))
                Walk(line, backwards, [.. notches.Where(x => x.Notch.LineId == line).Select(x => (x.Index, doc.NotchPosition(x.Notch), x.At!.Value))]);
            // El piquete que cae en un punto va con él.
            for (var i = 0; i < list.Count; i++)
                if (list[i].NotchIndex is null)
                    foreach (var x in notches)
                        if (x.At!.Value.DistanceTo(list[i].At) <= SameSpotMm) list[i] = list[i] with { NotchIndex = x.Index };
            foreach (var inner in piece.Internals) Walk(inner.LineId, false, []);
            foreach (var id in doc.MarksOf(piece)) if (seen.Add(id)) list.Add(new TrackPoint(pieceId, null, id, null, doc.PointOf(id).Position));
        }
        else
        {
            var taken = doc.Pieces.SelectMany(p => LinesOf(p)).ToHashSet();
            var marks = doc.Pieces.SelectMany(doc.MarksOf).ToHashSet();
            foreach (var id in taken) seen.UnionWith(doc.LineOf(id).PointIds);
            foreach (var line in doc.Lines.Where(l => !taken.Contains(l.Id))) Walk(line.Id, false, []);
            foreach (var p in doc.Points) if (!marks.Contains(p.Id) && seen.Add(p.Id)) list.Add(new TrackPoint(null, null, p.Id, null, p.Position));
        }
        return [.. list.Where(t => filter switch
        {
            PointFilter.Graded => t.PointId is int id && doc.PointOf(id).Grade is not null,
            PointFilter.LineEnds => t.PointId is int id && ends.Contains(id),
            PointFilter.Intermediate => t.PointId is int id && t.LineId is not null && !ends.Contains(id),
            PointFilter.Notches => t.NotchIndex is not null,
            PointFilter.Loose => t.LineId is null,
            _ => true,
        })];
    }

    private static Vec2? NotchAt(PatternDocument doc, Notch n)
    {
        if (doc.FindLine(n.LineId) is not { } line) return null;
        var poly = doc.LinePolyline(line);
        return Polyline.AtDistance(poly, Math.Clamp(doc.NotchPosition(n), 0, Polyline.Length(poly))).Point;
    }

    private static IEnumerable<int> LinesOf(PieceEntity piece) => piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId));

    /// <summary>Líneas del contorno en el sentido del reloj, y si se recorren al revés de como están dibujadas.</summary>
    private static IEnumerable<(int Line, bool Backwards)> Clockwise(PatternDocument doc, PieceEntity piece) =>
        Polygon.SignedArea(doc.PieceSewLine(piece)) < 0 ? piece.Edges.Select(e => (e.LineId, e.Reversed)) : piece.Edges.Reverse().Select(e => (e.LineId, !e.Reversed));

    public static IReadOnlyList<int> Lines(PatternDocument doc, int? pieceId, LineFilter filter)
    {
        if (pieceId is not int id)
        {
            var taken = doc.Pieces.SelectMany(LinesOf).ToHashSet();
            return filter == LineFilter.All ? [.. doc.Lines.Select(l => l.Id).Where(l => !taken.Contains(l))] : [];
        }
        var piece = doc.PieceOf(id);
        return [.. filter == LineFilter.Internal ? [] : Clockwise(doc, piece).Select(e => e.Line), .. filter == LineFilter.Contour ? [] : piece.Internals.Select(i => i.LineId)];
    }

    /// <summary>El siguiente (o el anterior, con −1), dando la vuelta. Si el actual no está, el primero.</summary>
    public static T? Step<T>(IReadOnlyList<T> list, T current, int direction)
    {
        if (list.Count == 0) return default;
        var at = list.ToList().IndexOf(current);
        return at < 0 ? list[0] : list[((at + direction) % list.Count + list.Count) % list.Count];
    }

    /// <summary>Puntos que tiene la pieza: los de su contorno, los de sus líneas de dentro y sus marcas.</summary>
    public static int PointCount(PatternDocument doc, int pieceId) => Points(doc, pieceId, PointFilter.All).Count(t => t.PointId is not null);
}

/// <summary>Qué datos se enseñan en el dibujo.</summary>
[Flags]
public enum InfoShow
{
    None = 0,
    Numbers = 1,
    Rules = 2,
    Notches = 4,
    Attributes = 8,
    LineNames = 16,
    LineLabels = 32,
}

/// <summary>Rótulos con los datos de puntos y líneas (0.37).</summary>
public static class InfoLabels
{
    public static IReadOnlyList<(Vec2 At, string Text)> Of(PatternDocument doc, InfoShow show)
    {
        var list = new List<(Vec2, string)>();
        if (show == InfoShow.None) return list;
        if ((show & (InfoShow.Numbers | InfoShow.Rules | InfoShow.Notches | InfoShow.Attributes)) != 0)
        {
            var done = new HashSet<int>();
            foreach (var t in doc.PiecesOnTable.Select(p => (int?)p.Id).Append(null).SelectMany(p => Tracking.Points(doc, p, PointFilter.All)))
                if ((t.PointId is not int id || done.Add(id)) && Describe(doc, t, show) is { Length: > 0 } text) list.Add((t.At, text));
        }
        if ((show & (InfoShow.LineNames | InfoShow.LineLabels)) != 0)
        {
            var hidden = doc.HiddenGeometry().Lines;
            var inner = doc.Pieces.SelectMany(p => p.Internals.Select(i => i.LineId)).ToHashSet();
            foreach (var line in doc.Lines.Where(l => !hidden.Contains(l.Id)))
            {
                var parts = new List<string>();
                if (show.HasFlag(InfoShow.LineNames) && line.Name is { } name) parts.Add(name);
                if (show.HasFlag(InfoShow.LineLabels) && inner.Contains(line.Id)) parts.Add(line.Label ?? LineLabels.Default);
                if (parts.Count == 0) continue;
                var poly = doc.LinePolyline(line);
                list.Add((Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, string.Join(" · ", parts)));
            }
        }
        return list;
    }

    /// <summary>Los datos de un punto en una línea: «nº 7 · regla 3 · piq. 2 · Z».</summary>
    public static string Describe(PatternDocument doc, TrackPoint at, InfoShow show)
    {
        var parts = new List<string>();
        if (at.PointId is int id)
        {
            var info = doc.InfoOfPoint(id);
            if (show.HasFlag(InfoShow.Numbers) && info.Number is int number) parts.Add($"nº {number}");
            if (show.HasFlag(InfoShow.Rules) && doc.PointOf(id).Grade is not null) parts.Add(doc.RuleNumberOf(id) is int rule ? $"regla {rule}" : "escalado");
        }
        if (show.HasFlag(InfoShow.Notches) && at is { PieceId: int piece, NotchIndex: int notch } && doc.FindPiece(piece) is { } p && notch < p.Notches.Count)
            parts.Add($"piq. {p.Notches[notch].Type}");
        if (show.HasFlag(InfoShow.Attributes) && at.PointId is int point && doc.InfoOfPoint(point).Attributes is { Length: > 0 } letters) parts.Add(letters);
        return string.Join(" · ", parts);
    }
}
