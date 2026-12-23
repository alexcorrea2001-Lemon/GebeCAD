using System.Globalization;
using System.Net;
using System.Text;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>
/// Hoja de orden imprimible (HTML que se abre en el navegador e imprime en A4): datos de la orden y del modelo,
/// cantidades por talla, piezas a cortar del tejido de la orden y líneas de casado.
/// </summary>
public static class OrderSheet
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Html(PatternDocument doc, ProductionOrder order, DateTime date)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Cm(double mm) => Cutting.Cm(mm) + " cm";
        var model = doc.Model;
        var sizes = doc.CutSizes;
        var sb = new StringBuilder();
        var title = order.Number.Length > 0 ? $"Orden {order.Number}" : "Orden de producción";
        sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>").Append(E(title)).Append("</title><style>")
          .Append("@page{size:A4;margin:14mm}body{font-family:'Segoe UI',Arial,sans-serif;font-size:11pt;color:#1d2733;margin:0}")
          .Append("h1{font-size:18pt;margin:0 0 2mm}h2{font-size:12pt;margin:6mm 0 2mm;border-bottom:1px solid #9aa6b2;padding-bottom:1mm}")
          .Append(".sub{color:#5f6b78;margin:0 0 4mm}table{border-collapse:collapse;width:100%}th,td{border:1px solid #9aa6b2;padding:1.5mm 2mm;text-align:left}")
          .Append("th{background:#eef1f4}td.n,th.n{text-align:right}dl{display:grid;grid-template-columns:48mm 1fr;gap:1mm 4mm;margin:0}dt{color:#5f6b78}dd{margin:0}")
          .Append(".tot td{font-weight:600}.foot{margin-top:8mm;color:#5f6b78;font-size:9pt}")
          .Append("</style></head><body>");
        sb.Append("<h1>").Append(E(title)).Append("</h1>");
        var modelLine = string.Join(" · ", new[] { model.Reference, model.Description }.Where(t => t.Length > 0));
        sb.Append("<p class=\"sub\">").Append(E(modelLine.Length > 0 ? "Modelo " + modelLine : "Modelo sin referencia"))
          .Append(" · ").Append(date.ToString("d 'de' MMMM 'de' yyyy", Es)).Append("</p>");

        // Tejido y límites.
        sb.Append("<h2>Tejido y tendido</h2><dl>");
        void Row(string k, string v) => sb.Append("<dt>").Append(E(k)).Append("</dt><dd>").Append(E(v)).Append("</dd>");
        Row("Tejido", order.Fabric);
        Row("Ancho", Cm(order.WidthMm));
        Row("Largo disponible", order.LengthMm is { } l ? Cm(l) : "—");
        Row("Largo máximo de tendido", order.MaxSpreadMm is { } spread ? Cm(spread) : "—");
        Row("Capas máximas", order.MaxPlies?.ToString(Es) ?? "—");
        Row("Aprovechamiento mínimo", order.MinEfficiencyPct is { } e ? e.ToString("0.#", Es) + " %" : "—");
        Row("Separación entre piezas", Cm(order.GapMm));
        Row("Dirección del tejido", order.Direction == FabricDirection.OneWay ? "Un sentido (todas las piezas igual)" : "Dos sentidos (se pueden girar 180°)");
        Row("Casado", order.Match switch { MatchKind.Stripes => "Raya", MatchKind.Plaid => "Cuadro", _ => "No" });
        sb.Append("</dl>");

        // Cantidades por talla.
        sb.Append("<h2>Cantidades por talla</h2><table><tr>");
        foreach (var n in sizes.Names) sb.Append("<th class=\"n\">").Append(E(n)).Append("</th>");
        sb.Append("<th class=\"n\">Total</th></tr><tr>");
        foreach (var n in sizes.Names) sb.Append("<td class=\"n\">").Append(order.QuantityOf(n).ToString(Es)).Append("</td>");
        sb.Append("<td class=\"n\"><b>").Append(order.TotalGarments(sizes).ToString(Es)).Append("</b></td></tr></table>");
        // Las tallas especiales que se piden, con lo que cambia cada una.
        var special = doc.SpecialSizes.Where(x => order.QuantityOf(x.Name) > 0).ToArray();
        if (special.Length > 0)
        {
            sb.Append("<table><tr><th>Talla especial</th><th>Sale de la talla</th><th>Arreglos</th></tr>");
            foreach (var x in special) sb.Append("<tr><td>").Append(E(x.Name)).Append("</td><td>").Append(E(x.Size)).Append("</td><td>").Append(E(GebeCAD.Core.Construction.SpecialSizes.Describe(x))).Append("</td></tr>");
            sb.Append("</table>");
        }

        // Piezas a cortar del tejido de la orden.
        var rows = Cutting.PiecesToCut(doc, order);
        sb.Append("<h2>Piezas a cortar en ").Append(E(order.Fabric)).Append("</h2>");
        if (rows.Count == 0) sb.Append("<p>Ninguna pieza del modelo es de este tejido.</p>");
        else
        {
            sb.Append("<table><tr><th>Pieza</th><th class=\"n\">Por prenda</th><th>Par</th><th>Tallas</th><th class=\"n\">Total</th></tr>");
            foreach (var r in rows)
                sb.Append("<tr><td>").Append(E(r.Piece.Name)).Append("</td><td class=\"n\">").Append(r.PerGarment.ToString(Es))
                  .Append("</td><td>").Append(r.Cut?.Pairs == true ? "Sí" : "No").Append("</td><td>")
                  .Append(E(r.Cut?.Sizes is { } s ? Cutting.SizesText(sizes, s) : "Todas")).Append("</td><td class=\"n\">")
                  .Append(r.Total.ToString(Es)).Append("</td></tr>");
            sb.Append("<tr class=\"tot\"><td colspan=\"4\">Total de piezas</td><td class=\"n\">").Append(rows.Sum(r => r.Total).ToString(Es)).Append("</td></tr></table>");
        }

        // Otros tejidos del modelo (para que corte no los olvide).
        var others = doc.Pieces.Select(p => (p, cut: model.CutOf(p.Id))).Where(t => t.cut is not null && t.cut.Fabric != order.Fabric).ToArray();
        if (others.Length > 0)
        {
            sb.Append("<h2>Otras piezas del modelo (otros tejidos)</h2><table><tr><th>Pieza</th><th>Tejido</th><th class=\"n\">Por prenda</th></tr>");
            foreach (var (p, cut) in others)
                sb.Append("<tr><td>").Append(E(p.Name)).Append("</td><td>").Append(E(cut!.Fabric)).Append("</td><td class=\"n\">").Append(cut.Quantity.ToString(Es)).Append("</td></tr>");
            sb.Append("</table>");
        }

        // Casado.
        if (order.Match != MatchKind.None)
        {
            sb.Append("<h2>Casado de ").Append(order.Match == MatchKind.Plaid ? "cuadro" : "raya").Append("</h2>");
            if (order.MatchLines.Count == 0) sb.Append("<p>Sin líneas de casado marcadas.</p>");
            else
            {
                sb.Append("<table><tr><th>Pieza</th><th>Línea de casado</th><th>Casa con</th></tr>");
                foreach (var m in order.MatchLines)
                {
                    var piece = doc.FindPiece(m.PieceId);
                    var line = doc.FindLine(m.LineId);
                    var ends = line is null ? "?" : string.Join(" → ", new[] { line.StartPointId, line.EndPointId }.Select(id => doc.FindPoint(id)?.Name ?? "?"));
                    sb.Append("<tr><td>").Append(E(piece?.Name ?? "?")).Append("</td><td>").Append(E(ends)).Append("</td><td>").Append(m.Number == 0 ? "La raya de la tela" : $"Las líneas de número {m.Number}").Append("</td></tr>");
                }
                sb.Append("</table>");
            }
        }

        if (order.Notes.Trim().Length > 0) sb.Append("<h2>Notas</h2><p>").Append(E(order.Notes).Replace("\n", "<br>")).Append("</p>");
        sb.Append("<p class=\"foot\">Hecha con GEBECAD Professional. Medidas en centímetros.</p></body></html>");
        return sb.ToString();
    }
}
