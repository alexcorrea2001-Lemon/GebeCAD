using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Digitizing;

/// <summary>Un lado como quedará en el patrón: sus puntos, por dónde va y lo que mide la costura. Sin puntos: es solo la punta de una esquina, y ahí no hay costura.</summary>
public sealed record PreviewSide(IReadOnlyList<Vec2> Points, IReadOnlyList<Vec2> Path, double LengthMm);

/// <summary>Una pieza de la foto tal como se va a crear (0.50), en los mm de la foto: el corte, la costura y los puntos de cada lado.</summary>
public sealed record PhotoPreview(IReadOnlyList<Vec2> Cut, IReadOnlyList<Vec2> Sew, IReadOnlyList<PreviewSide> Sides)
{
    /// <summary>Cuántos puntos lleva: los de las esquinas se comparten.</summary>
    public int PointCount => Sides.Sum(s => Math.Max(0, s.Points.Count - 1));

    /// <summary>Lados donde el margen no cabe (1.1.0): se quedan sin él y hay que mirarlos.</summary>
    public IReadOnlyList<int> Refused { get; init; } = [];

    /// <summary>Un aviso por cada margen que no cabe, con sus lados. <paramref name="margin"/> escribe el margen de un lado, con su unidad.</summary>
    public static IReadOnlyList<(int[] Sides, string Says)> Refusals(IReadOnlyList<int> refused, Func<int, string> margin) =>
        [.. refused.Order().GroupBy(margin).Select(g =>
        {
            int[] sides = [.. g];
            return (sides, sides.Length == 1
                ? $"En el lado {sides[0] + 1} no caben {g.Key} de margen: se queda sin él. Míralo antes de crear la pieza."
                : $"En los lados {string.Join(", ", sides.SkipLast(1).Select(i => i + 1))} y {sides[^1] + 1} no caben {g.Key} de margen: se quedan sin él. Míralos antes de crear la pieza.");
        })];

    /// <exception cref="ArgumentException">No se puede crear así; el mensaje dice por qué.</exception>
    internal static PhotoPreview Of(DigitizedPiece piece)
    {
        var doc = new PatternDocument();
        // Sin girar por el hilo ni hacer la otra mitad: lo que se enseña va encima de la foto. El nombre da igual aquí.
        double[] margins = [.. piece.Margins.Select((m, i) => i == piece.FoldSide ? 0 : m)];
        PhotoPattern.One(new PhotoPieceRequest("Pieza", piece.Sides, margins), Affine2.Identity).Do(doc);
        var made = doc.Pieces[0];
        // Las líneas se crean en el orden de los lados; las puntas de esquina no llevan.
        var plan = SeamInside.Plan(piece.Sides, margins);
        var lines = new Queue<PreviewSide>(doc.Lines.OrderBy(l => l.Id).Select(l => new PreviewSide(doc.LineVertices(l), doc.LinePolyline(l), doc.LineLength(l))));
        return new PhotoPreview(doc.PieceCutLine(made), doc.PieceSewLine(made), [.. plan.Paths.Select(p => p is null ? new PreviewSide([], [], 0) : lines.Dequeue())]) { Refused = plan.Refused };
    }
}
