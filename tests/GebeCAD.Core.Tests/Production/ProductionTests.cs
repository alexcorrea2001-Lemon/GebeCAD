using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Production;

public class ProductionTests
{
    // Tallas 36 38 40 42 44, base 40.
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front;
    private readonly int lining;

    public ProductionTests()
    {
        stack = new UndoStack(doc);
        front = Piece(Vec2.Zero, 100, 100, "Delantero");
        lining = Piece(new Vec2(300, 0), 50, 20, "Forro delantero");
    }

    private int Piece(Vec2 at, double w, double h, string name)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, name, seamMm: 10);
        stack.Execute(c);
        return c.CreatedId;
    }

    private static readonly Fabric Main = new("Principal", 1500);
    private static readonly Fabric Lining = new("Forro", 1400);

    private GarmentModel Model(PieceCut? frontCut = null, PieceCut? liningCut = null, params SeamException[] seams)
    {
        var cuts = new Dictionary<int, PieceCut>();
        if (frontCut is not null) cuts[front] = frontCut;
        if (liningCut is not null) cuts[lining] = liningCut;
        return new GarmentModel("REF-01", "Chaqueta", [Main, Lining], cuts, seams);
    }

    private static ProductionOrder Order(params (string Size, int Qty)[] q) =>
        new("OP-7", "Principal", 1500, null, null, null, null, 0, FabricDirection.OneWay, MatchKind.None, [],
            q.ToDictionary(t => t.Size, t => t.Qty), "");

    private void ToMarkers() => stack.Execute(new SetGuestsCommand(OrderPlan.Applied(doc, OrderPlan.All(doc, doc.Order!)), "Marcadas de la orden"));

    [Fact]
    public void Etiqueta_de_corte_sale_de_los_datos_del_modelo()
    {
        stack.Execute(new SetModelCommand(Model(new PieceCut("Principal", 2, true, null), new PieceCut("Forro", 1, false, ["36", "38", "40", "44"]))));
        Assert.Equal("Cortar 2 (par) · Principal", Cutting.Label(doc, doc.FindPiece(front)!));
        Assert.Equal("Cortar 1 · Forro · tallas 36–40, 44", Cutting.Label(doc, doc.FindPiece(lining)!));
        var note = new Annotation(Vec2.Zero, "{pieza} · {corte}", 10, 0);
        Assert.Equal("Delantero · Cortar 2 (par) · Principal", doc.AnnotationText(doc.FindPiece(front)!, note));
    }

    [Fact]
    public void Sin_corte_en_el_modelo_no_hay_etiqueta()
    {
        Assert.Null(Cutting.Label(doc, doc.FindPiece(front)!));
        Assert.Equal("Delantero · ", doc.AnnotationText(doc.FindPiece(front)!, new Annotation(Vec2.Zero, "{pieza} · {corte}", 10, 0)));
    }

    [Theory]
    [InlineData("Seda", 2, false, "no está en la lista")]
    [InlineData("Principal", 3, true, "tiene que ser par")]
    [InlineData("Principal", 0, false, "entre 1 y")]
    public void Modelo_no_valido_no_se_aplica(string fabric, int qty, bool pairs, string why)
    {
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new SetModelCommand(Model(new PieceCut(fabric, qty, pairs, null)))));
        Assert.Contains(why, e.Message);
        Assert.True(doc.Model.IsEmpty);
    }

    [Fact]
    public void Costura_por_talla_cambia_solo_esas_tallas_y_nunca_la_base()
    {
        stack.Execute(new SetModelCommand(Model(seams: new SeamException(front, 0, "42", "44", 30))));
        Assert.Equal(10, doc.FindPiece(front)!.SeamMm[0]);
        Assert.Equal(10, doc.ForSize(1).FindPiece(front)!.SeamMm[0]); // 38
        Assert.Equal(30, doc.ForSize(3).FindPiece(front)!.SeamMm[0]);     // 42
        Assert.Equal(30, doc.ForSize(4).FindPiece(front)!.SeamMm[0]);     // 44
        Assert.Equal(10, doc.ForSize(4).FindPiece(front)!.SeamMm[1]);     // otro tramo, igual
        // El corte de esa talla es más grande: la costura por talla se nota en la pieza.
        var sized = doc.ForSize(4);
        Assert.True(Polygon.Perimeter(sized.PieceCutLine(sized.FindPiece(front)!)) > Polygon.Perimeter(doc.ForSize(1).PieceCutLine(doc.ForSize(1).FindPiece(front)!)));

        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new SetModelCommand(Model(seams: new SeamException(front, 0, "38", "42", 30)))));
        Assert.Contains("talla base", e.Message);
    }

    [Fact]
    public void Piezas_a_cortar_y_paso_a_la_marcada()
    {
        stack.Execute(new SetModelCommand(Model(new PieceCut("Principal", 2, true, null), new PieceCut("Forro", 1, false, null))));
        var order = Order(("38", 3), ("40", 5), ("44", 0));
        stack.Execute(new SetOrderCommand(order));
        var rows = Cutting.PiecesToCut(doc, doc.Order!);
        var row = Assert.Single(rows);
        Assert.Equal(front, row.Piece.Id);
        Assert.Equal(2, row.PerGarment);
        Assert.Equal(16, row.Total);

        ToMarkers();
        Assert.Equal(1500, doc.Marker.FabricWidthMm);
        Assert.Equal([0, 3, 5, 0, 0], doc.Marker.SizeQuantities);
        Assert.Equal(0, MarkerGeometry.CopiesOf(doc, doc.Marker, lining));
        Assert.Equal(16, MarkerGeometry.RequiredInstances(doc, doc.Marker).Count);
        Assert.Equal(["Principal", "Forro"], doc.Markers.Select(m => m.Fabric));
        stack.Undo();
        Assert.Empty(doc.Markers);
    }

    [Fact]
    public void Pieza_solo_en_algunas_tallas_no_se_pide_en_las_demas()
    {
        stack.Execute(new SetModelCommand(Model(new PieceCut("Principal", 1, false, ["44"]), new PieceCut("Principal", 1, false, null))));
        stack.Execute(new SetOrderCommand(Order(("40", 2), ("44", 1))));
        ToMarkers();
        var required = MarkerGeometry.RequiredInstances(doc, doc.Marker);
        Assert.Equal(1, required.Count(i => i.PieceId == front));
        Assert.Equal(3, required.Count(i => i.PieceId == lining));
    }

    [Fact]
    public void Orden_sin_cantidades_o_con_casado_ajeno_no_vale()
    {
        Assert.Contains("al menos una talla", Assert.Throws<ArgumentException>(() => stack.Execute(new SetOrderCommand(Order(("40", 0))))).Message);
        var foreignLine = doc.FindPiece(lining)!.Edges[0].LineId;
        var bad = Order(("40", 1)) with { Match = MatchKind.Stripes, MatchLines = [new MatchLine(front, foreignLine)] };
        // La línea no es de la pieza: se quita al aplicar (no se guarda basura).
        stack.Execute(new SetOrderCommand(bad));
        Assert.Empty(doc.Order!.MatchLines);
        var ok = bad with { MatchLines = [new MatchLine(lining, foreignLine)] };
        stack.Execute(new SetOrderCommand(ok));
        Assert.Single(doc.Order!.MatchLines);
    }

    [Fact]
    public void Modelo_y_orden_se_guardan_en_el_archivo()
    {
        stack.Execute(new SetModelCommand(Model(new PieceCut("Principal", 2, true, ["38", "40"]), null, new SeamException(front, 1, "42", "44", 25))));
        var order = Order(("38", 3), ("40", 5)) with
        {
            LengthMm = 50_000, MaxSpreadMm = 8000, MaxPlies = 60, MinEfficiencyPct = 82.5, GapMm = 5,
            Direction = FabricDirection.BothWays, Match = MatchKind.Plaid, MatchLines = [new MatchLine(front, doc.FindPiece(front)!.Edges[2].LineId)],
            Notes = "Cuadro de 4 cm",
        };
        stack.Execute(new SetOrderCommand(order));
        var json = GbcSerializer.Serialize(doc);
        Assert.Contains($"\"formatVersion\": {GbcSerializer.FormatVersion}", json);
        var back = GbcSerializer.Deserialize(json);
        Assert.Equal(doc.Model, back.Model);
        Assert.Equal(doc.Order, back.Order);
        Assert.Equal(25, back.ForSize(4).FindPiece(front)!.SeamMm[1]);
    }

    [Fact]
    public void Al_cambiar_las_tallas_se_olvidan_las_que_ya_no_estan()
    {
        stack.Execute(new SetModelCommand(Model(new PieceCut("Principal", 1, false, ["36"]))));
        stack.Execute(new SetOrderCommand(Order(("36", 4), ("40", 1))));
        stack.Execute(new SetSizeTableCommand(["38", "40", "42"], 1));
        var json = GbcSerializer.Serialize(doc);
        var back = GbcSerializer.Deserialize(json);
        Assert.Null(back.Model.CutOf(front)!.Sizes);
        Assert.Equal(0, back.Order!.QuantityOf("36"));
        Assert.Equal(1, back.Order.QuantityOf("40"));
    }

    [Fact]
    public void Hoja_de_orden_lleva_lo_esencial_y_no_se_rompe_con_textos_raros()
    {
        stack.Execute(new SetModelCommand(Model(new PieceCut("Principal", 2, true, null), new PieceCut("Forro", 1, false, null)) with { Description = "Chaqueta <b>" }));
        stack.Execute(new SetOrderCommand(Order(("38", 3), ("40", 5)) with { Notes = "Ojo & cuidado" }));
        var html = OrderSheet.Html(doc, doc.Order!, new DateTime(2026, 12, 16));
        Assert.Contains("Orden OP-7", html);
        Assert.Contains("Chaqueta &lt;b&gt;", html);
        Assert.Contains("Ojo &amp; cuidado", html);
        Assert.Contains("<td class=\"n\"><b>8</b></td>", html);  // total de prendas
        Assert.Contains("Delantero", html);
        Assert.Contains("Forro delantero", html);                // en «otras piezas»
        Assert.Contains("16 de diciembre de 2026", html);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("todas", null)]
    [InlineData("38-42, 44", "38,40,42,44")]
    [InlineData("44 36", "36,44")]
    [InlineData("42–38", "38,40,42")]
    public void Tallas_escritas_a_mano(string text, string? expected)
    {
        var (sizes, error) = Cutting.ParseSizes(doc.Sizes, text);
        Assert.Null(error);
        Assert.Equal(expected, sizes is null ? null : string.Join(",", sizes));
    }

    [Fact]
    public void Talla_que_no_existe_da_aviso()
    {
        var (sizes, error) = Cutting.ParseSizes(doc.Sizes, "38, 50");
        Assert.Null(sizes);
        Assert.Contains("50", error);
    }

    [Fact]
    public void Margen_por_talla_se_suma_al_modelo_en_tramos_seguidos()
    {
        var m = Cutting.WithSeamBySize(doc, doc.Model, front, [0, 1], ["36", "42", "44"], 25);
        Assert.Equal(4, m.SeamExceptions.Count);
        stack.Execute(new SetModelCommand(m));
        Assert.Equal(25, doc.ForSize(0).FindPiece(front)!.SeamMm[0]);
        Assert.Equal(10, doc.ForSize(1).FindPiece(front)!.SeamMm[0]);
        Assert.Equal(25, doc.ForSize(3).FindPiece(front)!.SeamMm[1]);
        // Otra vez en la misma talla: manda la última, sin repetir excepciones.
        m = Cutting.WithSeamBySize(doc, doc.Model, front, [0], ["36"], 15);
        stack.Execute(new SetModelCommand(m));
        Assert.Equal(15, doc.ForSize(0).FindPiece(front)!.SeamMm[0]);
        Assert.Equal(4, doc.Model.SeamExceptions.Count);
    }
}
