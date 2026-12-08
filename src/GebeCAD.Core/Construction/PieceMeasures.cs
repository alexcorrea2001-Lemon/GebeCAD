using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Medidas de una pieza en todas las tallas (perímetros y área de corte).</summary>
public static class PieceMeasures
{
    public sealed record Row(string Size, double SewPerimeterMm, double CutPerimeterMm, double AreaMm2);

    public static IReadOnlyList<Row> BySize(PatternDocument doc, int pieceId)
    {
        doc.PieceOf(pieceId);
        var rows = new List<Row>();
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var sized = doc.ForSize(k);
            var piece = sized.PieceOf(pieceId);
            var sew = sized.PieceSewLine(piece);
            var cut = sized.PieceCutLine(piece);
            rows.Add(new Row(doc.Sizes.Names[k], Polygon.Perimeter(sew), Polygon.Perimeter(cut), Math.Abs(Polygon.SignedArea(cut))));
        }
        return rows;
    }
}
