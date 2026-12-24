using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Output;

/// <summary>0.41: la marcada sale con piquetes, taladros, hilo y líneas de dentro, en su sitio aunque la pieza vaya girada o volteada.</summary>
public class MarkerPlottingTests
{
    private static readonly DateTime When = new(2026, 12, 23, 9, 0, 0);
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42"], 1));
    private readonly UndoStack stack;
    private readonly int piece;

    public MarkerPlottingTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(new Vec2(1000, 500), 300, 200);
        stack.Execute(rect);
        var inner = Construct.Line((null, new Vec2(1050, 550)), (null, new Vec2(1250, 550)));
        stack.Execute(inner);
        stack.Execute(PieceEdits.CreateTrace(doc, rect.CreatedLineIds, inner.CreatedLineIds, null, 10, "Delantero"));
        piece = doc.Pieces[0].Id;
        stack.Execute(new AddNotchCommand(piece, rect.CreatedLineIds[0], 80));
        stack.Execute(new AddNotchCommand(piece, rect.CreatedLineIds[1], 60));
        stack.Execute(new AddDrillCommand(piece, new Vec2(1080, 620), 3));
        Place(false, false);
    }

    private void Place(bool rotated, bool flipped) =>
        stack.Execute(new SetMarkerCommand(doc.Marker with { SizeQuantities = [0, 2, 1], Placements = [new Placement(new MarkerInstance(piece, 1, 0), new Vec2(40, 70), rotated, flipped)] }, "M"));

    private PlotSheet Sheet(MarkerPlot? plot = null) => MarkerPlotting.Build(doc, doc.Marker, plot ?? MarkerPlot.Default, When);

    private static double ToOutline(IReadOnlyList<Vec2> outline, Vec2 p) => Polyline.Closest([.. outline, outline[0]], p).Distance;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Lo_de_dentro_va_con_la_pieza(bool rotated, bool flipped)
    {
        Place(rotated, flipped);
        var sheet = Sheet();
        var cut = MarkerGeometry.PlacedShape(doc, doc.Marker, doc.Marker.Placements[0]);
        Assert.Contains(sheet.Paths, p => p.Kind == PlotKind.Cut && p.Points.Zip(cut).All(z => z.First.NearlyEquals(z.Second, 1e-6)));
        var notches = sheet.Paths.Where(p => p.Kind == PlotKind.Notch).ToArray();
        Assert.Equal(2, notches.Length);
        // Cada piquete toca el corte por fuera y entra en la pieza.
        Assert.All(notches, n => Assert.True(n.Points.Min(v => ToOutline(cut, v)) < 0.05));
        // El taladro y la línea de dentro, a la misma distancia del corte que en el patrón (10 de margen).
        var drill = sheet.Paths.Where(p => p.Kind == PlotKind.Drill).SelectMany(p => p.Points).ToArray();
        var center = new Vec2(drill.Average(v => v.X), drill.Average(v => v.Y));
        Assert.Equal(90, ToOutline(cut, center), 2);
        var line = Assert.Single(sheet.Paths, p => p.Kind == PlotKind.Internal && p.Points.Count == 2 && Math.Abs((p.Points[1] - p.Points[0]).Length - 200) < 1e-6);
        Assert.All(line.Points, v => Assert.Equal(60, ToOutline(cut, v), 2));
        Assert.Contains(sheet.Paths, p => p.Kind == PlotKind.Grain);
    }

    [Fact]
    public void Se_puede_quitar_lo_que_no_se_quiera()
    {
        var kinds = Sheet(MarkerPlot.Default with { Notches = false, Drills = false, Internals = false, Grain = false, Frame = PlotFrame.None }).Paths.Select(p => p.Kind).Distinct();
        Assert.Equal([PlotKind.Cut], kinds);
        Assert.Contains(PlotKind.Sew, Sheet(MarkerPlot.Default with { Sew = true }).Paths.Select(p => p.Kind));
        var bottom = Sheet(MarkerPlot.Default with { Frame = PlotFrame.Bottom }).Paths.Single(p => p.Kind == PlotKind.Frame);
        Assert.All(bottom.Points, v => Assert.Equal(0, v.Y, 6));
    }

    [Fact]
    public void Al_pie_van_los_datos_para_el_cortador()
    {
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Reference = "313", Description = "Blusa" }));
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Number = "2041", Quantities = new Dictionary<string, int> { ["40"] = 20 } }));
        stack.Execute(new SetMarkerCommand(doc.Marker with { Settings = doc.Marker.Options with { Code = "M-7" } }, "M"));
        var info = string.Join("|", Sheet().Texts.Where(t => t.At.Y < 0).Select(t => t.Text));
        foreach (var part in new[] { "M-7", "Orden 2041", "313", "Blusa", "Ancho 150 cm", "Largo ", "40 × 2", "42 × 1", "%", "23/12/2026" }) Assert.Contains(part, info);
        Assert.DoesNotContain(Sheet(MarkerPlot.Default with { Info = false }).Texts, t => t.At.Y < 0);
        // Los datos cuentan para el tamaño: si no, el plotter los corta.
        Assert.True(Sheet().Bounds.Min.Y < -10);
    }

    [Fact]
    public void Una_marcada_vacia_no_saca_nada()
    {
        stack.Execute(new SetMarkerCommand(doc.Marker with { Placements = [] }, "M"));
        Assert.Empty(Sheet().Paths);
    }

    // ── Plotter ─────────────────────────────────────────────────────────

    [Fact]
    public void Plt_centra_el_texto_lo_gira_y_no_deja_nada_en_negativo()
    {
        var sheet = new PlotSheet([new PlotPath(PlotKind.Cut, [Vec2.Zero, new Vec2(200, 0), new Vec2(200, 100)], true)],
            [new PlotText(new Vec2(100, 50), "ABCD", 10), new PlotText(new Vec2(50, -20), "XY", 10, 90)]);
        var plt = Hpgl.Write(sheet);
        Assert.DoesNotContain("-", plt.Split("LB")[0].Replace("DI0,1", ""));
        var (a, b) = sheet.Texts[0].Box();
        Assert.Equal(100, (a.X + b.X) / 2, 6);
        // Empieza media palabra a la izquierda de su centro y media letra más abajo.
        var y0 = sheet.Bounds.Min.Y;
        Assert.Contains($"PU{Math.Round(a.X * 40)},{Math.Round((a.Y - y0) * 40)};", plt);
        Assert.Contains("DI0,1;", plt);
    }

    [Fact]
    public void Plt_la_costura_va_a_trazos_y_el_corte_seguido()
    {
        static int Strokes(PlotKind kind) => Hpgl.Write(new PlotSheet([new PlotPath(kind, [Vec2.Zero, new Vec2(200, 0)], false)], [])).Split("PU").Length - 2;
        Assert.Equal(1, Strokes(PlotKind.Cut));
        Assert.True(Strokes(PlotKind.Sew) > 10);
    }
}
