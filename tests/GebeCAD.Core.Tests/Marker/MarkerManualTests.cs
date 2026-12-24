using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.21 Marcada manual: hilo a lo largo, separaciones, orillos, giros permitidos, datos, código y pares.</summary>
public class MarkerManualTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int tall; // 100 de ancho × 300 de alto, hilo vertical

    public MarkerManualTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 100, 300);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, "Delantero", seamMm: 0);
        stack.Execute(c);
        tall = c.CreatedId;
        stack.Execute(new SetGrainCommand(tall, new Vec2(50, 60), new Vec2(50, 240))); // hilo vertical (0.27: ya no es el de por defecto)
    }

    private static MarkerInstance I(int piece, int copy = 0) => new(piece, 2, copy);

    private Markers.Marker M(MarkerSettings settings, params Placement[] placements) =>
        doc.Marker with { FabricWidthMm = 500, Placements = placements, Settings = settings };

    private static readonly MarkerSettings Plain = MarkerSettings.Default;

    [Fact]
    public void La_pieza_entra_con_el_hilo_a_lo_largo_de_la_tela()
    {
        var shape = MarkerGeometry.InstanceShape(doc, doc.Marker, I(tall));
        Assert.Equal(300, shape.Max(v => v.X), 6); // el largo de la pieza va a lo largo
        Assert.Equal(100, shape.Max(v => v.Y), 6);
        Assert.Equal(0, MarkerGeometry.GrainAngle(doc, new Placement(I(tall), Vec2.Zero, false, false)), 6);
        Assert.Equal(180, Math.Abs(MarkerGeometry.GrainAngle(doc, new Placement(I(tall), Vec2.Zero, true, false))), 6);
        Assert.Equal(0, MarkerGeometry.GrainAngle(doc, new Placement(I(tall), Vec2.Zero, false, true)), 6); // voltear no cambia el sentido
    }

    [Fact]
    public void Resguardo_al_orillo_y_separacion_entre_piezas()
    {
        var settings = Plain with { SelvedgeMm = 10, GapMm = 5 };
        var near = M(settings, new Placement(I(tall), new Vec2(0, 5), false, false));
        Assert.Contains("orillo", MarkerGeometry.Issues(doc, near)[0]);

        var two = M(settings, new Placement(I(tall), new Vec2(0, 20), false, false), new Placement(I(tall, 1), new Vec2(0, 123), false, false));
        var issues = MarkerGeometry.Issues(doc, two);
        Assert.Contains("cerca", issues[1]);
        var ok = M(settings, new Placement(I(tall), new Vec2(0, 20), false, false), new Placement(I(tall, 1), new Vec2(0, 125), false, false));
        Assert.Empty(MarkerGeometry.Issues(doc, ok));

        // Tubular: los bordes son dobleces, no orillos (sin resguardo).
        var tube = M(settings with { Spread = FabricSpread.Tubular }, new Placement(I(tall), new Vec2(0, 0), false, false));
        Assert.Empty(MarkerGeometry.Issues(doc, tube));
    }

    [Fact]
    public void Arrimar_deja_la_separacion()
    {
        var settings = Plain with { GapMm = 8 };
        var m = M(settings, new Placement(I(tall), new Vec2(0, 0), false, false));
        var bumped = MarkerGeometry.BumpLeft(doc, m, new Placement(I(tall, 1), new Vec2(900, 50), false, false));
        Assert.Equal(308, bumped.Offset.X, 1);
    }

    [Fact]
    public void Giro_y_volteo_solo_si_la_tela_lo_permite()
    {
        var oneWay = Plain with { Rotate180Allowed = false, FlipAllowed = false };
        var m = M(oneWay, new Placement(I(tall), new Vec2(0, 0), true, false), new Placement(I(tall, 1), new Vec2(0, 200), false, true));
        var issues = MarkerGeometry.Issues(doc, m);
        Assert.Contains("sentido", issues[0]);
        Assert.Contains("voltear", issues[1]);
        Assert.Empty(MarkerGeometry.Issues(doc, m with { Settings = Plain }));
    }

    [Fact]
    public void Datos_de_la_marcada_y_limites_de_tendido()
    {
        var sizes = doc.Sizes.Count;
        var quantities = Enumerable.Range(0, sizes).Select(k => k == 2 ? 2 : 0).ToArray();
        var m = doc.Marker with
        {
            FabricWidthMm = 500,
            SizeQuantities = quantities,
            Placements = [new Placement(I(tall), new Vec2(0, 0), false, false), new Placement(I(tall, 1), new Vec2(0, 200), false, false)],
            Settings = Plain with { MaxPlies = 10, MaxSpreadMm = 200 },
        };
        stack.Execute(new SetMarkerCommand(m, "Marcada"));
        var order = ProductionOrder.CreateDefault(doc) with { Quantities = new Dictionary<string, int> { [doc.Sizes.Names[2]] = 50 } };
        stack.Execute(new SetOrderCommand(order));
        var s = MarkerGeometry.Stats(doc, doc.Marker);
        Assert.Equal(300, s.LengthMm, 6);
        Assert.Equal(2, s.Garments);
        Assert.Equal(150, s.PerGarmentMm, 6);
        Assert.Equal(25, s.Plies);
        Assert.Equal(7500, s.TotalFabricMm!.Value, 6);
        Assert.Contains(s.Warnings, w => w.Contains("capas"));
        Assert.Contains(s.Warnings, w => w.Contains("largo"));
    }

    [Fact]
    public void Codigo_sugerido_con_modelo_tejido_ancho_y_tallas()
    {
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Reference = "CH-12", Fabrics = [new Fabric("Principal", 1500)] }));
        var m = doc.Marker with { FabricWidthMm = 1500, SizeQuantities = Enumerable.Range(0, doc.Sizes.Count).Select(k => k == 1 ? 3 : k == 2 ? 5 : 0).ToArray() };
        var code = MarkerGeometry.SuggestCode(doc, m, new DateTime(2026, 12, 17));
        Assert.Equal($"CH-12 150 {doc.Sizes.Names[1]}x3 {doc.Sizes.Names[2]}x5 261217", code);
    }

    [Fact]
    public void En_pares_la_segunda_sale_volteada()
    {
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Fabrics = [new Fabric("Principal", 1500)], Cuts = new Dictionary<int, PieceCut> { [tall] = new("Principal", 2, true, null) } }));
        Assert.False(MarkerGeometry.StartsFlipped(doc, doc.Marker, I(tall, 0)));
        Assert.True(MarkerGeometry.StartsFlipped(doc, doc.Marker, I(tall, 1)));
        Assert.False(MarkerGeometry.StartsFlipped(doc, doc.Marker with { Settings = Plain with { FlipAllowed = false } }, I(tall, 1)));
    }

    [Fact]
    public void Ajustes_de_la_marcada_se_guardan_y_la_orden_los_pasa()
    {
        var settings = new MarkerSettings("M-1", 5, 10, FabricSpread.Tubular, false, false, "Punto fino", 40, 6000);
        stack.Execute(new SetMarkerCommand(doc.Marker with { Settings = settings }, "Ajustes"));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(settings, back.Marker.Options);

        var order = ProductionOrder.CreateDefault(doc) with { GapMm = 7, MaxPlies = 30, MaxSpreadMm = 5000, Direction = FabricDirection.BothWays };
        var marker = OrderPlan.Applied(doc, OrderPlan.All(doc, order)).All[0];
        Assert.Equal(5, marker.Options.GapMm); // lo que deja la tela se pone en «Tela y permisos»
        Assert.Equal(30, marker.Options.MaxPlies);
        Assert.Equal(5000, marker.Options.MaxSpreadMm);
        Assert.False(marker.Options.Rotate180Allowed);
        Assert.Equal("M-1", marker.Options.Code); // lo demás de la marcada se queda
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 600)]
    public void Ajustes_fuera_de_rango_no_valen(double gap, double selvedge) =>
        Assert.NotNull((doc.Marker with { Settings = Plain with { GapMm = gap, SelvedgeMm = selvedge } }).Validate());
}
