using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// 0.46: escalado rápido. La pieza entera crece en proporción: se dice cuánto gana de ancho y de alto en cada salto de talla (en mm
/// o en tanto por ciento de la talla base) y cada punto se lleva la parte que le toca por su sitio.
/// </summary>
public static class QuickGrade
{
    /// <summary>Ancho (X) y alto (Y) de la pieza, por la costura, en cada talla con ese crecimiento.</summary>
    public static IReadOnlyList<Vec2> Sizes(PatternDocument doc, int pieceId, IReadOnlyList<double> width, IReadOnlyList<double> height, bool percent)
    {
        var (min, max) = Box(doc, doc.PieceOf(pieceId));
        var size = max - min;
        return [.. Totals(doc, size, width, height, percent).Select(t => size + t)];
    }

    /// <summary>
    /// Escala esas piezas. <paramref name="anchor"/>: qué sitio de la pieza no se mueve, de 0 a 1 (0 = izquierda o abajo; 0,5 = el centro).
    /// Sustituye al escalado que tuvieran.
    /// </summary>
    public static ICommand Make(PatternDocument doc, IReadOnlyList<int> pieceIds, IReadOnlyList<double> width, IReadOnlyList<double> height, bool percent, Vec2 anchor)
    {
        if (pieceIds.Count == 0) throw new ArgumentException("Elige la pieza que quieres escalar.");
        if (doc.Sizes.StepCount == 0) throw new ArgumentException("Solo hay una talla: añade tallas en «Tabla de tallas».");
        if (width.Concat(height).All(v => v == 0)) throw new ArgumentException("Escribe cuánto crece la pieza en cada talla.");
        var batch = new EditBatch();
        foreach (var id in pieceIds.Distinct())
        {
            var piece = doc.PieceOf(id);
            var (min, max) = Box(doc, piece);
            var size = max - min;
            var totals = Totals(doc, size, width, height, percent);
            for (var k = 0; k < totals.Length; k++)
                if ((size + totals[k]).X <= 0.1 * size.X || (size + totals[k]).Y <= 0.1 * size.Y)
                    throw new ArgumentException($"Con ese crecimiento, «{piece.Name}» se queda sin medida en la talla {doc.Sizes.Names[k]}.");
            var still = new Vec2(min.X + size.X * anchor.X, min.Y + size.Y * anchor.Y);
            Vec2[]? Rule(Vec2 at)
            {
                var part = new Vec2((at.X - still.X) / size.X, (at.Y - still.Y) / size.Y);
                Vec2[] steps = [.. Grading.FromTotals([.. totals.Select(t => new Vec2(t.X * part.X, t.Y * part.Y))], doc.Sizes).Select(s => new Vec2(Math.Round(s.X, 6) + 0.0, Math.Round(s.Y, 6) + 0.0))];
                return steps.All(s => s == Vec2.Zero) ? null : steps;
            }

            foreach (var point in piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).SelectMany(l => doc.LineOf(l).PointIds).Distinct())
                batch.Regraded[point] = Rule(doc.PointOf(point).Position);
            batch.ReplacedPieces.Add(piece.WithNotches([.. piece.Notches.Select(n => n with { Grade = null })])
                .WithDrills([.. piece.Drills.Select(d => d with { Grade = Rule(d.Position) })]));
        }
        // Los puntos dejan de seguir la regla con número que tuvieran.
        var linked = batch.Regraded.Keys.Where(doc.PointRules.ContainsKey).ToArray();
        return new SequenceCommand("Escalado rápido",
            [.. linked.Select<int, Func<PatternDocument, ICommand>>(id => _ => new UnlinkGradeRuleCommand(id)), _ => new ApplyEditCommand("Escalado rápido", _ => batch)]);
    }

    private static Vec2[] Totals(PatternDocument doc, Vec2 size, IReadOnlyList<double> width, IReadOnlyList<double> height, bool percent)
    {
        if (width.Count != doc.Sizes.StepCount || height.Count != doc.Sizes.StepCount) throw new ArgumentException($"Hace falta un crecimiento por salto de talla ({doc.Sizes.StepCount}).");
        var steps = width.Zip(height, (w, h) => percent ? new Vec2(size.X * w / 100, size.Y * h / 100) : new Vec2(w, h)).ToArray();
        return Grading.ToTotals(steps, doc.Sizes);
    }

    /// <summary>Lo que ocupa la pieza; una simétrica (0.49), entera: lo que crece es de la pieza, no de cada mitad.</summary>
    private static (Vec2 Min, Vec2 Max) Box(PatternDocument doc, PieceEntity piece)
    {
        var sew = doc.Whole.PieceSewLine(doc.Whole.PieceOf(piece.Id));
        return (new(sew.Min(p => p.X), sew.Min(p => p.Y)), new(sew.Max(p => p.X), sew.Max(p => p.Y)));
    }
}
