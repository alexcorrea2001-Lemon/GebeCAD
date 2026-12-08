using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pieza que recibe holgura: su línea de referencia (pecho, cadera…), las líneas de su costado o costados y su parte.</summary>
public sealed record EasePiece(int PieceId, int? ReferenceLineId, IReadOnlyList<int> SideLineIds, double? Percent, double? ForcedMm,
    bool WholeOnOneSide = false);

public enum EaseMode
{
    Gradual,
    Uniform,
    Span,
}

/// <summary>Lo que recibe cada costado de una pieza (mm).</summary>
public sealed record EaseShare(int PieceId, double PerSideMm, bool Forced);

public static class Ease
{
    /// <summary>
    /// Lo que recibe cada costado: la holgura total se reparte por porcentaje (las piezas sin porcentaje se reparten a
    /// partes iguales lo que falta hasta 100) y cada costado recibe total × % ÷ 2 (en un medio patrón, su único
    /// costado; en una pieza entera, cada uno de los dos). Un valor forzado sustituye al reparto en esa pieza.
    /// </summary>
    public static IReadOnlyList<EaseShare> Plan(IReadOnlyList<EasePiece> pieces, double totalMm)
    {
        if (pieces.Count == 0) throw new ArgumentException("Elige al menos una pieza.");
        if (pieces.Any(p => p.Percent is double pct && (!double.IsFinite(pct) || pct < 0))) throw new ArgumentException("Los porcentajes no pueden ser negativos.");
        var given = pieces.Sum(p => p.Percent ?? 0);
        if (given > 100 + 1e-9) throw new ArgumentException("Los porcentajes suman más de 100.");
        var free = pieces.Count(p => p.Percent is null);
        var each = free > 0 ? (100 - given) / free : 0;
        return pieces.Select(p => p.ForcedMm is double forced
            ? new EaseShare(p.PieceId, forced, true)
            : new EaseShare(p.PieceId, totalMm * (p.Percent ?? each) / 100 / (p.WholeOnOneSide ? 1 : 2), false)).ToArray();
    }

    /// <summary>¿Es medio patrón (al doblez)? Lo es si solo tiene un costado entre las líneas elegidas.</summary>
    public static bool IsHalfPattern(PatternDocument doc, PieceEntity piece, IReadOnlyList<int> sideLineIds) =>
        Chains(doc, piece, sideLineIds).Count == 1;

    /// <summary>Tramos del contorno elegidos, agrupados en costados (tramos seguidos), en el sentido de la pieza.</summary>
    private static List<List<int>> Chains(PatternDocument doc, PieceEntity piece, IReadOnlyList<int> sideLineIds)
    {
        var n = piece.Edges.Count;
        var chosen = Enumerable.Range(0, n).Where(i => sideLineIds.Contains(piece.Edges[i].LineId)).ToHashSet();
        if (chosen.Count == 0 || chosen.Count < sideLineIds.Distinct().Count())
            throw new ArgumentException("Las líneas del costado tienen que ser del contorno de la pieza.");
        if (chosen.Count == n) throw new ArgumentException("El costado no puede ser todo el contorno.");
        var chains = new List<List<int>>();
        foreach (var i in chosen.Where(i => !chosen.Contains((i - 1 + n) % n)))
        {
            var chain = new List<int>();
            for (var k = i; chosen.Contains(k) && chain.Count < n; k = (k + 1) % n) chain.Add(k);
            chains.Add(chain);
        }
        return chains;
    }

    /// <summary>Un costado: su recorrido (antes de partir nada), el sitio de la línea de referencia, la dirección hacia fuera y cuánto se mueve.</summary>
    private sealed record Side(int PieceId, IReadOnlyList<Vec2> Path, double AtReference, Vec2 Outward, double AmountMm);

    /// <summary>
    /// Aplica la holgura a todas las piezas de una vez (un solo deshacer). Cada costado se desplaza hacia fuera
    /// (hacia dentro si la holgura es negativa) desde el cruce con la línea de referencia: con degradado hasta cero en
    /// sus extremos, igual en todo el costado, o solo entre dos sitios.
    /// </summary>
    public static ICommand Apply(PatternDocument doc, IReadOnlyList<EasePiece> pieces, double totalMm, EaseMode mode, (Vec2 A, Vec2 B)? span = null)
    {
        if (!double.IsFinite(totalMm) || Math.Abs(totalMm) < LineEdits.SameSpotMm) throw new ArgumentException("Escribe una holgura distinta de 0 (cm).");
        if (mode == EaseMode.Span && span is null) throw new ArgumentException("Marca los dos sitios del costado entre los que va la holgura.");
        var shares = Plan(pieces, totalMm);
        var sides = new List<Side>();
        var splits = new List<(int PieceId, Vec2 At)>();
        for (var k = 0; k < pieces.Count; k++)
        {
            var ep = pieces[k];
            var piece = doc.PieceOf(ep.PieceId);
            IReadOnlyList<Vec2>? reference = ep.ReferenceLineId is int refId && doc.FindLine(refId) is { } refLine ? doc.LinePolyline(refLine) : null;
            if (reference is null && mode == EaseMode.Gradual)
                throw new ArgumentException("Para el degradado haz clic en la línea de referencia (pecho, cadera…), o marca «Igual en todo el costado».");
            var polys = doc.PieceEdgePolylines(piece);
            var sew = doc.PieceSewLine(piece);
            var chains = Chains(doc, piece, ep.SideLineIds);
            if (ep.WholeOnOneSide && chains.Count != 1)
                throw new ArgumentException("Con «Pieza entera: toda la holgura en un costado» elige un solo costado.");
            foreach (var chain in chains)
            {
                var path = Polyline.Dedupe([.. chain.SelectMany(i => polys[i])]);
                double at;
                if (reference is null) at = Polyline.Length(path) / 2;
                else
                {
                    var hits = Polyline.Intersections(reference, path);
                    if (hits.Count == 0) throw new ArgumentException("La línea de referencia no corta el costado.");
                    at = Polyline.Closest(path, hits[0]).Along;
                }
                var (point, tangent) = Polyline.AtDistance(path, at);
                var outward = new Vec2(-tangent.Y, tangent.X);
                if (Polygon.Contains(sew, point + outward * 0.5)) outward = outward * -1;
                sides.Add(new Side(ep.PieceId, path, at, outward, shares[k].PerSideMm));
                if (mode == EaseMode.Gradual) splits.Add((ep.PieceId, point));
                if (mode == EaseMode.Span)
                    foreach (var p in new[] { span!.Value.A, span.Value.B }) splits.Add((ep.PieceId, Polyline.Closest(path, p).Point));
            }
        }

        var steps = splits.Select(sp => (Func<PatternDocument, ICommand>)(d => PieceOpen.SplitAt(d, sp.PieceId, sp.At))).ToList();
        steps.Add(d => new ApplyEditCommand("Holgura", dd => Move(dd, sides, mode, span)));
        return new SequenceCommand("Holgura", [.. steps]);
    }

    private static EditBatch Move(PatternDocument d, IReadOnlyList<Side> sides, EaseMode mode, (Vec2 A, Vec2 B)? span)
    {
        var batch = new EditBatch();
        foreach (var side in sides)
        {
            var piece = d.PieceOf(side.PieceId);
            var length = Polyline.Length(side.Path);
            var (lo, hi) = span is { } sp
                ? (Math.Min(Polyline.Closest(side.Path, sp.A).Along, Polyline.Closest(side.Path, sp.B).Along),
                   Math.Max(Polyline.Closest(side.Path, sp.A).Along, Polyline.Closest(side.Path, sp.B).Along))
                : (0, length);
            // Los puntos del costado: los de los tramos que están sobre su recorrido de antes.
            var ids = piece.Edges.Select(e => d.LineOf(e.LineId))
                .Where(l => l.PointIds.All(id => Polyline.Closest(side.Path, d.PointOf(id).Position).Distance <= LineEdits.SameSpotMm))
                .SelectMany(l => l.PointIds).Distinct();
            foreach (var id in ids)
            {
                var p = d.PointOf(id);
                var s = Polyline.Closest(side.Path, p.Position).Along;
                var f = mode switch
                {
                    EaseMode.Uniform => 1,
                    EaseMode.Span => s >= lo - 1e-6 && s <= hi + 1e-6 ? 1 : 0,
                    _ => s <= side.AtReference
                        ? side.AtReference < 1e-9 ? 1 : 0.5 * (1 + Math.Cos(Math.PI * (side.AtReference - s) / side.AtReference))
                        : length - side.AtReference < 1e-9 ? 1 : 0.5 * (1 + Math.Cos(Math.PI * (s - side.AtReference) / (length - side.AtReference))),
                };
                if (Math.Abs(f) < 1e-12) continue;
                var from = batch.MovedPoints.TryGetValue(id, out var already) ? already : p.Position;
                batch.MovedPoints[id] = from + side.Outward * (side.AmountMm * f);
            }
        }
        if (batch.MovedPoints.Count == 0) throw new ArgumentException("No hay ningún punto del costado que mover.");
        return batch;
    }
}
