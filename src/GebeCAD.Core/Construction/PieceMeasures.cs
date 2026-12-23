using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Medidas de una pieza en todas las tallas (perímetros y área de corte).</summary>
public static class PieceMeasures
{
    public sealed record Row(string Size, double SewPerimeterMm, double CutPerimeterMm, double AreaMm2);

    /// <summary>Largo de unas líneas en una talla: cada una, su suma y la diferencia con el otro grupo.</summary>
    public sealed record LineRow(string Size, IReadOnlyList<double> First, IReadOnlyList<double> Second)
    {
        public double FirstTotal => First.Sum();
        public double SecondTotal => Second.Sum();
        public double Difference => FirstTotal - SecondTotal;
    }

    /// <summary>Largo de las líneas en todas las tallas; con un segundo grupo, para compararlos.</summary>
    public static IReadOnlyList<LineRow> LinesBySize(PatternDocument doc, IReadOnlyList<int> first, IReadOnlyList<int> second)
    {
        if (first.Count == 0) throw new ArgumentException("Elige las líneas que quieres medir.");
        double[] Lengths(PatternDocument d, IReadOnlyList<int> ids) => [.. ids.Select(id => d.LineLength(d.LineOf(id)))];
        return [.. Enumerable.Range(0, doc.CutSizes.Count).Select(k => new LineRow(doc.CutSizes.Names[k], Lengths(doc.ForSize(k), first), Lengths(doc.ForSize(k), second)))];
    }

    /// <summary>La tabla en CSV (en cm, separada por «;»), para una hoja de cálculo.</summary>
    public static string ToCsv(IReadOnlyList<LineRow> rows)
    {
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        string Cm(double mm) => (mm / 10).ToString("0.##", es);
        if (rows.Count == 0) return "";
        var two = rows[0].Second.Count > 0;
        IEnumerable<string> Head(IReadOnlyList<double> group, string letter) => [.. group.Select((_, i) => $"{letter}{i + 1}"), $"Total {letter}"];
        var head = new[] { "Talla" }.Concat(Head(rows[0].First, "A")).Concat(two ? [.. Head(rows[0].Second, "B"), "Diferencia"] : []);
        return string.Join(";", head) + "\n" + string.Concat(rows.Select(r => string.Join(";",
            new[] { r.Size }.Concat(r.First.Append(r.FirstTotal).Select(Cm)).Concat(two ? r.Second.Append(r.SecondTotal).Append(r.Difference).Select(Cm) : [])) + "\n"));
    }

    /// <summary>Lo que mide la pieza en cada talla; una simétrica (0.49), entera.</summary>
    public static IReadOnlyList<Row> BySize(PatternDocument doc, int pieceId)
    {
        doc.PieceOf(pieceId);
        var rows = new List<Row>();
        for (var k = 0; k < doc.CutSizes.Count; k++)
        {
            var sized = doc.ForSize(k).Whole;
            var piece = sized.PieceOf(pieceId);
            var sew = sized.PieceSewLine(piece);
            var cut = sized.PieceCutLine(piece);
            rows.Add(new Row(doc.CutSizes.Names[k], Polygon.Perimeter(sew), Polygon.Perimeter(cut), Math.Abs(Polygon.SignedArea(cut))));
        }
        return rows;
    }
}
