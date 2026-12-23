using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Verification;

/// <summary>Costuras que se recorren seguidas, de una o de varias piezas. <c>OtherEnd</c>: empezando por la otra punta. <c>SkipPleats</c>: lo que se mete en los pliegues no cuenta.</summary>
public sealed record WalkSide(IReadOnlyList<int> Lines, bool OtherEnd = false, bool SkipPleats = true);

/// <summary>Un trozo del recorrido: de qué pieza es, por dónde va y a qué distancia del principio empieza. <c>PieceOnLeft</c>: por qué lado queda la pieza al recorrerlo.</summary>
public sealed record WalkSpan(int? PieceId, int LineId, IReadOnlyList<Vec2> Path, double Start, bool? PieceOnLeft)
{
    public double Length { get; } = Polyline.Length(Path);
}

/// <summary>Un lado del recorrido: sus trozos, lo que mide, dónde se une una pieza con la siguiente y dónde están sus piquetes.</summary>
public sealed class WalkRoute(IReadOnlyList<WalkSpan> spans, IReadOnlyList<double> joints, IReadOnlyList<double> notches)
{
    public IReadOnlyList<WalkSpan> Spans => spans;
    public double Length { get; } = spans[^1].Start + spans[^1].Length;
    public IReadOnlyList<double> Joints => joints;
    public IReadOnlyList<double> Notches => notches;

    public WalkSpan SpanAt(double s) => spans.LastOrDefault(p => p.Start <= s + 1e-9) ?? spans[0];

    public (Vec2 Point, Vec2 Tangent) At(double s)
    {
        var span = SpanAt(s);
        return Polyline.AtDistance(span.Path, Math.Clamp(s - span.Start, 0, span.Length));
    }

    /// <summary>La distancia recorrida en el sitio más cercano a un punto.</summary>
    public double Closest(Vec2 p) => spans.Select(s => (s.Start, Hit: Polyline.Closest(s.Path, p))).MinBy(x => x.Hit.Distance) is var best ? best.Start + best.Hit.Along : 0;
}

/// <summary>
/// 0.48: caminar una costura contra otra cuando cada una puede pasar por varias piezas («Multiple pieces can be walked against multiple pieces»): la copa de la
/// manga contra la sisa del delantero y la de la espalda, sin juntarlas antes.
/// </summary>
public sealed class SeamWalk
{
    private SeamWalk(WalkRoute still, WalkRoute moving) => (Still, Moving) = (still, moving);

    public WalkRoute Still { get; }
    public WalkRoute Moving { get; }

    public static SeamWalk Of(PatternDocument doc, WalkSide still, WalkSide moving)
    {
        if (still.Lines.Intersect(moving.Lines).Any()) throw new ArgumentException("Las costuras de los dos lados tienen que ser distintas.");
        var (a, b) = Both(doc, still, moving);
        return new SeamWalk(Route(doc, still, a), Route(doc, moving, b));
    }

    /// <summary>
    /// El sentido de los dos lados: con la pieza a un lado en uno y al otro en el otro, que es como quedan al coserlas, y así empiezan por la misma punta. Manda
    /// el orden en que se eligieron las de varias líneas; una línea sola se acomoda a la otra.
    /// </summary>
    private static (IReadOnlyList<CurvePart> Still, IReadOnlyList<CurvePart> Moving) Both(PatternDocument doc, WalkSide still, WalkSide moving)
    {
        // El sentido de partida, sin contar si se pide empezar por la otra punta.
        bool? Left(WalkSide side, IReadOnlyList<CurvePart> parts) => OnLeft(doc, side.OtherEnd ? parts[^1].LineId : parts[0].LineId, side.OtherEnd ? !parts[^1].Reversed : parts[0].Reversed);
        if (still.Lines.Distinct().Count() == 1 && moving.Lines.Distinct().Count() > 1)
        {
            var m = Parts(doc, moving, false);
            return (Parts(doc, still, !(Left(moving, m) ?? false)), m);
        }
        var s = Parts(doc, still, true);
        return (s, Parts(doc, moving, !(Left(still, s) ?? true)));
    }

    /// <summary>Cómo se pone la pieza que camina para que su costura, a esa distancia, quede sobre la quieta y la pieza por fuera de ella.</summary>
    public Affine2 Place(double s)
    {
        var (a, b) = (Still.At(s), Moving.At(s));
        var turn = Affine2.Rotation(b.Point, Math.Atan2(a.Tangent.Y, a.Tangent.X) - Math.Atan2(b.Tangent.Y, b.Tangent.X)).Then(Affine2.Translation(a.Point - b.Point));
        // Si las dos quedan por el mismo lado, una taparía a la otra: la que camina se voltea.
        return Still.SpanAt(s).PieceOnLeft is bool x && Moving.SpanAt(s).PieceOnLeft is bool y && x == y ? turn.Then(Affine2.Reflection(a.Point, a.Point + a.Tangent)) : turn;
    }

    private static PieceEntity? OwnerOf(PatternDocument doc, int lineId) => doc.PiecesOnTable.FirstOrDefault(p => p.UsesLine(lineId));

    /// <summary>¿Por qué lado queda la pieza al recorrer esa línea en ese sentido? null si la línea no es de ninguna.</summary>
    private static bool? OnLeft(PatternDocument doc, int lineId, bool reversed)
    {
        if (OwnerOf(doc, lineId) is not { } piece) return null;
        var forward = piece.Edges[piece.EdgeIndexOf(lineId)].Reversed == reversed;
        return Polygon.SignedArea(doc.PieceSewLine(piece)) >= 0 == forward;
    }

    /// <summary>
    /// Cada línea y su sentido, en el orden en que se eligieron. Donde dos piezas se tocan, seguidas; si están separadas, con la pieza siempre
    /// por el mismo lado, que es como quedan al coserlas. Con una sola línea, dejando la pieza a la izquierda o a la derecha.
    /// </summary>
    private static IReadOnlyList<CurvePart> Parts(PatternDocument doc, WalkSide side, bool leftFirst)
    {
        var parts = CurveReshape.Parts(doc, side.Lines).ToArray();
        if (parts.Length == 1 && OnLeft(doc, parts[0].LineId, false) is bool left) parts[0] = parts[0] with { Reversed = left != leftFirst };
        var gaps = CurveReshape.Gaps(doc, side.Lines);
        if (gaps.Count > 0 && OnLeft(doc, parts[0].LineId, parts[0].Reversed) is bool first)
            for (var i = 1; i < parts.Length; i++)
                if (OnLeft(doc, parts[i].LineId, parts[i].Reversed) is bool own && own != first && OwnerOf(doc, parts[i].LineId)?.Id != OwnerOf(doc, parts[i - 1].LineId)?.Id)
                    parts[i] = parts[i] with { Reversed = !parts[i].Reversed };
        return side.OtherEnd ? [.. parts.Reverse().Select(p => p with { Reversed = !p.Reversed })] : parts;
    }

    /// <summary>Un lado solo.</summary>
    public static WalkRoute Side(PatternDocument doc, WalkSide side) => Route(doc, side, Parts(doc, side, true));

    private static WalkRoute Route(PatternDocument doc, WalkSide side, IReadOnlyList<CurvePart> parts)
    {
        var spans = new List<WalkSpan>();
        var (joints, notches) = (new List<double>(), new List<double>());
        var walked = 0.0;
        int? before = null;
        foreach (var part in parts)
        {
            var piece = OwnerOf(doc, part.LineId);
            if (spans.Count > 0 && piece?.Id != before) joints.Add(walked);
            before = piece?.Id;
            var poly = doc.LinePolyline(doc.LineOf(part.LineId));
            if (part.Reversed) poly = [.. poly.Reverse()];
            var length = Polyline.Length(poly);
            // Los trozos que quedan al quitar lo que se mete en cada pliegue.
            var away = side.SkipPleats && piece is not null ? Pleated(doc, piece, poly) : [];
            var kept = new List<(double From, double To, double Start)>();
            var from = 0.0;
            foreach (var (a, b) in away.Append((length, length)))
            {
                if (a - from > 0.01) kept.Add((from, a, 0));
                from = Math.Max(from, b);
            }
            for (var i = 0; i < kept.Count; i++)
            {
                var (a, b, _) = kept[i];
                kept[i] = (a, b, walked);
                var path = b < length - 1e-6 ? Polyline.Split(poly, b).First : poly;
                if (a > 1e-6) path = Polyline.Split(path, a).Second;
                spans.Add(new WalkSpan(piece?.Id, part.LineId, path, walked, OnLeft(doc, part.LineId, part.Reversed)));
                walked += b - a;
            }
            foreach (var n in piece?.Notches.Where(n => n.LineId == part.LineId) ?? [])
            {
                var at = part.Reversed ? length - doc.NotchPosition(n) : doc.NotchPosition(n);
                if (kept.Where(k => at >= k.From - 0.01 && at <= k.To + 0.01).Select(k => (double?)(k.Start + at - k.From)).FirstOrDefault() is double s) notches.Add(s);
            }
        }
        if (spans.Count == 0) throw new ArgumentException("Esas costuras se meten enteras en los pliegues.");
        return new WalkRoute(spans, joints, [.. notches.Order()]);
    }

    /// <summary>Lo que se mete en cada pliegue de la pieza por ese borde: de su primera línea a la última.</summary>
    private static (double From, double To)[] Pleated(PatternDocument doc, PieceEntity piece, IReadOnlyList<Vec2> edge)
    {
        var list = new List<(double, double)>();
        foreach (var pleat in piece.Pleats)
        {
            double[] at = [.. pleat.LineIds.Select(doc.FindLine).OfType<LineEntity>().SelectMany(l => new[] { l.StartPointId, l.EndPointId })
                .Select(id => Polyline.Closest(edge, doc.PointOf(id).Position)).Where(h => h.Distance < 0.05).Select(h => h.Along)];
            if (at.Length > 1 && at.Max() - at.Min() > 0.01) list.Add((at.Min(), at.Max()));
        }
        return [.. list.OrderBy(x => x.Item1)];
    }

    /// <summary>
    /// «Mobile to Stat» y «Stat to Mobile»: mueve el final de la última costura de un lado para que mida en total lo mismo que el otro.
    /// </summary>
    public static ICommand MatchEnd(PatternDocument doc, WalkSide still, WalkSide moving, bool changeMoving)
    {
        var walk = Of(doc, still, moving);
        var by = (walk.Still.Length - walk.Moving.Length) * (changeMoving ? 1 : -1);
        if (Math.Abs(by) <= 0.02) throw new ArgumentException("Las dos costuras ya miden lo mismo.");
        var parts = Both(doc, still, moving);
        var last = (changeMoving ? parts.Moving : parts.Still)[^1];
        return LineEdits.ChangeLength(doc, last.LineId, atStart: last.Reversed, LengthMode.Add, by);
    }
}
