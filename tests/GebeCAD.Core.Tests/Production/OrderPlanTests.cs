using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Production;

/// <summary>0.52: la orden con sus modelos, variantes y colores, y las marcadas que salen de repartirla.</summary>
public class OrderPlanTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front, longSleeve, shortSleeve, lining;

    public OrderPlanTests()
    {
        stack = new UndoStack(doc);
        (front, longSleeve, shortSleeve, lining) = (Piece("Delantero", 0, 600), Piece("Manga larga", 700, 500), Piece("Manga corta", 1400, 200), Piece("Forro", 1700, 400));
        stack.Execute(new SetModelCommand(new GarmentModel("Blusa", "", [new Fabric("Principal", 1500, 10), new Fabric("Forro", 1400, 4)], new Dictionary<int, PieceCut>
        {
            [front] = new("Principal", 2, true, null), [longSleeve] = new("Principal", 2, true, null), [shortSleeve] = new("Principal", 2, true, null), [lining] = new("Forro", 1, false, null),
        }, [])));
    }

    private int Piece(string name, double x, double w)
    {
        var rect = Construct.Rectangle(new Vec2(x, 0), w, 300);
        stack.Execute(rect);
        var made = new CreatePieceCommand(rect.CreatedLineIds, name, seamMm: 0);
        stack.Execute(made);
        return made.CreatedId;
    }

    private void Variants() => stack.Execute(new SetModelCommand(doc.Model with
    {
        Variants = [new GarmentVariant(0, "Larga", new Dictionary<int, PieceCut?> { [shortSleeve] = null }), new GarmentVariant(1, "Corta", new Dictionary<int, PieceCut?> { [longSleeve] = null, [lining] = null })],
    }));

    private static readonly int Short = MarkerBook.LineOfVariant(1);

    private static Dictionary<string, int> Q(params (string Size, int Many)[] q) => q.ToDictionary(x => x.Size, x => x.Many);

    private ProductionOrder Order(params (string Size, int Many)[] q) => ProductionOrder.CreateDefault(doc) with { Number = "OP-1", Quantities = Q(q), MaxPlies = 40, MaxGarments = 6 };

    private void Do(ProductionOrder order)
    {
        stack.Execute(new SetOrderCommand(order));
        stack.Execute(new SetGuestsCommand(OrderPlan.Applied(doc, OrderPlan.All(doc, doc.Order!)), "Marcadas de la orden"));
    }

    [Fact]
    public void La_orden_lleva_prendas_de_cada_variante_y_color()
    {
        Variants();
        var order = Order(("38", 10), ("40", 20)) with { Colors = ["Azul", "Rojo"] };
        order = order.WithRow(0, 1, Q(("40", 5))).WithRow(Short, 0, Q(("38", 4))).WithRow(Short, 1, Q(("38", 6), ("44", 1)));
        stack.Execute(new SetOrderCommand(order));
        order = doc.Order!;
        Assert.Equal((10, 25, 20, 5), (order.QuantityOf("38"), order.QuantityOf("40"), order.QuantityOf(0, 0, "40"), order.QuantityOf(0, 1, "40")));
        Assert.Equal((10, 1), (order.QuantityOf(Short, "38"), order.QuantityOf(Short, "44")));
        Assert.Equal(46, order.TotalGarments(doc));
        Assert.Equal(order, GbcSerializer.Deserialize(GbcSerializer.Serialize(doc)).Order);
        // Una fila vacía no se guarda, y cambiar la primera es cambiar las de siempre.
        Assert.Equal(2, order.WithRow(Short, 0, Q()).Rows.Count);
        Assert.Equal(7, order.WithRow(0, 0, Q(("36", 7))).Quantities["36"]);
    }

    [Fact]
    public void Se_ponen_y_se_quitan_colores_sin_perder_las_prendas_de_los_demas()
    {
        Variants();
        var order = Order(("38", 10)).WithRow(Short, 0, Q(("40", 3))).WithColor("Azul");
        Assert.Equal((10, 3), (order.QuantityOf(0, 0, "38"), order.QuantityOf(Short, 0, "40")));
        order = order.WithColor("Rojo").WithColor("Verde").WithRow(0, 1, Q(("38", 7))).WithRow(Short, 2, Q(("40", 1)));
        var less = order.WithoutColor(0);
        Assert.Equal(["Rojo", "Verde"], less.Colors);
        Assert.Equal((7, 0, 1), (less.Quantities["38"], less.QuantityOf(Short, 0, "40"), less.QuantityOf(Short, 1, "40")));
        less = order.WithoutColor(1);
        Assert.Equal((10, 1, 0), (less.QuantityOf("38"), less.QuantityOf(Short, 1, "40"), less.QuantityOf(0, 1, "38")));
        // El último color se quita, pero no sus prendas.
        var none = order.WithoutColor(2).WithoutColor(1).WithoutColor(0);
        Assert.Equal((0, 10, 3), (none.Colors.Count, none.QuantityOf("38"), none.QuantityOf(Short, "40")));
        Assert.Null(none.Validate(doc));
    }

    [Fact]
    public void Si_se_va_una_variante_un_color_o_un_modelo_se_van_sus_prendas()
    {
        Variants();
        var other = doc.CloneApart();
        stack.Execute(new SetGuestsCommand(MarkerModels.With(doc, other, "Otra", "", [0, 0, 1, 0, 0]), "Añadir"));
        stack.Execute(new SetOrderCommand((Order(("38", 10)) with { Colors = ["Azul", "Rojo"] }).WithRow(Short, 1, Q(("38", 6))).WithRow(1, 0, Q(("40", 3)))));
        Assert.Equal(19, doc.Order!.TotalGarments(doc));
        stack.Execute(new SetGuestsCommand(MarkerModels.Without(doc, 1), "Quitar"));
        Assert.Equal(16, doc.Order!.TotalGarments(doc));
        // Otro que se añada con el mismo número no hereda nada.
        stack.Execute(new SetGuestsCommand(MarkerModels.With(doc, other, "Nueva", "", [0, 0, 1, 0, 0]), "Añadir"));
        Assert.Equal(0, doc.Order!.QuantityOf(1, "40"));
        stack.Undo();
        stack.Undo();
        Assert.Equal(19, doc.Order!.TotalGarments(doc));
        stack.Execute(new SetModelCommand(doc.Model with { Variants = [] }));
        Assert.Equal(13, doc.Order!.TotalGarments(doc));
        stack.Execute(new SetOrderCommand(doc.Order! with { Colors = ["Azul"] }));
        Assert.Equal(13, doc.Order!.TotalGarments(doc));
        stack.Undo();
        stack.Undo();
        Assert.Equal(19, doc.Order!.TotalGarments(doc));
    }

    [Fact]
    public void Con_otra_tabla_de_tallas_cada_prenda_sigue_en_la_suya()
    {
        Variants();
        stack.Execute(new SetOrderCommand(Order(("38", 10)).WithRow(Short, 0, Q(("40", 6)))));
        stack.Execute(new SetSizeTableCommand(["XS", "S", "M", "L", "XL"], 2));
        Assert.Equal((10, 6), (doc.Order!.QuantityOf("S"), doc.Order.QuantityOf(Short, "M")));
        // Si no queda ninguna talla de las que se pedían, el archivo se tiene que poder abrir igual.
        stack.Execute(new SetSizeTableCommand(["A", "B"], 0));
        stack.Execute(new SetSizeTableCommand(["A"], 0));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Order!.TotalGarments(doc), back.Order!.TotalGarments(back));
    }

    [Fact]
    public void Reparte_cada_tela_con_sus_limites()
    {
        var order = Order(("38", 40), ("40", 80), ("42", 40)) with { Fabrics = [new OrderFabric("Forro", 1400) { MaxPlies = 100, MaxGarments = 8 }] };
        stack.Execute(new SetOrderCommand(order));
        var plans = OrderPlan.All(doc, doc.Order!);
        Assert.Equal(["Principal", "Forro"], plans.Select(p => p.Fabric.Name));
        var main = Assert.Single(plans[0].Markers);
        Assert.Equal([1, 2, 1], main.Garments);
        Assert.Equal(40, main.Repeats);
        Assert.Equal((160, 0, 0), (plans[0].Garments, plans[0].Missing, plans[0].Extra));
        // Largo estimado: lo que ocupan las piezas, al 80 % de siempre.
        var area = 4 * 2 * (600 + 500 + 200) * 300;
        var (length, real) = OrderPlan.LengthOf(doc, plans[0], main);
        Assert.Equal((area / 1500.0 / 0.8, false), (Math.Round(length, 6), real));
        Assert.InRange(plans[1].Markers.Sum(m => m.Repeats * m.Garments.Sum()), 160, 160);
    }

    [Fact]
    public void Crea_las_marcadas_con_sus_prendas_y_sus_veces()
    {
        // Dos marcadas: la 44 no cuadra con las demás.
        Do(Order(("38", 40), ("40", 80), ("42", 40), ("44", 7)) with { MaxGarments = 4, MaxSpreadMm = 9000, WidthMm = 1450 });
        var made = doc.MarkersOf("Principal");
        Assert.Equal(2, made.Count);
        Assert.Equal([0, 1, 2, 1, 0], made[0].SizeQuantities);
        Assert.Equal(40, made[0].Times[""]);
        Assert.Equal((7, 1450.0, 40, 9000.0), (made[1].Times.Values.Sum() * made[1].SizeQuantities.Sum(), made[1].FabricWidthMm, made[1].Options.MaxPlies!.Value, made[1].Options.MaxSpreadMm!.Value));
        Assert.Equal(new MarkerKey("Principal", 1), doc.Marker.Key);
        Assert.All(OrderPlan.All(doc, doc.Order!), p => Assert.True(OrderPlan.IsDone(doc, p)));
        stack.Undo();
        Assert.Single(doc.MarkersOf("Principal"));
        Assert.False(doc.IsPlanned);
    }

    [Fact]
    public void Al_repartir_otra_vez_no_se_pierde_lo_colocado()
    {
        Do(Order(("38", 40), ("40", 80), ("42", 40), ("44", 7)) with { MaxGarments = 4 });
        var first = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, first, MarkerGeometry.Unplaced(doc, first)), "Bajar"));
        var placed = doc.MarkerOf("Principal").Placements;
        Assert.Equal(24, placed.Count);
        // Piden 9 de la 44: cambia la segunda, y la primera se queda como está.
        Do(doc.Order! with { Quantities = Q(("38", 40), ("40", 80), ("42", 40), ("44", 9)) });
        Assert.Contains(doc.MarkersOf("Principal"), m => m.Placements.SequenceEqual(placed) && m.Repeats == 40);
        // Y su largo ya es el de verdad.
        var plan = OrderPlan.All(doc, doc.Order!)[0];
        var (length, real) = OrderPlan.LengthOf(doc, plan, plan.Markers[0]);
        Assert.True(real);
        Assert.Equal(MarkerGeometry.Length(doc, doc.MarkerOf("Principal")), length, 6);
    }

    [Fact]
    public void Dice_lo_que_falta_y_lo_que_sobra_si_se_cambia_a_mano()
    {
        Do(Order(("38", 10), ("40", 20)) with { Colors = ["Azul"] });
        var plan = OrderPlan.Current(doc, doc.Order!, "Principal");
        Assert.Equal((0, 0), (plan.Missing, plan.Extra));
        var m = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(m with { SizeQuantities = [0, 2, 1, 0, 0] }, "Prendas"));
        plan = OrderPlan.Current(doc, doc.Order!, "Principal");
        Assert.Equal((10, 10), (plan.Missing, plan.Extra));
        Assert.Contains(MarkerGeometry.Stats(doc, doc.Marker).Warnings, w => w.Contains("faltan 10", StringComparison.Ordinal) && w.Contains("40", StringComparison.Ordinal));
        Assert.False(OrderPlan.IsDone(doc, OrderPlan.All(doc, doc.Order!)[0]));
    }

    [Fact]
    public void Lo_cambiado_a_mano_aguanta_aunque_cambie_la_orden()
    {
        var order = Order(("38", 10), ("40", 20)) with { Colors = ["Azul"] };
        var plan = OrderPlan.All(doc, order)[0];
        // A mano: 1 de la 38 y 3 de la 40, diez veces.
        plan = plan with { Markers = [new PlannedMarker([1, 3], [10])] };
        Assert.Equal((0, 10), (plan.Missing, plan.Extra));
        var now = OrderPlan.Again(doc, (order with { Quantities = Q(("36", 5), ("40", 30)), Colors = ["Azul", "Rojo"] }).WithRow(0, 1, Q(("36", 1))), plan);
        Assert.Equal([new PlanItem(0, 0), new PlanItem(0, 2), new PlanItem(0, 1)], now.Items); // la 38 ya no se pide, pero la marcada la lleva
        Assert.Equal([0, 3, 1], now.Markers[0].Garments);
        Assert.Equal([10, 0], now.Markers[0].Times);
        Assert.Equal((6, 10), (now.Missing, now.Extra));
    }

    [Fact]
    public void El_pie_de_cada_marcada_dice_cual_es_y_sus_capas()
    {
        Do((Order(("38", 10), ("40", 20), ("44", 3)) with { Colors = ["Azul", "Rojo"], MaxGarments = 3 }).WithRow(0, 1, Q(("38", 5), ("40", 10))));
        Assert.Equal(2, doc.MarkersOf("Principal").Count);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        var sheet = GebeCAD.Core.Output.MarkerPlotting.Build(doc, doc.Marker, GebeCAD.Core.Output.MarkerPlot.Default, new DateTime(2026, 12, 24));
        var foot = string.Join(" ", sheet.Texts.Select(t => t.Text));
        Assert.Contains("Principal, marcada 1 de 2", foot);
        Assert.Contains("15 capas (Azul 10, Rojo 5)", foot);
        Assert.Contains("Principal 1", MarkerGeometry.SuggestCode(doc, doc.Marker, new DateTime(2026, 12, 24)));
    }

    [Fact]
    public void Los_colores_van_en_la_misma_marcada_y_al_forro_le_da_igual()
    {
        var order = (Order(("38", 10), ("40", 20)) with { Colors = ["Azul", "Rojo"], Fabrics = [new OrderFabric("Forro", 1400) { AnyColor = true, MaxGarments = 6 }] }).WithRow(0, 1, Q(("38", 5), ("40", 10)));
        Do(order);
        var main = Assert.Single(doc.MarkersOf("Principal"));
        Assert.Equal((10, 5), (main.Times["Azul"], main.Times["Rojo"]));
        var other = Assert.Single(doc.MarkersOf("Forro"));
        Assert.Equal(15, other.Times[""] * other.SizeQuantities[1]);
        var stats = MarkerGeometry.Stats(doc, main);
        Assert.Equal((15, 3), (stats.Plies, stats.Garments));
    }

    [Fact]
    public void Cada_variante_va_solo_en_las_telas_que_lleva()
    {
        Variants();
        Do((Order(("38", 10)) with { MaxGarments = 6 }).WithRow(Short, 0, Q(("38", 10))));
        var main = Assert.Single(doc.MarkersOf("Principal"));
        Assert.Equal((1, 1), (main.QuantityOf(0, 1), main.QuantityOf(Short, 1)));
        // La corta no lleva forro: en esa marcada, solo la larga.
        var other = Assert.Single(doc.MarkersOf("Forro"));
        Assert.Equal((1, 0), (other.QuantityOf(0, 1), other.QuantityOf(Short, 1)));
        Assert.Single(OrderPlan.Current(doc, doc.Order!, "Forro").Items);
    }

    [Fact]
    public void Sin_repartir_un_pedido_grande_la_marcada_empieza_en_pequeno()
    {
        Variants();
        stack.Execute(new SetOrderCommand(Order(("38", 40), ("40", 80)).WithRow(Short, 0, Q(("42", 40)))));
        Assert.Equal([0, 1, 2, 0, 0], doc.MarkerOf("Principal").SizeQuantities);
        Assert.Equal([0, 0, 0, 1, 0], doc.MarkerOf("Principal").Quantities(Short));
        stack.Execute(new SetOrderCommand(Order(("38", 41), ("40", 80))));
        Assert.Equal([0, 1, 1, 0, 0], doc.MarkerOf("Principal").SizeQuantities);
        stack.Execute(new SetOrderCommand(Order(("38", 3), ("40", 5))));
        Assert.Equal([0, 3, 5, 0, 0], doc.MarkerOf("Principal").SizeQuantities);
    }

    [Fact]
    public void Lo_que_encoge_la_tela_cuenta_en_lo_que_se_gasta()
    {
        var order = Order(("40", 10));
        var plan = OrderPlan.All(doc, order)[0];
        var before = OrderPlan.LengthOf(doc, plan, plan.Markers[0]).Mm;
        var cost = Costing.Of(doc, doc.Model.Fabrics, null).Fabrics[0].LengthMm;
        stack.Execute(new SetMarkerCommand(doc.MarkerOf("Principal") with { Settings = MarkerSettings.Default with { ShrinkLengthPct = 20, ShrinkWidthPct = 10 } }, "Tela"));
        Assert.Equal(before / 0.8 / 0.9, OrderPlan.LengthOf(doc, plan, plan.Markers[0]).Mm, 6);
        Assert.Equal(cost / 0.8 / 0.9, Costing.Of(doc, doc.Model.Fabrics, null).Fabrics[0].LengthMm, 6);
        Assert.Equal(20, Costing.Of(doc, doc.Model.Fabrics, null).Fabrics[0].WastePct, 6);
    }

    [Fact]
    public void Una_orden_nueva_empieza_con_las_prendas_de_la_marcada()
    {
        Assert.Equal((1, 6), (ProductionOrder.StartFor(doc).QuantityOf("40"), ProductionOrder.StartFor(doc).MaxGarments));
        Variants();
        stack.Execute(new SetGuestsCommand(MarkerModels.With(doc, doc.CloneApart(), "Otra", "", [0, 0, 0, 2, 0]), "Añadir"));
        stack.Execute(new SetMarkerCommand(doc.Marker with { SizeQuantities = [0, 1, 3, 0, 0] }, "Prendas"));
        var order = ProductionOrder.StartFor(doc);
        // Si no, al hacer las marcadas se perderían las del otro modelo.
        Assert.Equal((1, 3, 2, 0), (order.QuantityOf("38"), order.QuantityOf("40"), order.QuantityOf(1, "42"), order.QuantityOf(Short, "40")));
        Assert.Null(order.Validate(doc));
    }

    [Fact]
    public void Enfrentada_cada_vez_son_dos_hojas()
    {
        var m = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(m with { Settings = MarkerSettings.Default with { Spread = FabricSpread.FaceToFace } }, "Tela"));
        var plan = OrderPlan.All(doc, Order(("40", 80)) with { MaxGarments = 1 })[0];
        // Con 40 hojas como mucho se corta 20 veces de cada tendido: 80 prendas, cuatro tendidos.
        Assert.Equal((80, 4, 160), (plan.Markers[0].Repeats, OrderPlan.LaysOf(doc, plan, plan.Markers[0]), OrderPlan.PliesOf(doc, plan, plan.Markers[0])));
    }

    [Fact]
    public void El_costo_sale_de_todas_las_marcadas_de_la_orden()
    {
        Do(Order(("38", 40), ("40", 80), ("42", 40), ("44", 7)) with { MaxGarments = 4 });
        foreach (var key in doc.MarkerKeys)
        {
            var m = doc.MarkerOf(key);
            stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "Bajar"));
        }
        var sheet = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        Assert.Equal((167, CostSource.Marker), (sheet.Garments, sheet.Fabrics[0].Source));
        Assert.Equal(doc.MarkersOf("Principal").Sum(m => MarkerGeometry.Length(doc, m) * m.Repeats), sheet.Fabrics[0].LengthMm, 3);
        Assert.Equal(doc.MarkersOf("Principal").Sum(m => m.Repeats), sheet.Fabrics[0].Plies);
        Assert.Contains("2 marcadas", sheet.Fabrics[0].Note);
        // Si una se queda corta, se estima y se dice.
        var one = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(one with { SizeQuantities = [0, 1, 1, 1, 0] }, "Menos"));
        sheet = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        Assert.NotEqual(CostSource.Marker, sheet.Fabrics[0].Source);
    }

    [Fact]
    public void La_hoja_de_la_orden_lleva_el_reparto()
    {
        Variants();
        Do((Order(("38", 10), ("40", 20)) with { Colors = ["Azul", "Rojo"] }).WithRow(Short, 1, Q(("38", 6))));
        var html = OrderSheet.Html(doc, doc.Order!, new DateTime(2026, 12, 24));
        foreach (var text in new[] { "Orden OP-1", "Blusa, Larga", "Blusa, Corta", "Azul", "Rojo", "Marcadas de Principal", "capas", "Manga corta" }) Assert.Contains(text, html);
    }

    [Fact]
    public void Lo_que_no_vale_se_dice()
    {
        void Bad(string why, ProductionOrder order) => Assert.Contains(why, Assert.Throws<ArgumentException>(() => stack.Execute(new SetOrderCommand(order))).Message);
        Bad("dos colores", Order(("40", 1)) with { Colors = ["Azul", "azul"] });
        Bad("color necesita un nombre", Order(("40", 1)) with { Colors = ["Azul", " "] });
        Bad("al menos una talla", Order());
        Bad("prendas de cada marcada", Order(("40", 1)) with { MaxGarments = 0 });
        Bad("de más", Order(("40", 1)) with { ExtraPct = 90 });
        Bad("Forro", Order(("40", 1)) with { Fabrics = [new OrderFabric("Forro", 0)] });
    }
}
