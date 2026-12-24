using System.Globalization;
using System.Net;
using System.Text;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>Hoja de costo para imprimir (0.40): página que se abre en el navegador, como la hoja de orden.</summary>
public static class CostPage
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Html(PatternDocument doc, CostSheet sheet, string currency, DateTime date)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        static string Percent(double v) => v.ToString("0.#", Es) + " %";
        string Money(double? v) => v is double amount ? E(Costing.Money(amount, currency)) : "Sin precio";
        var model = doc.Model;
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Costo</title><style>")
          .Append("@page{size:A4;margin:14mm}body{font-family:'Segoe UI',Arial,sans-serif;font-size:11pt;color:#1d2733;margin:0}")
          .Append("h1{font-size:18pt;margin:0 0 2mm}h2{font-size:12pt;margin:6mm 0 2mm;border-bottom:1px solid #9aa6b2;padding-bottom:1mm}")
          .Append(".sub{color:#5f6b78;margin:0 0 4mm}table{border-collapse:collapse;width:100%}th,td{border:1px solid #9aa6b2;padding:1.5mm 2mm;text-align:left}")
          .Append("th{background:#eef1f4}td.n,th.n{text-align:right}.tot td{font-weight:600}ul{margin:2mm 0;padding-left:5mm}.foot{margin-top:8mm;color:#5f6b78;font-size:9pt}")
          .Append("</style></head><body><h1>Costo</h1><p class=\"sub\">");
        var name = string.Join(" · ", new[] { model.Reference, model.Description }.Where(t => t.Length > 0));
        sb.Append(E(name.Length > 0 ? "Modelo " + name : "Modelo sin referencia"));
        if (sheet.FromOrder && doc.Order is { Number.Length: > 0 } order) sb.Append(" · Orden ").Append(E(order.Number));
        sb.Append(" · ").Append(date.ToString("d 'de' MMMM 'de' yyyy", Es)).Append("</p><p>")
          .Append(sheet.Garments == 1 ? "1 prenda" : sheet.Garments.ToString("#,0", Es) + " prendas").Append("</p>");

        sb.Append("<h2>Por tejido</h2><table><tr><th>Tejido</th><th class=\"n\">Ancho</th><th class=\"n\">Aprovech.</th><th class=\"n\">Desperdicio</th><th class=\"n\">Tela</th><th class=\"n\">Por prenda</th><th class=\"n\">Costo</th><th class=\"n\">Por prenda</th></tr>");
        var used = sheet.Fabrics.Where(f => f.Pieces > 0).ToArray();
        foreach (var f in used)
        {
            sb.Append("<tr><td>").Append(E(f.Fabric)).Append("</td>");
            foreach (var cell in new[] { Cutting.Cm(f.WidthMm) + " cm", Percent(f.EfficiencyPct), Percent(f.WastePct), Costing.Metres(f.LengthMm), Costing.Metres(f.PerGarmentMm), Money(f.Cost), f.Cost is null ? "" : Money(f.CostPerGarment) })
                sb.Append("<td class=\"n\">").Append(cell).Append("</td>");
            sb.Append("</tr>");
        }
        if (sheet.Total is not null)
            sb.Append("<tr class=\"tot\"><td colspan=\"6\">Total de la tela").Append(sheet.WithoutPrice.Count > 0 ? " (sin " + E(string.Join(", ", sheet.WithoutPrice)) + ")" : "")
              .Append("</td><td class=\"n\">").Append(Money(sheet.Total)).Append("</td><td class=\"n\">").Append(Money(sheet.PerGarment)).Append("</td></tr>");
        sb.Append("</table><ul>");
        foreach (var f in used) sb.Append("<li>").Append(E(f.Fabric)).Append(": ").Append(E(f.Note)).Append("</li>");
        sb.Append("</ul>");

        if (sheet.Expenses.Count > 0)
        {
            sb.Append("<h2>Otros gastos</h2><table><tr><th>Gasto</th><th class=\"n\">Por prenda</th><th class=\"n\">Todas</th></tr>");
            foreach (var e in sheet.Expenses)
                sb.Append("<tr><td>").Append(E(e.Name)).Append("</td><td class=\"n\">").Append(Money(e.Amount)).Append("</td><td class=\"n\">").Append(Money(e.Amount * sheet.Garments)).Append("</td></tr>");
            sb.Append("</table><h2>Total por prenda</h2><table><tr><th></th><th class=\"n\">Cada prenda</th><th class=\"n\">Todas</th></tr>")
              .Append("<tr><td>Tela</td><td class=\"n\">").Append(Money(sheet.PerGarment)).Append("</td><td class=\"n\">").Append(Money(sheet.Total)).Append("</td></tr>")
              .Append("<tr><td>Otros gastos</td><td class=\"n\">").Append(Money(sheet.ExpensesPerGarment)).Append("</td><td class=\"n\">").Append(Money(sheet.ExpensesPerGarment * sheet.Garments)).Append("</td></tr>")
              .Append("<tr class=\"tot\"><td>Total</td><td class=\"n\">").Append(Money(sheet.AllPerGarment)).Append("</td><td class=\"n\">").Append(Money(sheet.AllTotal)).Append("</td></tr></table>");
        }

        if (sheet.Variants.Count > 1)
        {
            sb.Append("<h2>Cada variante</h2><table><tr><th>Variante</th><th class=\"n\">Prendas</th><th class=\"n\">Cada una</th></tr>");
            foreach (var v in sheet.Variants)
                sb.Append("<tr><td>").Append(E(v.Name)).Append("</td><td class=\"n\">").Append(v.Garments.ToString("#,0", Es)).Append("</td><td class=\"n\">").Append(Money(v.PerGarment is null && sheet.Expenses.Count == 0 ? null : (v.PerGarment ?? 0) + sheet.ExpensesPerGarment)).Append("</td></tr>");
            sb.Append("</table>");
        }

        sb.Append("<h2>Tela de una prenda, por talla").Append(sheet.SizesOf.Length > 0 ? $" ({E(sheet.SizesOf)})" : "").Append("</h2><table><tr><th>Tejido</th>");
        foreach (var n in doc.CutSizes.Names) sb.Append("<th class=\"n\">").Append(E(n)).Append("</th>");
        sb.Append("</tr><tr><td>Prendas</td>");
        foreach (var q in sheet.Quantities) sb.Append("<td class=\"n\">").Append(q.ToString("#,0", Es)).Append("</td>");
        sb.Append("</tr>");
        foreach (var f in used)
        {
            sb.Append("<tr><td>").Append(E(f.Fabric)).Append("</td>");
            foreach (var mm in f.PerSizeMm) sb.Append("<td class=\"n\">").Append(Costing.Metres(mm)).Append("</td>");
            sb.Append("</tr>");
        }
        sb.Append("</table><p class=\"foot\">Hecha con GEBECAD Professional.").Append(sheet.Expenses.Count > 0 ? "" : " Solo cuenta la tela.").Append("</p></body></html>");
        return sb.ToString();
    }
}
