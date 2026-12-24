using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Textos que siguen una línea de la pieza (0.54: «Annotation on Line»).</summary>
public static class LineTexts
{
    /// <summary>Lo que se separa el texto de su línea, en parte del alto de la letra.</summary>
    private const double GapPart = 0.35;

    /// <summary>
    /// Hacia qué lado de la línea va: en el contorno, hacia dentro de la pieza; en una línea de dentro, encima de ella. <c>OtherSide</c> lo cambia.
    /// </summary>
    public static int SideOf(PatternDocument doc, PieceEntity piece, LineText text)
    {
        var line = doc.LineOf(text.LineId);
        var poly = doc.LinePolyline(line);
        var (point, tangent) = Polyline.AtDistance(poly, Polyline.Length(poly) * Math.Clamp(text.At, 0, 1));
        var left = new Vec2(-tangent.Y, tangent.X).Normalized();
        bool toLeft;
        if (piece.UsesLine(text.LineId))
        {
            var ccw = Polygon.SignedArea(doc.PieceSewLine(piece)) >= 0;
            toLeft = ccw != piece.Edges[piece.EdgeIndexOf(text.LineId)].Reversed;
        }
        else toLeft = left.Y > 1e-6 || (Math.Abs(left.Y) <= 1e-6 && left.X < 0);
        return toLeft != text.OtherSide ? 1 : -1;
    }

    /// <summary>Dónde va cada letra, con el ancho que tenga cada una (en mm).</summary>
    public static IReadOnlyList<(Vec2 At, double AngleDeg)> Place(PatternDocument doc, PieceEntity piece, LineText text, IReadOnlyList<double> widths) =>
        TextOnLine.Place(doc.LinePolyline(doc.LineOf(text.LineId)), widths, text.HeightMm, text.At, text.HeightMm * GapPart, SideOf(doc, piece, text));

    /// <summary>Los textos de la pieza que están en una línea suya.</summary>
    public static IEnumerable<LineText> Of(PieceEntity piece) => piece.Style.LineTexts.Where(t => piece.UsesLine(t.LineId) || piece.UsesInternal(t.LineId));

    public static ICommand Add(PatternDocument doc, int pieceId, LineText text)
    {
        var piece = doc.PieceOf(pieceId);
        if (!piece.UsesLine(text.LineId) && !piece.UsesInternal(text.LineId)) throw new ArgumentException("Haz clic en una línea de una pieza.");
        if (PieceEntity.ValidateAnnotation(text.Text, text.HeightMm) is { } error) throw new ArgumentException(error);
        var written = doc.AnnotationText(piece, new Annotation(default, text.Text.Trim(), text.HeightMm, 0));
        var (needs, has) = (written.Length * text.HeightMm * Output.PlotText.LetterWidth, doc.LineLength(doc.LineOf(text.LineId)));
        if (needs > has * 1.25) throw new ArgumentException($"El texto no cabe en esa línea: ocupa unos {needs / 10:0.#} cm y la línea mide {has / 10:0.#}. Hazlo más corto o más pequeño.");
        return new SetLineTextsCommand(pieceId, "Texto por una línea", [.. piece.Style.LineTexts, text with { Text = text.Text.Trim(), At = Math.Clamp(text.At, 0, 1) }]);
    }

    /// <summary>Quita el texto de esa línea que esté más cerca de ese sitio de ella.</summary>
    public static ICommand Remove(PatternDocument doc, int pieceId, int lineId, double at)
    {
        var piece = doc.PieceOf(pieceId);
        var texts = piece.Style.LineTexts;
        var index = Enumerable.Range(0, texts.Count).Where(i => texts[i].LineId == lineId).OrderBy(i => Math.Abs(texts[i].At - at)).Select(i => (int?)i).FirstOrDefault()
            ?? throw new ArgumentException("Esa línea no tiene ningún texto.");
        return new SetLineTextsCommand(pieceId, "Quitar texto", [.. texts.Where((_, i) => i != index)]);
    }
}

/// <summary>Cambia los textos de línea de una pieza.</summary>
public sealed class SetLineTextsCommand(int pieceId, string description, IReadOnlyList<LineText> texts) : PieceEditCommand(pieceId)
{
    public override string Description => description;

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece) => piece.WithStyle(piece.Style with { LineTexts = texts });
}
