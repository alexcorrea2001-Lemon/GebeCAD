using System.Globalization;
using System.Net;
using System.Text;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>
/// Hoja de orden imprimible (HTML que se abre en el navegador e imprime en A4): datos de la orden y del modelo,
/// cantidades por modelo, color y talla, las marcadas en que se reparte cada tejido con sus capas (0.52), las piezas a cortar y las líneas de casado.
/// </summary>
public static class OrderSheet
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Html(PatternDocument doc, ProductionOrder order, DateTime date)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Cm(double mm) => Cutting.Cm(mm) + " cm";
        var model = doc.Model;
        var sb = new StringBuilder();
        var title = order.Number.Length > 0 ? $"Orden {order.Number}" : "Orden de producción";
        sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>").Append(E(title)).Append("</title><style>")
          .Append("@page{size:A4;margin:14mm}body{font-family:'Segoe UI',Arial,sans-serif;font-size:11pt;color:#1d2733;margin:0}")
          .Append("h1{font-size:18pt;margin:0 0 2mm}h2{font-size:12pt;margin:6mm 0 2mm;border-bottom:1px solid #9aa6b2;padding-bottom:1mm}")
          .Append(".sub{color:#5f6b78;margin:0 0 4mm}table{border-collapse:collapse;width:100%;margin-top:3mm}th,td{border:1px solid #9aa6b2;padding:1.5mm 2mm;text-align:left}")
          .Append("th{background:#eef1f4}td.n,th.n{text-align:right}td.n{white-space:nowrap}tr{break-inside:avoid}h2{break-after:avoid}dl{display:grid;grid-template-columns:48mm 1fr;gap:1mm 4mm;margin:0}dt{color:#5f6b78}dd{margin:0}")
          .Append(".tot td{font-weight:600}.foot{margin-top:8mm;color:#5f6b78;font-size:9pt}")
          .Append("</style></head><body>");
        sb.Append("<h1>").Append(E(title)).Append("</h1>");
        var modelLine = string.Join(" · ", new[] { model.Reference, model.Description }.Where(t => t.Length > 0));
        sb.Append("<p class=\"sub\">").Append(E(modelLine.Length > 0 ? "Modelo " + modelLine : "Modelo sin referencia"))
          .Append(" · ").Append(date.ToString("d 'de' MMMM 'de' yyyy", Es)).Append("</p>");

        // Qué se pide: una tabla por cada tabla de tallas, con una fila por modelo o variante y color.
        sb.Append("<h2>Qué se pide</h2>");
        var many = doc.ForMarkers.Models.Count() > 1;
        void Cells(IEnumerable<int> values, int total)
        {
            foreach (var v in values) sb.Append("<td class=\"n\">").Append(v == 0 ? "" : v.ToString("#,0", Es)).Append("</td>");
            sb.Append("<td class=\"n\"><b>").Append(total.ToString("#,0", Es)).Append("</b></td></tr>");
        }
        foreach (var own in doc.ForMarkers.Models.GroupBy(m => m.Doc))
        {
            var names = own.Key.CutSizes.Names;
            var rows = own.SelectMany(m => Enumerable.Range(0, order.ColorCount).Select(c => (m.Name, Color: c < order.Colors.Count ? order.Colors[c] : "", Quantities: names.Select(n => order.QuantityOf(m.Number, c, n)).ToArray()))).Where(r => r.Quantities.Sum() > 0).ToArray();
            if (rows.Length == 0) continue;
            sb.Append("<table><tr>");
            if (many) sb.Append("<th>Modelo</th>");
            if (order.Colors.Count > 0) sb.Append("<th>Color</th>");
            foreach (var n in names) sb.Append("<th class=\"n\">").Append(E(n)).Append("</th>");
            sb.Append("<th class=\"n\">Total</th></tr>");
            foreach (var r in rows)
            {
                sb.Append("<tr>");
                if (many) sb.Append("<td>").Append(E(r.Name)).Append("</td>");
                if (order.Colors.Count > 0) sb.Append("<td>").Append(E(r.Color)).Append("</td>");
                Cells(r.Quantities, r.Quantities.Sum());
            }
            if (rows.Length > 1)
            {
                sb.Append("<tr class=\"tot\"><td colspan=\"").Append((many ? 1 : 0) + (order.Colors.Count > 0 ? 1 : 0)).Append("\">Total</td>");
                Cells(names.Select((_, k) => rows.Sum(r => r.Quantities[k])), rows.Sum(r => r.Quantities.Sum()));
            }
            sb.Append("</table>");
        }
        // Las tallas especiales que se piden, con lo que cambia cada una.
        var special = doc.SpecialSizes.Where(x => order.QuantityOf(x.Name) > 0).ToArray();
        if (special.Length > 0)
        {
            sb.Append("<table><tr><th>Talla especial</th><th>Sale de la talla</th><th>Arreglos</th></tr>");
            foreach (var x in special) sb.Append("<tr><td>").Append(E(x.Name)).Append("</td><td>").Append(E(x.Size)).Append("</td><td>").Append(E(GebeCAD.Core.Construction.SpecialSizes.Describe(x))).Append("</td></tr>");
            sb.Append("</table>");
        }

        // Cada tejido: cómo se tiende, en qué marcadas se reparte y qué piezas se cortan.
        foreach (var asked in OrderPlan.All(doc, order))
        {
            var current = OrderPlan.Current(doc, order, asked.Fabric.Name);
            var (plan, o, f) = (current.Markers.Count > 0 ? current : asked, doc.MarkerOf(asked.Fabric.Name).Options, asked.Fabric);
            sb.Append("<h2>Marcadas de ").Append(E(f.Name)).Append("</h2><dl>");
            void Row(string k, string v) => sb.Append("<dt>").Append(E(k)).Append("</dt><dd>").Append(E(v)).Append("</dd>");
            Row("Ancho", Cm(f.WidthMm));
            if (f.Name == order.Fabric && order.LengthMm is { } have) Row("Largo disponible", Cm(have));
            if (o.Spread != Markers.FabricSpread.Open) Row("Cómo se tiende", "Tela " + Markers.MarkerGeometry.SpreadName(o.Spread));
            if (f.MaxPlies is { } most) Row("Capas máximas", most.ToString(Es));
            if (f.MaxSpreadMm is { } table) Row("Largo máximo", Cm(table));
            if (f.Name == order.Fabric && order.MinEfficiencyPct is { } e) Row("Aprovechamiento mínimo", e.ToString("0.#", Es) + " %");
            if (o.GapMm > 0) Row("Separación entre piezas", Cm(o.GapMm));
            sb.Append("</dl><table><tr><th>Marcada</th><th>Prendas</th>");
            var colored = plan.Colors.Count > 1 || plan.Colors[0].Length > 0;
            if (colored) foreach (var c in plan.Colors) sb.Append("<th class=\"n\">").Append(E(c.Length > 0 ? c : "Sin color")).Append("</th>");
            sb.Append("<th class=\"n\">").Append(colored ? "Total de capas" : "Capas").Append("</th><th class=\"n\">Tendidas</th><th class=\"n\">Largo</th><th class=\"n\">Tela</th></tr>");
            var names = doc.ForMarkers.Models.ToDictionary(m => m.Number, m => (m.Name, m.Doc.CutSizes.Names));
            var (all, guessed) = (0.0, false);
            for (var k = 0; k < plan.Markers.Count; k++)
            {
                var m = plan.Markers[k];
                var (length, real) = OrderPlan.LengthOf(doc, plan, m);
                var (plies, each) = (OrderPlan.PliesOf(doc, plan, m), OrderPlan.PliesOf(doc, plan, m) / Math.Max(1, m.Repeats));
                (all, guessed) = (all + length * plies, guessed || !real);
                var garments = plan.Items.Select((i, n) => (i.Model, Text: $"{names[i.Model].Names[i.Size]}\u00a0×\u00a0{m.Garments[n]}", Many: m.Garments[n])).Where(x => x.Many > 0).GroupBy(x => x.Model)
                    .Select(g => (many ? names[g.Key].Name + ": " : "") + string.Join(", ", g.Select(x => x.Text)));
                sb.Append("<tr><td>").Append(k + 1).Append("</td><td>").Append(string.Join("<br>", garments.Select(E))).Append("</td>");
                if (colored) foreach (var t in m.Times) sb.Append("<td class=\"n\">").Append(t == 0 ? "" : (t * each).ToString("#,0", Es)).Append("</td>");
                sb.Append("<td class=\"n\">").Append(plies.ToString("#,0", Es)).Append("</td><td class=\"n\">").Append(OrderPlan.LaysOf(doc, plan, m).ToString(Es)).Append("</td><td class=\"n\">").Append(real ? "" : "≈ ")
                  .Append(Costing.Metres(length)).Append("</td><td class=\"n\">").Append(real ? "" : "≈ ").Append(Costing.Metres(length * plies)).Append("</td></tr>");
            }
            sb.Append("<tr class=\"tot\"><td colspan=\"").Append(5 + (colored ? plan.Colors.Count : 0)).Append("\">Tela en total</td><td class=\"n\">").Append(guessed ? "≈ " : "").Append(Costing.Metres(all)).Append("</td></tr></table>");
            if (guessed) sb.Append("<p class=\"sub\">≈ Estimado: esas marcadas no están terminadas.</p>");
            if (plan.Missing > 0) sb.Append("<p class=\"sub\">").Append(plan.Missing == 1 ? "Falta 1 prenda" : $"Faltan {plan.Missing} prendas").Append(" de las que se piden.</p>");

            var rows = Cutting.PiecesToCut(doc, order, f.Name).Where(r => r.Total > 0).ToArray();
            sb.Append("<table><tr><th>Pieza</th>").Append(rows.Any(r => r.In.Length > 0) ? "<th>De</th>" : "").Append("<th class=\"n\">Por prenda</th><th>Par</th><th>Tallas</th><th class=\"n\">Total</th></tr>");
            foreach (var r in rows)
                sb.Append("<tr><td>").Append(E(r.Piece.Name)).Append("</td>").Append(rows.Any(x => x.In.Length > 0) ? $"<td>{E(r.In.Length > 0 ? r.In : "Todos")}</td>" : "").Append("<td class=\"n\">").Append(r.PerGarment.ToString(Es))
                  .Append("</td><td>").Append(r.Cut?.Pairs == true ? "Sí" : "No").Append("</td><td>").Append(E(r.Cut?.Sizes is { } s ? string.Join(", ", s) : "Todas")).Append("</td><td class=\"n\">")
                  .Append(r.Total.ToString("#,0", Es)).Append("</td></tr>");
            sb.Append("<tr class=\"tot\"><td colspan=\"").Append(rows.Any(r => r.In.Length > 0) ? 5 : 4).Append("\">Total de piezas</td><td class=\"n\">").Append(rows.Sum(r => r.Total).ToString("#,0", Es)).Append("</td></tr></table>");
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
