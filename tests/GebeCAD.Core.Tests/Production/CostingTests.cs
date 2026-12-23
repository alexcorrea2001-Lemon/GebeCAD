using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Production;

/// <summary>0.40: tela que gasta el modelo, por tejido, y lo que cuesta. Con la marcada hecha, con su dato; si no, estimada con el aprovechamiento.</summary>
public class CostingTests
{
    // Tallas 36 38 40 42 44, base 40. Con 1 cm de margen, el delantero corta 120 × 120 mm (14 400 mm²) y el forro 70 × 40 (2 800 mm²).
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front;
    private readonly int lining;

    public CostingTests()
    {
        stack = new UndoStack(doc);
        front = Piece(Vec2.Zero, 100, 100, "Delantero");
        lining = Piece(new Vec2(300, 0), 50, 20, "Forro delantero");
        stack.Execute(new SetModelCommand(new GarmentModel("REF-01", "Chaqueta", [new Fabric("Principal", 1500, 10), new Fabric("Forro", 1400, 4)],
            new Dictionary<int, PieceCut> { [front] = new("Principal", 2, true, null), [lining] = new("Forro", 1, false, null) }, [])));
    }

    private int Piece(Vec2 at, double w, double h, string name)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, name, seamMm: 10);
        stack.Execute(c);
        return c.CreatedId;
    }

    private void Order(params (string Size, int Qty)[] q) => stack.Execute(new SetOrderCommand(
        new("OP-7", "Principal", 1500, null, null, null, null, 0, FabricDirection.OneWay, MatchKind.None, [], q.ToDictionary(t => t.Size, t => t.Qty), "")));

    /// <summary>Marcada del tejido principal: dos prendas de la base, con sus piezas en fila cada 13 cm.</summary>
    private void Mark(int pieces = 4, double step = 130, int garments = 2, int size = 2)
    {
        var quantities = Enumerable.Range(0, 5).Select(k => k == size ? garments : 0).ToArray();
        stack.Execute(new SetMarkerCommand(new GebeCAD.Core.Markers.Marker(1500, quantities, new Dictionary<int, int> { [front] = 2, [lining] = 0 },
            [.. Enumerable.Range(0, pieces).Select(i => new Placement(new MarkerInstance(front, size, i), new Vec2(i * step, 0), false, false))]), "Marcada"));
    }

    private CostSheet Sheet(params Fabric[] fabrics) => Costing.Of(doc, fabrics.Length > 0 ? fabrics : doc.Model.Fabrics, Costing.Measures(doc));

    [Fact]
    public void Sin_marcada_se_estima_con_el_aprovechamiento()
    {
        Order(("40", 10));
        var sheet = Sheet();
        Assert.Equal(10, sheet.Garments);
        Assert.True(sheet.FromOrder);
        var main = sheet.Fabrics[0];
        Assert.Equal(CostSource.Assumed, main.Source);
        Assert.Equal(80, main.EfficiencyPct);
        // 20 delanteros de 14 400 mm² en tela de 150 cm al 80 %: 24 cm; a 10 el metro, 2,40.
        Assert.Equal(240, main.LengthMm, 6);
        Assert.Equal(24, main.PerGarmentMm, 6);
        Assert.Equal(2.4, main.Cost!.Value, 6);
        Assert.Equal(0.24, main.CostPerGarment!.Value, 6);
        Assert.Equal(20, main.WastePct, 6);
        Assert.Equal(20, main.Pieces);
        var other = sheet.Fabrics[1];
        Assert.Equal(28000 / (1400 * 0.8), other.LengthMm, 6);
        Assert.Equal(main.Cost + other.Cost, sheet.Total);
        Assert.Equal(sheet.Total / 10, sheet.PerGarment);
        Assert.Empty(sheet.WithoutPrice);
    }

    [Fact]
    public void Con_la_marcada_hecha_manda_su_largo_y_las_capas_de_la_orden()
    {
        Order(("40", 4));
        Mark();
        var sheet = Sheet();
        var main = sheet.Fabrics[0];
        Assert.Equal(CostSource.Marker, main.Source);
        Assert.Equal(510, 3 * 130 + 120);
        Assert.Equal(2, main.Plies);
        Assert.Equal(1020, main.LengthMm, 6);
        Assert.Equal(255, main.PerGarmentMm, 6);
        Assert.Equal(4 * 14400.0 / (510 * 1500) * 100, main.EfficiencyPct, 6);
        Assert.Equal(100 - main.EfficiencyPct, main.WastePct, 6);
        Assert.Equal(10.2, main.Cost!.Value, 6);
        // La marcada es del principal: el forro se sigue estimando.
        Assert.Equal(CostSource.Assumed, sheet.Fabrics[1].Source);
    }

    /// <summary>Si las prendas no llenan la última capa, la tela se gasta igual: sube el gasto por prenda y el desperdicio.</summary>
    [Fact]
    public void Una_capa_a_medias_se_gasta_entera()
    {
        Order(("40", 5));
        Mark();
        var main = Sheet().Fabrics[0];
        Assert.Equal(3, main.Plies);
        Assert.Equal(1530, main.LengthMm, 6);
        Assert.Equal(306, main.PerGarmentMm, 6);
        Assert.Equal(100 - 10 * 14400.0 / (1530 * 1500) * 100, main.WastePct, 6);
    }

    [Fact]
    public void Sin_orden_se_cuentan_las_prendas_de_la_marcada()
    {
        Mark();
        var sheet = Sheet();
        Assert.False(sheet.FromOrder);
        Assert.Equal(2, sheet.Garments);
        Assert.Equal(1, sheet.Fabrics[0].Plies);
        Assert.Equal(510, sheet.Fabrics[0].LengthMm, 6);
    }

    [Theory]
    [InlineData(3, 130, "falta 1 pieza")]
    [InlineData(4, 50, "corrígela")]
    public void Una_marcada_sin_terminar_o_con_fallos_no_vale_y_lo_dice(int pieces, double step, string why)
    {
        Order(("40", 4));
        Mark(pieces, step);
        var main = Sheet().Fabrics[0];
        Assert.Equal(CostSource.Assumed, main.Source);
        Assert.Contains(why, main.Note);
    }

    /// <summary>La marcada no lleva una talla de la orden: su largo no sirve, pero su aprovechamiento sí.</summary>
    [Fact]
    public void Si_la_marcada_no_lleva_todas_las_tallas_se_usa_solo_su_aprovechamiento()
    {
        Order(("40", 4), ("42", 1));
        Mark();
        var main = Sheet().Fabrics[0];
        Assert.Equal(CostSource.MarkerEfficiency, main.Source);
        Assert.Null(main.Plies);
        var efficiency = 4 * 14400.0 / (510 * 1500);
        Assert.Equal(10 * 14400 / (1500 * efficiency), main.LengthMm, 6);
        Assert.Contains("42", main.Note);
    }

    [Fact]
    public void Aprovechamiento_y_tela_de_mas_escritos()
    {
        Order(("40", 10));
        var main = Sheet(new Fabric("Principal", 1500, 10, 50, 10), new Fabric("Forro", 1400)).Fabrics[0];
        Assert.Equal(CostSource.Typed, main.Source);
        Assert.Equal(288000 / (1500 * 0.5) * 1.1, main.LengthMm, 6);
        Assert.Equal(100 - 50 / 1.1, main.WastePct, 6);
        Mark();
        Order(("40", 4));
        // Con la marcada, el aprovechamiento escrito no se usa; la tela de más, sí.
        main = Sheet(new Fabric("Principal", 1500, 10, 50, 10), new Fabric("Forro", 1400)).Fabrics[0];
        Assert.Equal(CostSource.Marker, main.Source);
        Assert.Equal(1122, main.LengthMm, 6);
    }

    [Fact]
    public void Tela_por_talla()
    {
        var points = doc.Points.Where(p => p.Position.X is > 50 and < 200).Select(p => p.Id).ToArray();
        foreach (var id in points) stack.Execute(new SetGradeCommand(id, [.. Enumerable.Repeat(new Vec2(10, 0), 4)]));
        Order(("38", 1), ("42", 3));
        var main = Sheet().Fabrics[0];
        double Of(double width) => 2 * width * 120 / (1500 * 0.8);
        Assert.Equal(5, main.PerSizeMm.Count);
        Assert.Equal(Of(110), main.PerSizeMm[1], 6);
        Assert.Equal(Of(130), main.PerSizeMm[3], 6);
        Assert.Equal(main.LengthMm, main.PerSizeMm[1] + 3 * main.PerSizeMm[3], 6);
    }

    [Fact]
    public void Tallas_en_las_que_no_se_corta_una_pieza()
    {
        stack.Execute(new SetModelCommand(doc.Model.WithCut(lining, new PieceCut("Forro", 1, false, ["40"]))));
        Order(("40", 2), ("42", 2));
        var other = Sheet().Fabrics[1];
        Assert.Equal(2, other.Pieces);
        Assert.Equal(0, other.PerSizeMm[3]);
    }

    [Fact]
    public void Sin_precio_no_hay_costo_y_se_dice_de_cual()
    {
        Order(("40", 10));
        var sheet = Sheet(new Fabric("Principal", 1500, 10), new Fabric("Forro", 1400), new Fabric("Entretela", 900));
        Assert.Null(sheet.Fabrics[1].Cost);
        Assert.Equal(["Forro"], sheet.WithoutPrice);
        Assert.Equal(2.4, sheet.Total!.Value, 6);
        Assert.Equal(0, sheet.Fabrics[2].LengthMm);
        Assert.Contains("Ninguna pieza", sheet.Fabrics[2].Note);
        Assert.Null(Sheet(new Fabric("Principal", 1500), new Fabric("Forro", 1400)).Total);
    }

    /// <summary>Sin modelo: todas las piezas, una vez, del primer tejido (o de «Principal» a 150 cm).</summary>
    [Fact]
    public void Sin_modelo_ni_orden_cuenta_una_prenda_de_la_base()
    {
        stack.Execute(new SetModelCommand(GarmentModel.Empty));
        var fabrics = Costing.FabricsOf(doc);
        Assert.Equal([new Fabric("Principal", 1500)], fabrics);
        var sheet = Costing.Of(doc, fabrics, Costing.Measures(doc));
        Assert.Equal(1, sheet.Garments);
        Assert.Equal(2, sheet.Fabrics[0].Pieces);
        Assert.Equal((14400 + 2800) / (1500 * 0.8), sheet.Fabrics[0].LengthMm, 6);
    }

    /// <summary>La orden puede llevar la tela en otro ancho que el del modelo: para ese tejido manda la orden.</summary>
    [Fact]
    public void Manda_el_ancho_de_la_orden()
    {
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { WidthMm = 1000 }));
        var sheet = Sheet();
        Assert.Equal(1000, sheet.Fabrics[0].WidthMm);
        Assert.Equal(28800 / (1000 * 0.8), sheet.Fabrics[0].LengthMm, 6);
        Assert.Equal(1400, sheet.Fabrics[1].WidthMm);
    }

    [Theory]
    [InlineData(-1.0, null, null)]
    [InlineData(double.NaN, null, null)]
    [InlineData(null, 0.0, null)]
    [InlineData(null, 101.0, null)]
    [InlineData(null, null, -1.0)]
    [InlineData(null, null, 101.0)]
    public void Datos_que_no_valen(double? price, double? efficiency, double? extra) =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetModelCommand(doc.Model with { Fabrics = [new Fabric("Principal", 1500, price, efficiency, extra), doc.Model.Fabrics[1]] })));

    [Fact]
    public void Se_guarda_y_se_abre_con_el_proyecto()
    {
        stack.Execute(new SetModelCommand(doc.Model with { Fabrics = [new Fabric("Principal", 1500, 12.5, 82.5, 3), new Fabric("Forro", 1400)] }));
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Model.Fabrics, opened.Model.Fabrics);
        Assert.True(GbcSerializer.FormatVersion >= 22);
    }

    // ---------- Otros gastos por prenda ----------

    [Fact]
    public void Los_otros_gastos_se_suman_a_la_tela()
    {
        Order(("40", 10));
        var clean = Sheet();
        Assert.Equal(0, clean.ExpensesPerGarment);
        Assert.Equal(clean.PerGarment, clean.AllPerGarment);
        var sheet = Costing.Of(doc, doc.Model.Fabrics, null, [new("Botones", 0.5), new("Confección", 6)]);
        Assert.Equal(6.5, sheet.ExpensesPerGarment, 9);
        Assert.Equal(sheet.PerGarment!.Value + 6.5, sheet.AllPerGarment!.Value, 9);
        Assert.Equal(sheet.Total!.Value + 65, sheet.AllTotal!.Value, 9);
        // La tela sigue aparte, sin mezclar.
        Assert.Equal(clean.Total, sheet.Total);
        // Sin precio de tela, se ven igual los otros gastos; sin nada, no hay total.
        Assert.Equal(65, Costing.Of(doc, [new Fabric("Principal", 1500), new Fabric("Forro", 1400)], null, [new("Botones", 6.5)]).AllTotal!.Value, 9);
        Assert.Null(Costing.Of(doc, [new Fabric("Principal", 1500), new Fabric("Forro", 1400)], null, []).AllTotal);
    }

    [Fact]
    public void Los_otros_gastos_se_guardan_con_el_proyecto()
    {
        stack.Execute(new SetModelCommand(doc.Model with { Expenses = [new("Botones", 0.45), new("Confección", 6)] }));
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Model, opened.Model);
        Assert.Equal([new Expense("Botones", 0.45), new Expense("Confección", 6)], opened.Model.Expenses);
        Assert.NotEqual(doc.Model, doc.Model with { Expenses = [] });
        stack.Undo();
        Assert.Empty(doc.Model.Expenses);
        Assert.False((GarmentModel.Empty with { Expenses = [new("Botones", 1)] }).IsEmpty);
    }

    [Theory]
    [InlineData("", 1.0)]
    [InlineData("Botones", -1.0)]
    [InlineData("Botones", double.NaN)]
    public void Gastos_que_no_valen(string name, double amount) =>
        Assert.Throws<ArgumentException>(() => stack.Execute(new SetModelCommand(doc.Model with { Expenses = [new(name, amount)] })));

    [Fact]
    public void La_hoja_lleva_los_otros_gastos()
    {
        Order(("40", 10));
        var html = CostPage.Html(doc, Costing.Of(doc, doc.Model.Fabrics, null, [new("Botones & hilo", 0.5)]), "€", new DateTime(2026, 12, 22));
        Assert.Contains("Botones &amp; hilo", html);
        Assert.Contains("0,50 €", html);
        Assert.Contains("Total por prenda", html);
        Assert.DoesNotContain("Solo cuenta la tela", html);
        Assert.Contains("Solo cuenta la tela", CostPage.Html(doc, Sheet(), "€", new DateTime(2026, 12, 22)));
    }

    [Fact]
    public void Hoja_de_costo()
    {
        Order(("40", 10));
        var html = CostPage.Html(doc, Sheet(new Fabric("Principal", 1500, 10), new Fabric("Forro", 1400)), "€ <b>", new DateTime(2026, 12, 22));
        Assert.Contains("REF-01", html);
        Assert.Contains("0,24 m", html);
        Assert.Contains("2,40 € &lt;b&gt;", html);
        Assert.Contains("Sin precio", html);
        Assert.DoesNotContain("<b>€", html);
        Assert.Contains("22 de diciembre de 2026", html);
    }
}
