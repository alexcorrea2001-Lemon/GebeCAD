using System.Globalization;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>Una pieza a cortar en la orden: cuántas lleva cada prenda y cuántas en total. <c>In</c>: de qué modelo o variante, si no es de todos.</summary>
public sealed record CutRow(PieceEntity Piece, PieceCut? Cut, int PerGarment, int Total, string In = "");

/// <summary>Cálculos del modelo y la orden: etiqueta de corte, piezas a cortar y paso a la marcada.</summary>
public static class Cutting
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>
    /// El modelo sin lo que apunta a piezas, tramos o tallas que ya no existen (tras borrar piezas o cambiar la tabla
    /// de tallas). Un corte que se queda sin ninguna de sus tallas pasa a «todas».
    /// </summary>
    public static GarmentModel Pruned(PatternDocument doc, GarmentModel m)
    {
        bool Known(string n) => GarmentModel.IndexOf(doc.Sizes, n) >= 0;
        PieceCut Fit(PieceCut c) => c.Sizes is { } s ? c with { Sizes = s.Where(Known).Distinct().ToArray() is { Length: > 0 } left ? left : null } : c;
        return m with
        {
            Cuts = m.Cuts.Where(kv => doc.FindPiece(kv.Key) is not null).ToDictionary(kv => kv.Key, kv => Fit(kv.Value)),
            // En una variante, una pieza de un tejido que ya no está va como en el modelo.
            Variants = [.. m.Variants.Select(v => v with { Changes = v.Changes.Where(c => doc.FindPiece(c.Key) is not null && (c.Value is null || m.FabricNamed(c.Value.Fabric) is not null)).ToDictionary(c => c.Key, c => c.Value is { } cut ? Fit(cut) : null) })],
            SeamExceptions = m.SeamExceptions.Where(e => doc.FindPiece(e.PieceId) is { } p && e.EdgeIndex < p.Edges.Count && Known(e.FromSize) && Known(e.ToSize)).ToArray(),
        };
    }

    /// <summary>La orden sin líneas de casado de piezas o líneas que ya no existen, ni cantidades de tallas que ya no están.</summary>
    public static ProductionOrder Pruned(PatternDocument doc, ProductionOrder o) => o with
    {
        MatchLines = o.MatchLines.Where(l => doc.FindPiece(l.PieceId) is { } p && (p.UsesLine(l.LineId) || p.UsesInternal(l.LineId))).Distinct().ToArray(),
        Quantities = o.Quantities.Where(kv => GarmentModel.IndexOf(doc.CutSizes, kv.Key) >= 0).ToDictionary(kv => kv.Key, kv => kv.Value),
        // Ni filas de colores, variantes o modelos que se han quitado, ni tejidos que ya no se usan.
        Rows = [.. from r in o.Rows
                   where r.Color < o.ColorCount
                   from m in doc.ForMarkers.Models.Where(m => m.Number == r.Model)
                   select r with { Quantities = r.Quantities.Where(kv => kv.Value != 0 && GarmentModel.IndexOf(m.Doc.CutSizes, kv.Key) >= 0).ToDictionary(kv => kv.Key, kv => kv.Value) } into r
                   where r.Quantities.Count > 0
                   select r],
        Fabrics = [.. o.Fabrics.Where(f => f.Name != o.Fabric && (doc.Model.FabricNamed(f.Name) is not null || doc.MarkerFabrics.Contains(f.Name)))],
    };

    /// <summary>«Cortar 2 (par) · Principal», con las tallas si no son todas. Null si la pieza no tiene corte en el modelo.</summary>
    public static string? Label(PatternDocument doc, PieceEntity piece)
    {
        if (doc.Model.CutOf(piece.Id) is not { } cut) return null;
        var text = $"Cortar {cut.Quantity}{(cut.Pairs ? " (par)" : "")} · {cut.Fabric}";
        if (cut.Sizes is { } s && s.Count < doc.Sizes.Count) text += " · tallas " + SizesText(doc.Sizes, s);
        return text;
    }

    /// <summary>Tallas por orden de la tabla; las seguidas, como rango («38–42, 46»).</summary>
    public static string SizesText(SizeTable sizes, IReadOnlyList<string> chosen)
    {
        var idx = chosen.Select(n => GarmentModel.IndexOf(sizes, n)).Where(i => i >= 0).Distinct().OrderBy(i => i).ToArray();
        var parts = new List<string>();
        for (var i = 0; i < idx.Length;)
        {
            var j = i;
            while (j + 1 < idx.Length && idx[j + 1] == idx[j] + 1 && idx[j + 1] < sizes.Regular) j++; // las especiales, una a una: no van seguidas
            parts.Add(j - i >= 2 ? $"{sizes.Names[idx[i]]}–{sizes.Names[idx[j]]}" : string.Join(", ", idx[i..(j + 1)].Select(k => sizes.Names[k])));
            i = j + 1;
        }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Piezas que se cortan de un tejido en la orden (el suyo, si no se dice), de todos los modelos y variantes. Las piezas sin corte en el modelo cuentan
    /// como «cortar 1» del primer tejido, para no olvidarlas.
    /// </summary>
    public static IReadOnlyList<CutRow> PiecesToCut(PatternDocument doc, ProductionOrder order, string? fabric = null)
    {
        fabric ??= order.Fabric;
        var rows = new List<CutRow>();
        var book = doc.ForMarkers;
        // Una pieza que va igual en varias variantes sale una sola vez, con todas las prendas.
        foreach (var own in book.Models.GroupBy(m => m.Doc))
            foreach (var piece in own.Key.PiecesOnTable)
            {
                var lines = own.Where(m => m.Doc.Model.Carries(piece.Id, m.Variant) && (doc.Model.Fabrics.Count == 0 && m.IsOurs || book.FabricOf(m.IdOf(piece.Id)) == fabric)).ToArray();
                foreach (var same in lines.GroupBy(m => m.Doc.Model.CutOf(piece.Id, m.Variant)))
                {
                    var per = same.Key?.Quantity ?? 1;
                    var total = same.Sum(m => Enumerable.Range(0, m.Doc.CutSizes.Count).Where(k => CutsInSize(m.Doc, piece.Id, k, m.Variant)).Sum(k => order.QuantityOf(m.Number, m.Doc.CutSizes.Names[k]) * per));
                    var all = same.Count() == book.Models.Count();
                    rows.Add(new CutRow(piece, same.Key, per, total, all ? "" : string.Join(", ", same.Select(m => m.Name))));
                }
            }
        return rows;
    }

    /// <summary>
    /// Marcada sin empezar de un tejido (0.42): su ancho, y las prendas de la orden o, sin orden, las de la marcada que ya esté hecha. Las piezas por
    /// prenda no se escriben: salen del modelo.
    /// </summary>
    public static Marker NewMarker(PatternDocument doc, string fabric)
    {
        var start = Marker.CreateDefault(doc.Sizes) with { Fabric = fabric };
        if (doc.Model.Fabrics.FirstOrDefault(f => f.Name == fabric) is { } own) start = start with { FabricWidthMm = own.WidthMm };
        if (doc.Order is { } order && order.TotalGarments(doc) > 0)
        {
            start = start with { SizeQuantities = [.. doc.CutSizes.Names.Select(order.QuantityOf)] };
            if (order.Fabric == fabric)
                start = start with
                {
                    FabricWidthMm = order.WidthMm,
                    Settings = MarkerSettings.Default with { GapMm = order.GapMm, MaxPlies = order.MaxPlies, MaxSpreadMm = order.MaxSpreadMm, Rotate180Allowed = order.Direction == FabricDirection.BothWays },
                };
        }
        else if (doc.Markers.FirstOrDefault(m => m.SizeQuantities.Sum() > 0) is { } made) start = start with { SizeQuantities = made.SizeQuantities };
        foreach (var other in doc.ForMarkers.Models.Where(x => x.Number > 0))
            start = start.WithQuantities(other.Number, doc.Order is { } o && o.TotalGarments(doc) > 0 && o.Rows.Any(r => r.Model == other.Number) ? [.. other.Doc.CutSizes.Names.Select(n => o.QuantityOf(other.Number, n))] : doc.Markers.Select(m => m.Quantities(other.Number)).FirstOrDefault(q => q.Count > 0)
                ?? doc.Guests.FirstOrDefault(g => g.Number == other.Number)?.Quantities ?? new int[doc.CutSizes.Count]);
        return doc.Order is null ? start : Smaller(start);
    }

    /// <summary>
    /// Un pedido grande no cabe en una marcada: mientras no se reparte (0.52), se empieza con las mismas proporciones en pequeño o, si no salen justas, con una
    /// prenda de cada talla que se pide.
    /// </summary>
    private static Marker Smaller(Marker m)
    {
        const int most = 30;
        int[] all = [.. m.SizeQuantities, .. m.GuestQuantities.Values.SelectMany(q => q)];
        if (all.Sum() <= most) return m;
        var common = all.Where(q => q > 0).Aggregate((a, b) =>
        {
            while (b > 0) (a, b) = (b, a % b);
            return a;
        });
        int Fewer(int q) => q == 0 ? 0 : all.Sum() / common <= most ? q / common : 1;
        return m with { SizeQuantities = [.. m.SizeQuantities.Select(Fewer)], GuestQuantities = m.GuestQuantities.ToDictionary(g => g.Key, g => (IReadOnlyList<int>)[.. g.Value.Select(Fewer)]) };
    }

    /// <summary>¿Se corta la pieza en esa talla según el modelo? (Sin corte en el modelo: en todas.) Una talla especial se corta como la suya.</summary>
    public static bool CutsInSize(PatternDocument doc, int pieceId, int sizeIndex, int variant = 0) =>
        doc.Model.CutOf(pieceId, variant) is not { } cut || cut.InSize(doc.Sizes.Names[doc.TableSizeOf(sizeIndex)]);

    /// <summary>
    /// Tallas escritas a mano: vacío o «todas» = todas (null); «38-42, 46» = esas. Devuelve el motivo si alguna no
    /// está en la tabla. El resultado va en el orden de la tabla.
    /// </summary>
    public static (IReadOnlyList<string>? Sizes, string? Error) ParseSizes(SizeTable sizes, string text)
    {
        var t = text.Trim();
        if (t.Length == 0 || t.Equals("todas", StringComparison.OrdinalIgnoreCase)) return (null, null);
        var chosen = new SortedSet<int>();
        foreach (var part in t.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split(['-', '–', '—'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (ends.Length is < 1 or > 2) return (null, $"No entiendo «{part}». Escribe, por ejemplo, 38-42, 46");
            var idx = ends.Select(n => GarmentModel.IndexOf(sizes, n)).ToArray();
            for (var i = 0; i < idx.Length; i++)
                if (idx[i] < 0) return (null, $"La talla {ends[i]} no está en la tabla de tallas ({string.Join(", ", sizes.Names)}).");
            for (var k = idx.Min(); k <= idx.Max(); k++) chosen.Add(k);
        }
        return (chosen.Select(k => sizes.Names[k]).ToArray(), null);
    }

    /// <summary>
    /// El modelo con otro margen en esos tramos y tallas (la talla base se ignora: usa el margen general). Las tallas
    /// seguidas van en una sola excepción; las excepciones anteriores de esas mismas tallas y tramos se quitan.
    /// </summary>
    public static GarmentModel WithSeamBySize(PatternDocument doc, GarmentModel model, int pieceId, IReadOnlyList<int> edges, IReadOnlyList<string> sizeNames, double seamMm)
    {
        var sizes = doc.Sizes;
        var idx = sizeNames.Select(n => GarmentModel.IndexOf(sizes, n)).Where(k => k >= 0 && k != sizes.BaseIndex).Distinct().OrderBy(k => k).ToArray();
        var runs = new List<(int From, int To)>();
        for (var i = 0; i < idx.Length;)
        {
            var j = i;
            while (j + 1 < idx.Length && idx[j + 1] == idx[j] + 1) j++;
            runs.Add((idx[i], idx[j]));
            i = j + 1;
        }
        var list = model.SeamExceptions.Where(e =>
        {
            if (e.PieceId != pieceId || !edges.Contains(e.EdgeIndex)) return true;
            var (a, b) = (GarmentModel.IndexOf(sizes, e.FromSize), GarmentModel.IndexOf(sizes, e.ToSize));
            // Se quita si todas sus tallas quedan cubiertas por la nueva.
            return Enumerable.Range(Math.Min(a, b), Math.Abs(b - a) + 1).Any(k => !idx.Contains(k));
        }).ToList();
        foreach (var edge in edges)
            foreach (var (from, to) in runs)
                list.Add(new SeamException(pieceId, edge, sizes.Names[from], sizes.Names[to], seamMm));
        return model with { SeamExceptions = list };
    }

    internal static string Cm(double mm) => (mm / 10).ToString("0.##", Es);
}
