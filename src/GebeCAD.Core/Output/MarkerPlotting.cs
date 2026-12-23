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

    public PlotTextAt TextAt { get; init; } = PlotTextAt.Center;
    public double ScaleXPct { get; init; } = 100;
    public double ScaleYPct { get; init; } = 100;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsRealSize => ScaleXPct == 100 && ScaleYPct == 100;

    public string? Validate() => (PiecePlot.Default with { ScaleXPct = ScaleXPct, ScaleYPct = ScaleYPct }).Validate();

    public MarkerPlot Normalized() => this with
    {
        Frame = Enum.IsDefined(Frame) ? Frame : PlotFrame.All,
        TextAt = Enum.IsDefined(TextAt) ? TextAt : PlotTextAt.Center,
        ScaleXPct = (Default with { ScaleXPct = ScaleXPct }).Validate() is null ? ScaleXPct : 100,
        ScaleYPct = (Default with { ScaleYPct = ScaleYPct }).Validate() is null ? ScaleYPct : 100,
    };
}

/// <summary>Prepara la marcada para el plotter o la impresora, con lo que lleva cada pieza por dentro y los datos para el cortador al pie.</summary>
public static class MarkerPlotting
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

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
        foreach (var p in placements)
        {
            var sized = doc.ForSize(p.Instance.SizeIndex).Whole;
            var piece = sized.PieceOf(p.Instance.PieceId);
            var map = MarkerGeometry.PlacedMap(doc, p).Then(scale);
            var cut = MarkerGeometry.PlacedShape(doc, p);
            Add(new PlotPath(PlotKind.Cut, cut, true), scale);
            foreach (var d in MarkerGeometry.PlacedPaths(doc, p))
                if (Wanted(plot, d.Kind)) Add(d, scale);
            // En media pieza o en una parte, el hilo puede caer fuera: se escribe en el centro.
            (Vec2, Vec2)? grain = p.Folded || p.Instance.Part is not null ? null : (map.Apply(piece.GrainStart), map.Apply(piece.GrainEnd));
            texts.AddRange(PlotDrawing.Label(cut.Select(scale.Apply).ToArray(), [(piece.Name + MarkerGeometry.PartName(p), 10), ($"Talla {doc.CutSizes.Names[p.Instance.SizeIndex]}", 8)],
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
        var first = Join(m.Options.Code, order, doc.Model.Reference, doc.Model.Description, doc.Model.Fabrics.Count > 0 ? m.Fabric : doc.Order?.Fabric);
        if (first.Length > 0) yield return first;
        var sizes = Enumerable.Range(0, doc.CutSizes.Count).Where(k => m.QuantityOf(k) > 0).Select(k => $"{doc.CutSizes.Names[k]} × {m.QuantityOf(k)}");
        yield return Join("Tallas " + string.Join(", ", sizes), pieces + (pieces == 1 ? " pieza" : " piezas"));
        yield return Join("Ancho " + Cm(m.FabricWidthMm), MarkerGeometry.SpreadName(m.Options.Spread) is { } spread ? "Tela " + spread : null, "Largo " + Cm(lengthMm), $"Aprovechamiento {MarkerGeometry.EfficiencyPercent(doc, m).ToString("0.#", Es)} %", when.ToString("dd/MM/yyyy", Es));
    }
}
