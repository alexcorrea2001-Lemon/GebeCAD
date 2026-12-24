using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Verification;

/// <summary>Costuras que se recorren seguidas, de una o de varias piezas, cada una en su sentido. <c>SkipPleats</c>: lo que se mete en los pliegues no cuenta.</summary>
public sealed record WalkSide(IReadOnlyList<CurvePart> Parts, bool SkipPleats = true)
{
    /// <summary>Trozos que se saltan (0.54): de un sitio a otro, en la misma costura o en dos de las elegidas.</summary>
    public IReadOnlyList<((int LineId, Vec2 At) From, (int LineId, Vec2 At) To)> Skips { get; init; } = [];
}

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
        if (still.Parts.Any(p => moving.Parts.Any(m => m.LineId == p.LineId))) throw new ArgumentException("Las costuras de los dos lados tienen que ser distintas.");
        return new SeamWalk(Side(doc, still), Side(doc, moving));
    }

    /// <summary>
    /// La costura empezando por la punta más cercana a ese sitio. No se adivina por dónde se une una pieza con la siguiente: el delantero y la espalda se juntan
    /// por la axila o por el hombro según lo que se cosa.
    /// </summary>
    public static CurvePart StartingNear(PatternDocument doc, int lineId, Vec2 at)
    {
        var poly = doc.LinePolyline(doc.LineOf(lineId));
        return new CurvePart(lineId, Polyline.Closest(poly, at).Along > Polyline.Length(poly) / 2);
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

    /// <summary>Un lado: sus costuras, una detrás de otra.</summary>
    public static WalkRoute Side(PatternDocument doc, WalkSide side)
    {
        if (side.Parts.Count == 0) throw new ArgumentException("Elige las costuras que se recorren.");
        var spans = new List<WalkSpan>();
        var (joints, notches) = (new List<double>(), new List<double>());
        var walked = 0.0;
        var skips = SkipsOf(doc, side);
        var passed = 0.0;
        int? before = null;
        foreach (var part in side.Parts)
        {
            var piece = OwnerOf(doc, part.LineId);
            if (spans.Count > 0 && piece?.Id != before) joints.Add(walked);
            before = piece?.Id;
            var poly = doc.LinePolyline(doc.LineOf(part.LineId));
            if (part.Reversed) poly = [.. poly.Reverse()];
            var length = Polyline.Length(poly);
            // Los trozos que quedan al quitar lo que se mete en cada pliegue.
            var away = side.SkipPleats && piece is not null ? Pleated(doc, piece, poly) : [];
            var start = passed;
            passed += length;
            var mine = skips.Ranges.Select(r => (From: Math.Max(r.From - start, 0), To: Math.Min(r.To - start, length))).Where(r => r.To - r.From > 0.01);
            away = [.. new WalkSkips(away.Concat(mine)).Ranges];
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
        if (spans.Count == 0) throw new ArgumentException("Todo lo elegido se salta o se mete en los pliegues.");
        return new WalkRoute(spans, joints, [.. notches.Order()]);
    }

    /// <summary>Por dónde van los trozos saltados a mano, para dibujarlos.</summary>
    public static IReadOnlyList<IReadOnlyList<Vec2>> Skipped(PatternDocument doc, WalkSide side)
    {
        var list = new List<IReadOnlyList<Vec2>>();
        var start = 0.0;
        var skips = SkipsOf(doc, side).Ranges;
        foreach (var part in side.Parts)
        {
            var poly = doc.LinePolyline(doc.LineOf(part.LineId));
            if (part.Reversed) poly = [.. poly.Reverse()];
            var length = Polyline.Length(poly);
            foreach (var (from, to) in skips)
                if (Math.Min(to - start, length) - Math.Max(from - start, 0) > 0.01) list.Add(Polyline.Between(poly, Math.Max(from - start, 0), Math.Min(to - start, length)));
            start += length;
        }
        return list;
    }

    /// <summary>Los trozos saltados a mano, medidos desde el principio del lado.</summary>
    private static WalkSkips SkipsOf(PatternDocument doc, WalkSide side)
    {
        double? Raw((int LineId, Vec2 At) spot)
        {
            var before = 0.0;
            foreach (var part in side.Parts)
            {
                var poly = doc.LinePolyline(doc.LineOf(part.LineId));
                var length = Polyline.Length(poly);
                if (part.LineId == spot.LineId)
                {
                    var along = Polyline.Closest(poly, spot.At).Along;
                    return before + (part.Reversed ? length - along : along);
                }
                before += length;
            }
            return null;
        }
        return new WalkSkips(side.Skips.Select(x => (Raw(x.From), Raw(x.To))).Where(x => x.Item1 is not null && x.Item2 is not null).Select(x => (x.Item1!.Value, x.Item2!.Value)));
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
        var last = (changeMoving ? moving : still).Parts[^1];
        return LineEdits.ChangeLength(doc, last.LineId, atStart: last.Reversed, LengthMode.Add, by);
    }
}
