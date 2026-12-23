using System.Globalization;
using System.Net;
using System.Text;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>Cómo se toma una medida: por la costura, o de un punto a otro.</summary>
public enum MeasureKind
{
    Path,
    Straight,
    Horizontal,
    Vertical,
}

/// <summary>Tramo que se mide: de un punto a otro. Por la costura, <c>LineId</c> dice qué línea era cuando se tomó.</summary>
public readonly record struct MeasurePart(int From, int To, int LineId);

/// <summary>
/// Medida de la prenda con nombre («Pecho», «Largo de manga»; 0.47): qué se mide y por cuánto se multiplica (2, si el patrón es la
/// mitad). <c>Wanted</c>: lo que pide el cliente en cada talla (mm), con lo que se puede ir a cada lado.
/// </summary>
public sealed record GarmentMeasure(string Name, MeasureKind Kind, IReadOnlyList<MeasurePart> Parts, double Times = 1)
{
    public const int MaxCount = 200;
    public const int MaxNameLength = 60;

    /// <summary>Nombres habituales, para no escribirlos.</summary>
    public static readonly string[] CommonNames =
        ["Pecho", "Cintura", "Cadera", "Bajo", "Largo delantero", "Largo espalda", "Hombro", "Ancho de espalda", "Escote", "Sisa", "Largo de manga", "Ancho de manga", "Puño", "Tiro delantero", "Tiro trasero", "Entrepierna", "Largo de pierna", "Muslo", "Rodilla"];

    public IReadOnlyDictionary<string, double> Wanted { get; init; } = new Dictionary<string, double>();

    public double ToleranceMm { get; init; } = 5;

    public bool Equals(GarmentMeasure? o) => o is not null && Name == o.Name && Kind == o.Kind && Times == o.Times && ToleranceMm == o.ToleranceMm && Parts.SequenceEqual(o.Parts)
        && Wanted.Count == o.Wanted.Count && Wanted.All(w => o.Wanted.TryGetValue(w.Key, out var mm) && mm == w.Value);

    public override int GetHashCode() => HashCode.Combine(Name, Kind, Times, Parts.Count);
}

/// <summary>Cómo está una medida respecto a lo pedido.</summary>
public enum MeasureState
{
    None,
    Good,
    Off,
}

/// <summary>Fila de la tabla: la medida, lo que mide en cada talla (null si no se puede) y por qué no se puede.</summary>
public sealed record MeasureRow(GarmentMeasure Measure, IReadOnlyList<string> Sizes, IReadOnlyList<double?> Values, string? Problem)
{
    /// <summary>Lo que mide menos lo que se pide.</summary>
    public double? Difference(int size) => Values[size] is double mm && Measure.Wanted.TryGetValue(Sizes[size], out var wanted) ? mm - wanted : null;

    public MeasureState StateOf(int size) => Difference(size) is not double d ? MeasureState.None : Math.Abs(d) <= Measure.ToleranceMm + 1e-6 ? MeasureState.Good : MeasureState.Off;
}

/// <summary>0.47: la tabla de medidas de la prenda (en AccuMark, «Measure Chart»).</summary>
public static class MeasureTable
{
    /// <summary>Medida por la costura: la suma de esas líneas.</summary>
    public static GarmentMeasure OfLines(PatternDocument doc, string name, IReadOnlyList<int> lineIds, double times = 1)
    {
        if (lineIds.Count == 0) throw new ArgumentException("Elige las líneas que se miden.");
        return new GarmentMeasure(name.Trim(), MeasureKind.Path, [.. lineIds.Distinct().Select(doc.LineOf).Select(l => new MeasurePart(l.StartPointId, l.EndPointId, l.Id))], times);
    }

    /// <summary>Medida de un punto a otro.</summary>
    public static GarmentMeasure OfPoints(PatternDocument doc, string name, MeasureKind kind, int from, int to, double times = 1)
    {
        if (kind == MeasureKind.Path) throw new ArgumentException("Elige cómo se mide entre los dos puntos.");
        if (from == to) throw new ArgumentException("Elige dos puntos distintos.");
        doc.PointOf(from);
        doc.PointOf(to);
        return new GarmentMeasure(name.Trim(), kind, [new MeasurePart(from, to, 0)], times);
    }

    public static string? Validate(IReadOnlyList<GarmentMeasure> all)
    {
        if (all.Count > GarmentMeasure.MaxCount) return $"Como máximo {GarmentMeasure.MaxCount} medidas.";
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var m in all)
        {
            if (string.IsNullOrWhiteSpace(m.Name)) return "Cada medida necesita un nombre.";
            if (m.Name.Length > GarmentMeasure.MaxNameLength) return $"El nombre de una medida puede tener como mucho {GarmentMeasure.MaxNameLength} letras.";
            if (!names.Add(m.Name.Trim())) return $"La medida «{m.Name.Trim()}» está repetida.";
            if (m.Parts.Count == 0) return $"«{m.Name}» no dice qué se mide.";
            if (!double.IsFinite(m.Times) || m.Times is <= 0 or > 100) return $"«{m.Name}»: las veces tienen que ser más de 0.";
            if (!double.IsFinite(m.ToleranceMm) || m.ToleranceMm < 0) return $"«{m.Name}»: lo que se puede ir no puede ser negativo.";
            if (m.Wanted.Values.Any(v => !double.IsFinite(v) || v is < 0 or > 100_000)) return $"«{m.Name}»: hay una medida pedida que no vale.";
        }
        return null;
    }

    public static IReadOnlyList<MeasureRow> Rows(PatternDocument doc)
    {
        var names = doc.CutSizes.Names;
        return [.. doc.Measures.Select(m =>
        {
            if (Problem(doc, m) is { } problem) return new MeasureRow(m, names, new double?[names.Count], problem);
            return new MeasureRow(m, names, [.. Enumerable.Range(0, names.Count).Select(k => Value(doc.ForSize(k), m))], null);
        })];
    }

    private static string? Problem(PatternDocument doc, GarmentMeasure m) =>
        m.Parts.Any(p => doc.FindPoint(p.From) is null || doc.FindPoint(p.To) is null) || Value(doc, m) is null ? "Lo que medía ya no está en el patrón: vuelve a tomarla." : null;

    /// <summary>Lo que mide en un patrón ya puesto en una talla.</summary>
    private static double? Value(PatternDocument sized, GarmentMeasure m)
    {
        if (m.Kind != MeasureKind.Path)
        {
            var d = sized.PointOf(m.Parts[0].To).Position - sized.PointOf(m.Parts[0].From).Position;
            return m.Times * (m.Kind == MeasureKind.Horizontal ? Math.Abs(d.X) : m.Kind == MeasureKind.Vertical ? Math.Abs(d.Y) : d.Length);
        }
        var total = 0.0;
        foreach (var part in m.Parts)
        {
            if (Path(sized, part) is not { } path) return null;
            total += path.Sum(Polyline.Length);
        }
        return total * m.Times;
    }

    /// <summary>Dibujo de lo que se mide: las líneas, o la recta entre los dos puntos.</summary>
    public static IReadOnlyList<IReadOnlyList<Vec2>> Shapes(PatternDocument doc, GarmentMeasure m)
    {
        if (Problem(doc, m) is not null) return [];
        if (m.Kind == MeasureKind.Path) return [.. m.Parts.SelectMany(p => Path(doc, p)!)];
        var (a, b) = (doc.PointOf(m.Parts[0].From).Position, doc.PointOf(m.Parts[0].To).Position);
        return m.Kind switch
        {
            MeasureKind.Horizontal => [[a, new Vec2(b.X, a.Y)]],
            MeasureKind.Vertical => [[a, new Vec2(a.X, b.Y)]],
            _ => [[a, b]],
        };
    }

    /// <summary>
    /// El camino por la costura de un punto al otro. Si la línea sigue siendo la misma, ella. Si se ha partido, unido o cambiado, el
    /// tramo entre los dos puntos por el contorno de su pieza o por una línea: de los dos lados, el que conserva algo de la línea
    /// original y, si no se sabe, el más corto. Null si ya no hay camino.
    /// </summary>
    private static IReadOnlyList<IReadOnlyList<Vec2>>? Path(PatternDocument doc, MeasurePart part)
    {
        if (doc.FindLine(part.LineId) is { } own && ((own.StartPointId == part.From && own.EndPointId == part.To) || (own.StartPointId == part.To && own.EndPointId == part.From)))
            return [doc.LinePolyline(own)];
        // Dentro de una sola línea (se ha unido con otras).
        foreach (var line in doc.Lines.Where(l => l.Uses(part.From) && l.Uses(part.To)).OrderBy(l => l.Id == part.LineId ? 0 : doc.Pieces.Any(p => p.UsesLine(l.Id)) ? 1 : 2))
        {
            var ids = line.PointIds.ToList();
            var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
            var (a, b) = (alongs[ids.IndexOf(part.From)], alongs[ids.IndexOf(part.To)]);
            if (Math.Abs(b - a) > 1e-9) return [Between(doc.LinePolyline(line), Math.Min(a, b), Math.Max(a, b))];
        }
        // Por el contorno de la pieza: hacia un lado o hacia el otro.
        foreach (var piece in doc.Pieces)
        {
            var ring = new List<(int Point, int Line, double From, double To)>();
            foreach (var e in piece.Edges)
            {
                var line = doc.LineOf(e.LineId);
                var alongs = LineGeometry.VertexAlongs(doc.LineVertices(line), line.Corners);
                var order = Enumerable.Range(0, line.PointIds.Count);
                if (e.Reversed) order = order.Reverse();
                int[] at = [.. order];
                for (var i = 0; i + 1 < at.Length; i++) ring.Add((line.PointIds[at[i]], line.Id, alongs[at[i]], alongs[at[i + 1]]));
            }
            var (start, end) = (ring.FindIndex(r => r.Point == part.From), ring.FindIndex(r => r.Point == part.To));
            if (start < 0 || end < 0) continue;
            List<(int Point, int Line, double From, double To)> Side(int from, int to) => [.. Enumerable.Range(0, (to - from + ring.Count - 1) % ring.Count + 1).Select(i => ring[(from + i) % ring.Count])];
            var (one, two) = (Side(start, end), Side(end, start));
            var (hasOne, hasTwo) = (one.Any(r => r.Line == part.LineId), two.Any(r => r.Line == part.LineId));
            static double Length(List<(int Point, int Line, double From, double To)> side) => side.Sum(r => Math.Abs(r.To - r.From));
            var side = hasOne != hasTwo ? hasOne ? one : two : Length(one) <= Length(two) ? one : two;
            return [.. side.Select(r => Between(doc.LinePolyline(doc.LineOf(r.Line)), Math.Min(r.From, r.To), Math.Max(r.From, r.To)))];
        }
        return null;
    }

    private static IReadOnlyList<Vec2> Between(IReadOnlyList<Vec2> poly, double from, double to)
    {
        var length = Polyline.Length(poly);
        if (to < length - 1e-9) poly = Polyline.Split(poly, to).First;
        return from > 1e-9 ? Polyline.Split(poly, from).Second : poly;
    }

    // ---------- Fuera del programa ----------

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private static string Cm(double? mm) => mm is double v ? (Math.Round(v / 10, 2, MidpointRounding.AwayFromZero) + 0.0).ToString("0.##", Es) : "";

    /// <summary>La tabla en CSV (en cm, separada por «;»): cada medida y, si se pide algo, otra fila con lo pedido y otra con la diferencia.</summary>
    public static string ToCsv(PatternDocument doc)
    {
        static string Cell(string s) => s.IndexOfAny([';', '"', '\n']) < 0 ? s : $"\"{s.Replace("\"", "\"\"")}\"";
        var sb = new StringBuilder(string.Join(";", doc.CutSizes.Names.Select(Cell).Prepend("Medida"))).Append('\n');
        foreach (var row in Rows(doc))
        {
            sb.Append(string.Join(";", row.Values.Select(Cm).Prepend(Cell(row.Measure.Name)))).Append('\n');
            if (row.Measure.Wanted.Count == 0) continue;
            sb.Append(string.Join(";", row.Sizes.Select(s => Cm(row.Measure.Wanted.TryGetValue(s, out var w) ? w : null)).Prepend("Pedido"))).Append('\n');
            sb.Append(string.Join(";", Enumerable.Range(0, row.Sizes.Count).Select(k => Cm(row.Difference(k))).Prepend("Diferencia"))).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Hoja para imprimir: se abre en el navegador, como la de costo.</summary>
    public static string Html(PatternDocument doc, DateTime date)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var model = doc.Model;
        var name = string.Join(" · ", new[] { model.Reference, model.Description }.Where(t => t.Length > 0));
        var sb = new StringBuilder("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Medidas de la prenda</title><style>")
            .Append("@page{size:A4 landscape;margin:14mm}body{font-family:'Segoe UI',Arial,sans-serif;font-size:11pt;color:#1d2733;margin:0}h1{font-size:18pt;margin:0 0 2mm}")
            .Append(".sub{color:#5f6b78;margin:0 0 5mm}table{border-collapse:collapse;width:100%}th,td{border:1px solid #9aa6b2;padding:1.5mm 2mm;text-align:right}th:first-child,td:first-child{text-align:left}")
            .Append("th{background:#eef1f4}.w td{color:#5f6b78;font-size:9.5pt;border-top:none}.off{font-weight:700}.foot{margin-top:8mm;color:#5f6b78;font-size:9pt}</style></head><body><h1>Medidas de la prenda</h1><p class=\"sub\">")
            .Append(E(name.Length > 0 ? "Modelo " + name : "Modelo sin referencia")).Append(" · en cm · ").Append(date.ToString("d 'de' MMMM 'de' yyyy", Es)).Append("</p><table><tr><th>Medida</th>");
        foreach (var n in doc.CutSizes.Names) sb.Append("<th>").Append(E(n)).Append("</th>");
        sb.Append("</tr>");
        foreach (var row in Rows(doc))
        {
            sb.Append("<tr><td>").Append(E(row.Measure.Name)).Append("</td>");
            for (var k = 0; k < row.Sizes.Count; k++) sb.Append(row.StateOf(k) == MeasureState.Off ? "<td class=\"off\">" : "<td>").Append(row.Problem is null ? Cm(row.Values[k]) : "–").Append("</td>");
            sb.Append("</tr>");
            if (row.Measure.Wanted.Count == 0) continue;
            sb.Append("<tr class=\"w\"><td>Pedido (± ").Append(Cm(row.Measure.ToleranceMm)).Append(")</td>");
            foreach (var s in row.Sizes) sb.Append("<td>").Append(Cm(row.Measure.Wanted.TryGetValue(s, out var w) ? w : null)).Append("</td>");
            sb.Append("</tr>");
        }
        return sb.Append("</table><p class=\"foot\">Medido por la costura, sin márgenes. En negrita, lo que se sale de lo pedido. Hecha con GEBECAD Professional.</p></body></html>").ToString();
    }
}
