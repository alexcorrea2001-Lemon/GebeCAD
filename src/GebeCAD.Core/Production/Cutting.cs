using System.Globalization;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Production;

/// <summary>Una pieza a cortar en la orden: cuántas lleva cada prenda y cuántas en total.</summary>
public sealed record CutRow(PieceEntity Piece, PieceCut? Cut, int PerGarment, int Total);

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
        return m with
        {
            Cuts = m.Cuts.Where(kv => doc.FindPiece(kv.Key) is not null).ToDictionary(kv => kv.Key, kv => kv.Value.Sizes is { } s
                ? kv.Value with { Sizes = s.Where(Known).Distinct().ToArray() is { Length: > 0 } left ? left : null }
                : kv.Value),
            SeamExceptions = m.SeamExceptions.Where(e => doc.FindPiece(e.PieceId) is { } p && e.EdgeIndex < p.Edges.Count && Known(e.FromSize) && Known(e.ToSize)).ToArray(),
        };
    }

    /// <summary>La orden sin líneas de casado de piezas o líneas que ya no existen, ni cantidades de tallas que ya no están.</summary>
    public static ProductionOrder Pruned(PatternDocument doc, ProductionOrder o) => o with
    {
        MatchLines = o.MatchLines.Where(l => doc.FindPiece(l.PieceId) is { } p && (p.UsesLine(l.LineId) || p.UsesInternal(l.LineId))).Distinct().ToArray(),
        Quantities = o.Quantities.Where(kv => GarmentModel.IndexOf(doc.Sizes, kv.Key) >= 0).ToDictionary(kv => kv.Key, kv => kv.Value),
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
            while (j + 1 < idx.Length && idx[j + 1] == idx[j] + 1) j++;
            parts.Add(j - i >= 2 ? $"{sizes.Names[idx[i]]}–{sizes.Names[idx[j]]}" : string.Join(", ", idx[i..(j + 1)].Select(k => sizes.Names[k])));
            i = j + 1;
        }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Piezas del tejido de la orden. Las piezas sin corte en el modelo cuentan como «cortar 1» del primer tejido
    /// del modelo (o de cualquiera si el modelo no tiene tejidos), para no olvidarlas.
    /// </summary>
    public static IReadOnlyList<CutRow> PiecesToCut(PatternDocument doc, ProductionOrder order)
    {
        var defaultFabric = doc.Model.Fabrics.FirstOrDefault()?.Name;
        var rows = new List<CutRow>();
        foreach (var piece in doc.Pieces)
        {
            var cut = doc.Model.CutOf(piece.Id);
            var fabric = cut?.Fabric ?? defaultFabric ?? order.Fabric;
            if (fabric != order.Fabric) continue;
            var per = cut?.Quantity ?? 1;
            var total = doc.Sizes.Names.Where(n => cut?.InSize(n) ?? true).Sum(n => order.QuantityOf(n) * per);
            rows.Add(new CutRow(piece, cut, per, total));
        }
        return rows;
    }

    /// <summary>
    /// Marcada para la orden: su ancho, la cantidad por talla y, como piezas por prenda, las del modelo (0 si la pieza es
    /// de otro tejido). Se quitan las piezas colocadas que ya no hacen falta.
    /// </summary>
    public static Marker ToMarker(PatternDocument doc, ProductionOrder order)
    {
        var current = doc.Marker;
        var rows = PiecesToCut(doc, order).ToDictionary(r => r.Piece.Id);
        var copies = doc.Pieces.ToDictionary(p => p.Id, p => rows.TryGetValue(p.Id, out var r) ? r.PerGarment : 0);
        var quantities = doc.Sizes.Names.Select(order.QuantityOf).ToArray();
        var draft = new Marker(order.WidthMm, quantities, copies, []);
        var needed = MarkerGeometry.RequiredInstances(doc, draft).ToHashSet();
        return draft with { Placements = current.Placements.Where(p => needed.Contains(p.Instance)).ToArray() };
    }

    /// <summary>¿Se corta la pieza en esa talla según el modelo? (Sin corte en el modelo: en todas.)</summary>
    public static bool CutsInSize(PatternDocument doc, int pieceId, int sizeIndex) =>
        doc.Model.CutOf(pieceId) is not { } cut || cut.InSize(doc.Sizes.Names[sizeIndex]);

    internal static string Cm(double mm) => (mm / 10).ToString("0.##", Es);
}
