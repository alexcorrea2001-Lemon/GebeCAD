using System.Globalization;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Output;

/// <summary>Marco de la tela en la marcada: entero, solo el borde de abajo o ninguno.</summary>
public enum PlotFrame
{
    All,
    Bottom,
    None,
}

/// <summary>Qué se escribe en cada pieza de la marcada (0.51).</summary>
[Flags]
public enum MarkerData
{
    None = 0,
    Name = 1,
    Size = 2,

    /// <summary>De qué prenda es, para que no se mezclen al coserlas.</summary>
    Garment = 4,

    /// <summary>En las que van en pares, si es la derecha o la izquierda.</summary>
    Side = 8,
    Model = 16,
    Category = 32,
    Description = 64,

    /// <summary>Un texto igual en todas.</summary>
    Text = 128,
}

/// <summary>Lo que llevan escrito las piezas de una categoría, en vez de lo de las demás.</summary>
public sealed record CategoryData(string Category, MarkerData Data);

/// <summary>Cómo se saca la marcada en papel (0.41). Se recuerda de una vez para otra.</summary>
public sealed record MarkerPlot
{
    public static MarkerPlot Default { get; } = new();

    public PlotFrame Frame { get; init; } = PlotFrame.All;
    public bool Sew { get; init; }
    public bool Internals { get; init; } = true;
    public bool Grain { get; init; } = true;
    public bool Notches { get; init; } = true;
    public bool Drills { get; init; } = true;

    /// <summary>Datos al pie: código, orden, modelo, ancho, largo, aprovechamiento, tallas y fecha.</summary>
    public bool Info { get; init; } = true;

    /// <summary>Las rayas de la tela, a trazos, si la marcada las lleva (0.43).</summary>
    public bool Pattern { get; init; } = true;

    /// <summary>Las líneas de guía, con su texto (0.51).</summary>
    public bool Guides { get; init; } = true;

    /// <summary>Qué se escribe en cada pieza (0.51).</summary>
    public MarkerData Data { get; init; } = MarkerPlotting.Usual;

    /// <summary>Las categorías que llevan otra cosa: en las piezas pequeñas suele sobrar casi todo.</summary>
    public IReadOnlyList<CategoryData> ByCategory { get; init; } = [];

    public string Text { get; init; } = "";

    /// <summary>Número o letra de la primera prenda («1», «100», «A»); las demás van seguidas.</summary>
    public string FirstGarment { get; init; } = "1";

    /// <summary>Empezar a contar las prendas otra vez en cada modelo.</summary>
    public bool GarmentsPerModel { get; init; }

    /// <summary>En los pares, la pieza dibujada es la izquierda. Si no, la derecha.</summary>
    public bool DrawnIsLeft { get; init; }

    public const int MaxTextLength = 60;

    public PlotTextAt TextAt { get; init; } = PlotTextAt.Center;
    public double ScaleXPct { get; init; } = 100;
    public double ScaleYPct { get; init; } = 100;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsRealSize => ScaleXPct == 100 && ScaleYPct == 100;

    public string? Validate() => (PiecePlot.Default with { ScaleXPct = ScaleXPct, ScaleYPct = ScaleYPct }).Validate();

    private static bool Valid(CategoryData c) => c is { Category.Length: > 0 and <= PieceInfo.MaxCategory };

    public MarkerPlot Normalized() => this with
    {
        Frame = Enum.IsDefined(Frame) ? Frame : PlotFrame.All,
        TextAt = Enum.IsDefined(TextAt) ? TextAt : PlotTextAt.Center,
        Text = Text is { Length: <= MaxTextLength } ? Text : "",
        FirstGarment = FirstGarment is { Length: <= 9 } ? FirstGarment : "1",
        ByCategory = ByCategory is not { } own ? [] : own.All(Valid) ? own : [.. own.Where(Valid)],
        ScaleXPct = (Default with { ScaleXPct = ScaleXPct }).Validate() is null ? ScaleXPct : 100,
        ScaleYPct = (Default with { ScaleYPct = ScaleYPct }).Validate() is null ? ScaleYPct : 100,
    };
}

/// <summary>Prepara la marcada para el plotter o la impresora, con lo que lleva cada pieza por dentro y los datos para el cortador al pie.</summary>
public static class MarkerPlotting
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Lo que se escribe si no se elige otra cosa.</summary>
    public const MarkerData Usual = MarkerData.Name | MarkerData.Size;

    public static PlotSheet Build(PatternDocument doc, Marker m, MarkerPlot plot, DateTime when)
    {
        if (plot.Validate() is { } error) throw new ArgumentException(error);
        var placements = MarkerGeometry.ValidPlacements(doc, m);
        if (placements.Count == 0) return new PlotSheet([], []);
        var scale = new Affine2(plot.ScaleXPct / 100, 0, 0, plot.ScaleYPct / 100, Vec2.Zero);
        var paths = new List<PlotPath>();
        var texts = new List<PlotText>();
        void Add(PlotPath p, Affine2 map) => paths.Add(p with { Points = p.Points.Select(map.Apply).ToArray() });
        var length = Math.Max(MarkerGeometry.Length(doc, m), 1);
        if (plot.Frame == PlotFrame.All) Add(new PlotPath(PlotKind.Frame, [Vec2.Zero, new Vec2(length, 0), new Vec2(length, m.LayWidthMm), new Vec2(0, m.LayWidthMm)], true), scale);
        if (plot.Frame == PlotFrame.Bottom) Add(new PlotPath(PlotKind.Frame, [Vec2.Zero, new Vec2(length, 0)], false), scale);
        if (plot.Pattern)
        {
            foreach (var x in MarkerGeometry.Lines(m.Options.Pattern.PlaidMm, m.Options.Pattern.PlaidOffsetMm, length)) Add(new PlotPath(PlotKind.Guide, [new Vec2(x, 0), new Vec2(x, m.LayWidthMm)], false), scale);
            foreach (var y in MarkerGeometry.Lines(m.Options.Pattern.StripeMm, m.Options.Pattern.StripeOffsetMm, m.LayWidthMm)) Add(new PlotPath(PlotKind.Guide, [new Vec2(0, y), new Vec2(length, y)], false), scale);
        }
        if (plot.Guides)
            foreach (var g in m.Guides)
            {
                var (a, b) = g.Ends(m.LayWidthMm, length);
                if (a.X > b.X) (a, b) = (b, a);
                // Más allá de la última pieza no se gasta papel en ella.
                if (a.X > length + 0.5) continue;
                if (b.X > length + 0.5) b = a + (b - a) * ((length - a.X) / (b.X - a.X));
                Add(new PlotPath(PlotKind.Guide, [a, b], false), scale);
                if (g.Text.Length == 0) continue;
                // Encima de la que va a lo largo; en las demás, junto a su punta de arriba.
                var wide = g.Text.Length * 8 * PlotText.LetterWidth;
                var at = g.Kind == GuideKind.Across ? b + new Vec2(0, 10) : g.Kind == GuideKind.Along ? a + new Vec2(wide / 2 + 5, 8) : (a.Y > b.Y ? a : b) + new Vec2(0, 10);
                texts.Add(new PlotText(scale.Apply(at), g.Text, 8));
            }
        foreach (var p in placements)
        {
            var piece = doc.ForMarkers.Sized(p).Piece;
            var map = MarkerGeometry.PlacedMap(doc, m, p).Then(scale);
            var cut = MarkerGeometry.PlacedShape(doc, m, p);
            Add(new PlotPath(PlotKind.Cut, cut, true), scale);
            foreach (var d in MarkerGeometry.PlacedPaths(doc, m, p))
                if (Wanted(plot, d.Kind)) Add(d, scale);
            // En media pieza o en una parte, el hilo puede caer fuera: se escribe en el centro.
            (Vec2, Vec2)? grain = p.Folded || p.Instance.Part is not null ? null : (map.Apply(piece.GrainStart), map.Apply(piece.GrainEnd));
            texts.AddRange(PlotDrawing.Label(cut.Select(scale.Apply).ToArray(), LinesOf(doc, m, p, plot),
                plot.TextAt == PlotTextAt.Grain ? grain : null, plot.Grain ? grain : null));
        }
        if (plot.Info)
        {
            var y = -14.0;
            foreach (var line in Info(doc, m, placements.Count, length, when))
            {
                texts.Add(new PlotText(new Vec2(line.Length * 8 * PlotText.LetterWidth / 2, y), line, 8));
                y -= 13;
            }
        }
        return new PlotSheet(paths, texts);
    }

    /// <summary>Lo que se escribe en una pieza colocada, de arriba abajo, con el alto de cada línea.</summary>
    public static IReadOnlyList<(string Text, double HeightMm)> LinesOf(PatternDocument doc, Marker m, Placement p, MarkerPlot plot)
    {
        var book = doc.ForMarkers;
        var id = p.Instance.PieceId;
        var info = book.InfoOf(id);
        static string Key(string s) => Ui.CommandSearch.Normalize(s).Trim();
        var data = info.Category.Length > 0 && plot.ByCategory.FirstOrDefault(c => Key(c.Category) == Key(info.Category)) is { } own ? own.Data : plot.Data;
        var lines = new List<(string, double)>();
        void Add(MarkerData what, double height, string text)
        {
            if (data.HasFlag(what) && text.Trim().Length > 0) lines.Add((text.Trim(), height));
        }
        var model = MarkerBook.ModelOf(id);
        Add(MarkerData.Model, 7, model == 0 && doc.Model.Variants.Count == 0 ? doc.Model.Reference : book.Models.FirstOrDefault(x => x.Number == model).Name ?? "");
        Add(MarkerData.Name, 10, book.PieceOf(id).Name + MarkerGeometry.PartName(p));
        Add(MarkerData.Size, 8, "Talla " + book.SizeName(p.Instance));
        if (data.HasFlag(MarkerData.Garment))
        {
            string[] codes = [.. MarkerGeometry.GarmentsOf(doc, m, p, plot.GarmentsPerModel).Select(i => GarmentCode(plot.FirstGarment, i))];
            lines.Add((codes.Length == 1 ? "Prenda " + codes[0] : "Prendas " + string.Join(" y ", codes), 8));
        }
        Add(MarkerData.Category, 7, info.Category);
        Add(MarkerData.Description, 7, info.Description);
        if (book.CutOf(id) is { Pairs: true })
            Add(MarkerData.Side, 7, m.Options.PerPlacement == 2 ? "Derecha e izquierda" : p.Flipped != plot.DrawnIsLeft ? "Izquierda" : "Derecha");
        Add(MarkerData.Text, 7, plot.Text);
        return lines;
    }

    /// <summary>El número de una prenda contando desde la primera: 1, 2, 3…, o con letras A, B… Z, AA, AB… Si la primera no se entiende, desde 1.</summary>
    public static string GarmentCode(string first, int index)
    {
        first = first.Trim().ToUpperInvariant();
        if (first.Length is > 0 and <= 4 && first.All(c => c is >= 'A' and <= 'Z'))
        {
            var n = first.Aggregate(0, (sum, c) => sum * 26 + (c - 'A' + 1)) + index;
            var code = "";
            for (; n > 0; n = (n - 1) / 26) code = (char)('A' + (n - 1) % 26) + code;
            return code;
        }
        return ((int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var from) ? from : 1) + index).ToString(CultureInfo.InvariantCulture);
    }

    private static bool Wanted(MarkerPlot plot, PlotKind kind) => kind switch
    {
        PlotKind.Sew => plot.Sew,
        PlotKind.Internal => plot.Internals,
        PlotKind.Grain => plot.Grain,
        PlotKind.Notch => plot.Notches,
        PlotKind.Drill => plot.Drills,
        _ => true,
    };

    /// <summary>Datos al pie de la marcada, en tres líneas.</summary>
    private static IEnumerable<string> Info(PatternDocument doc, Marker m, int pieces, double lengthMm, DateTime when)
    {
        static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        string Cm(double mm) => (mm / 10).ToString("0.#", Es) + " cm";
        var order = doc.Order is { Number.Length: > 0 } o ? "Orden " + o.Number : null;
        var first = Join(m.Options.Code, order, doc.Model.Reference, doc.Model.Description, doc.Model.Fabrics.Count > 0 ? m.Fabric : doc.Order?.Fabric)
            + (doc.MarkersOf(m.Fabric).Count is > 1 and var all ? $", marcada {m.Number} de {all}" : "");
        if (first.Length > 0) yield return first;
        var sizes = MarkerGeometry.ModelsIn(doc, m).Select(x => (x.Number, x.Name, Sizes: string.Join(", ", Enumerable.Range(0, x.Doc.CutSizes.Count).Where(k => m.QuantityOf(x.Number, k) > 0)
            .Select(k => $"{x.Doc.CutSizes.Names[k]} × {m.QuantityOf(x.Number, k)}")))).Where(x => x.Sizes.Length > 0).ToArray();
        yield return Join(string.Join(" · ", sizes.Select(x => (x.Number > 0 ? x.Name + ": tallas " : "Tallas ") + x.Sizes)), pieces + (pieces == 1 ? " pieza" : " piezas"), MarkerGeometry.PliesText(m));
        yield return Join("Ancho " + Cm(m.FabricWidthMm), MarkerGeometry.SpreadName(m.Options.Spread) is { } spread ? "Tela " + spread : null, "Largo " + Cm(lengthMm), $"Aprovechamiento {MarkerGeometry.EfficiencyPercent(doc, m).ToString("0.#", Es)} %", when.ToString("dd/MM/yyyy", Es));
    }
}
