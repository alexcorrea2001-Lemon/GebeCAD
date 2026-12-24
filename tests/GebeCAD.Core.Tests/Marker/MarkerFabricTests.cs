using System.Text.Json.Nodes;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.42: una marcada por tejido. Antes solo había una y al hacer la del forro se perdía la de la tela principal.</summary>
public class MarkerFabricTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front;
    private readonly int lining;

    public MarkerFabricTests()
    {
        stack = new UndoStack(doc);
        front = Piece(Vec2.Zero, 100, 100, "Delantero");
        lining = Piece(new Vec2(300, 0), 50, 20, "Forro delantero");
    }

    private int Piece(Vec2 at, double w, double h, string name)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, name, seamMm: 0);
        stack.Execute(c);
        return c.CreatedId;
    }

    private void Model(params string[] fabrics) => stack.Execute(new SetModelCommand(new GarmentModel("R", "", [.. fabrics.Select((f, i) => new Fabric(f, 1500 - 100 * i, 10))],
        new Dictionary<int, PieceCut> { [front] = new(fabrics[0], 2, false, null), [lining] = new(fabrics[^1], 1, false, null) }, [])));

    /// <summary>Coloca en fila todas las piezas de la marcada que se ve.</summary>
    private void PlaceAll(string? fabric = null)
    {
        if (fabric is not null) doc.ShowMarker(fabric);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
    }

    [Fact]
    public void Cada_tejido_del_modelo_tiene_la_suya_con_sus_piezas()
    {
        Assert.Equal(["Principal"], doc.MarkerFabrics);
        Assert.Equal(2, MarkerGeometry.RequiredInstances(doc, doc.Marker).Count);
        Model("Algodón", "Forro");
        Assert.Equal(["Algodón", "Forro"], doc.MarkerFabrics);
        Assert.Equal(("Algodón", 1500.0), (doc.Marker.Fabric, doc.Marker.FabricWidthMm));
        Assert.All(MarkerGeometry.RequiredInstances(doc, doc.Marker), i => Assert.Equal(front, i.PieceId));
        Assert.Equal(2, MarkerGeometry.RequiredInstances(doc, doc.Marker).Count); // cortar 2
        doc.ShowMarker("Forro");
        Assert.Equal(("Forro", 1400.0), (doc.Marker.Fabric, doc.Marker.FabricWidthMm));
        Assert.Equal([new MarkerInstance(lining, 2, 0)], MarkerGeometry.RequiredInstances(doc, doc.Marker));
    }

    [Fact]
    public void Hacer_una_no_toca_la_otra_y_deshacer_vuelve_a_la_suya()
    {
        Model("Algodón", "Forro");
        PlaceAll();
        PlaceAll("Forro");
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
        Assert.Single(doc.MarkerOf("Forro").Placements);
        doc.ShowMarker("Algodón");
        stack.Undo(); // lo último fue en el forro: se ve el forro, ya vacío
        Assert.Equal("Forro", doc.Marker.Fabric);
        Assert.Empty(doc.Marker.Placements);
        stack.Undo();
        Assert.Empty(doc.MarkerOf("Algodón").Placements);
        stack.Redo();
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
    }

    /// <summary>La marcada nueva empieza con las prendas de la orden o, sin orden, con las de la que ya está hecha.</summary>
    [Fact]
    public void Empieza_con_las_mismas_prendas()
    {
        Model("Algodón", "Forro");
        stack.Execute(new SetMarkerCommand(doc.Marker with { SizeQuantities = [0, 2, 3, 0, 0] }, "M"));
        Assert.Equal([0, 2, 3, 0, 0], doc.MarkerOf("Forro").SizeQuantities);
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Fabric = "Forro", WidthMm = 900, GapMm = 4, Quantities = new Dictionary<string, int> { ["42"] = 7 } }));
        Assert.Equal([0, 0, 0, 7, 0], doc.MarkerOf("Forro").SizeQuantities);
        Assert.Equal((900.0, 4.0), (doc.MarkerOf("Forro").FabricWidthMm, doc.MarkerOf("Forro").Options.GapMm));
        Assert.Equal([0, 2, 3, 0, 0], doc.MarkerOf("Algodón").SizeQuantities);
    }

    [Fact]
    public void Una_pieza_nueva_va_a_la_marcada_de_su_tejido()
    {
        Model("Algodón", "Forro");
        PlaceAll();
        PlaceAll("Forro");
        var pocket = Piece(new Vec2(600, 0), 30, 30, "Bolsillo");
        Assert.DoesNotContain(MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Forro")), i => i.PieceId == pocket);
        Assert.Contains(MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Algodón")), i => i.PieceId == pocket); // sin tejido: el primero
    }

    [Fact]
    public void Al_cambiar_el_nombre_del_tejido_la_marcada_va_detras()
    {
        PlaceAll(); // sin modelo: «Principal»
        Model("Algodón", "Forro");
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
        Assert.Equal(["Algodón", "Forro"], doc.MarkerFabrics);
        Model("Lino", "Forro");
        Assert.Equal(2, doc.MarkerOf("Lino").Placements.Count);
        stack.Undo();
        Assert.Equal(["Algodón", "Forro"], doc.MarkerFabrics);
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
    }

    /// <summary>Si se quita un tejido que tenía la marcada hecha, sigue ahí para no perder el trabajo.</summary>
    [Fact]
    public void Quitar_un_tejido_no_borra_su_marcada()
    {
        Model("Algodón", "Forro");
        PlaceAll("Forro");
        Model("Algodón");
        Assert.Equal(["Algodón", "Forro"], doc.MarkerFabrics);
        doc.ShowMarker("Forro");
        stack.Execute(new SetMarkerCommand(doc.Marker with { Placements = [] }, "Vaciar"));
        Assert.Equal(["Algodón"], doc.MarkerFabrics);
        Assert.Equal("Algodón", doc.Marker.Fabric);
    }

    [Fact]
    public void Se_guardan_todas_y_la_que_se_estaba_viendo()
    {
        Model("Algodón", "Forro");
        PlaceAll();
        PlaceAll("Forro");
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal("Forro", back.Marker.Fabric);
        Assert.Equal(doc.MarkerOf("Algodón"), back.MarkerOf("Algodón"));
        Assert.Equal(doc.MarkerOf("Forro"), back.MarkerOf("Forro"));
        Assert.True(GbcSerializer.FormatVersion >= 23);
    }

    /// <summary>Los proyectos de antes tenían una sola marcada, sin decir de qué tejido: se sabe por sus piezas, y se queda como estaba.</summary>
    [Fact]
    public void Un_proyecto_de_antes_conserva_su_marcada()
    {
        Model("Algodón", "Forro");
        doc.ShowMarker("Forro");
        stack.Execute(new SetMarkerCommand(doc.Marker with { PieceCopies = new Dictionary<int, int> { [front] = 0 } }, "M"));
        PlaceAll();
        var old = Old(doc);
        Assert.Equal("Forro", old.Marker.Fabric);
        Assert.Single(old.Marker.Placements);
        Assert.Empty(MarkerGeometry.Unplaced(old, old.Marker));

        // Una con piezas de los dos tejidos mezcladas: va con el primero y no pierde ninguna.
        stack.Execute(new SetMarkerCommand(doc.MarkerOf("Algodón") with { PieceCopies = new Dictionary<int, int> { [front] = 1, [lining] = 1 } }, "M"));
        PlaceAll();
        old = Old(doc);
        Assert.Equal("Algodón", old.Marker.Fabric);
        Assert.Equal(2, old.Marker.Placements.Count);
        Assert.Empty(MarkerGeometry.Unplaced(old, old.Marker));

        // Nada colocado y nada pedido por pieza: en los archivos de antes eso era «una de cada».
        static PatternDocument Old(PatternDocument d)
        {
            var root = JsonNode.Parse(GbcSerializer.Serialize(d))!.AsObject();
            var shown = root["markers"]!.AsArray().Single(m => (string)m!["fabric"]! == d.Marker.Fabric)!.DeepClone().AsObject();
            shown.Remove("fabric");
            root["marker"] = shown;
            root.Remove("markers");
            root.Remove("markerShown");
            root["formatVersion"] = 22;
            return GbcSerializer.Deserialize(root.ToJsonString());
        }
    }

    [Fact]
    public void El_costo_usa_la_marcada_de_cada_tejido()
    {
        Model("Algodón", "Forro");
        PlaceAll();
        var sheet = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        Assert.Equal([CostSource.Marker, CostSource.Assumed], sheet.Fabrics.Select(f => f.Source));
        PlaceAll("Forro");
        sheet = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        Assert.All(sheet.Fabrics, f => Assert.Equal(CostSource.Marker, f.Source));
        Assert.Equal(50, sheet.Fabrics[1].LengthMm, 6);
        // Si no lleva las piezas del modelo, no vale y lo dice.
        stack.Execute(new SetMarkerCommand(doc.Marker with { PieceCopies = new Dictionary<int, int> { [lining] = 3 } }, "M"));
        sheet = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        Assert.Contains("modelo", sheet.Fabrics[1].Note);
    }

    [Fact]
    public void La_orden_pasa_a_la_marcada_de_su_tejido()
    {
        Model("Algodón", "Forro");
        PlaceAll();
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Fabric = "Forro", WidthMm = 900, Quantities = new Dictionary<string, int> { ["40"] = 3 } }));
        stack.Execute(new SetGuestsCommand(OrderPlan.Applied(doc, OrderPlan.All(doc, doc.Order!)), "Marcadas de la orden"));
        var lining = doc.MarkerOf("Forro");
        // Tres iguales: una marcada de una prenda, cortada tres veces.
        Assert.Equal((900.0, 3), (lining.FabricWidthMm, lining.Repeats * MarkerGeometry.RequiredInstances(doc, lining).Count));
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
    }

    [Fact]
    public void El_pie_y_el_codigo_dicen_el_tejido()
    {
        Model("Algodón", "Forro");
        PlaceAll("Forro");
        var sheet = GebeCAD.Core.Output.MarkerPlotting.Build(doc, doc.Marker, GebeCAD.Core.Output.MarkerPlot.Default, new DateTime(2026, 12, 23));
        Assert.Contains(sheet.Texts, t => t.Text.Contains("Forro ·") || t.Text.EndsWith("Forro", StringComparison.Ordinal));
        Assert.Contains("Forro", MarkerGeometry.SuggestCode(doc, doc.Marker, new DateTime(2026, 12, 23)));
    }
}
