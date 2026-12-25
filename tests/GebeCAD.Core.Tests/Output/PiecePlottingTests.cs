using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Output;

/// <summary>0.41: sacar el patrón en las tallas que se elijan, colocado en el papel, con lo que se quiera dibujar y escribir.</summary>
public class PiecePlottingTests
{
    private static readonly DateTime When = new(2026, 12, 23, 9, 0, 0);
    private readonly PatternDocument doc = new(new SizeTable(["36", "38", "40", "42", "44"], 2));
    private readonly UndoStack stack;
    private readonly int front, back, corner;
    private readonly int[] frontPoints;

    public PiecePlottingTests()
    {
        stack = new UndoStack(doc);
        (front, frontPoints) = Rect(0, 0, 300, 600, "Delantero");
        (back, _) = Rect(500, 0, 300, 600, "Espalda");
        // El delantero crece 5 mm a lo ancho y 10 a lo alto en cada talla, hacia la derecha y hacia arriba.
        foreach (var id in frontPoints)
            if (doc.PointOf(id).Position is var at && at != Vec2.Zero)
                stack.Execute(new SetGradeCommand(id, Enumerable.Repeat(new Vec2(at.X > 0 ? 5 : 0, at.Y > 0 ? 10 : 0), 4).ToArray()));
        corner = frontPoints.Single(id => doc.PointOf(id).Position.NearlyEquals(new Vec2(300, 600)));
    }

    private (int Piece, int[] Points) Rect(double x, double y, double w, double h, string name)
    {
        var rect = Construct.Rectangle(new Vec2(x, y), w, h);
        stack.Execute(rect);
        stack.Execute(new CreatePieceCommand(rect.CreatedLineIds, name));
        var piece = doc.Pieces[^1];
        return (piece.Id, piece.Edges.Select(e => e.Reversed ? doc.LineOf(e.LineId).PointIds[^1] : doc.LineOf(e.LineId).PointIds[0]).ToArray());
    }

    private PlotResult Build(PiecePlot plot, IReadOnlyCollection<int>? only = null, IReadOnlyDictionary<int, int>? stacks = null) =>
        PiecePlotting.Build(doc, plot, When, only, stacks);

    private static PiecePlot Plot => PiecePlot.Default;

    private static (Vec2 Min, Vec2 Max) Box(IEnumerable<Vec2> pts)
    {
        var all = pts.ToArray();
        return (new Vec2(all.Min(p => p.X), all.Min(p => p.Y)), new Vec2(all.Max(p => p.X), all.Max(p => p.Y)));
    }

    private static PlotPath[] Cuts(PlotResult r) => r.Sheet.Paths.Where(p => p.Kind == PlotKind.Cut).ToArray();

    /// <summary>Lo que ocupa la costura de cada talla.</summary>
    private static (Vec2 Min, Vec2 Max)[] SewBoxes(PlotResult r) => r.Sheet.Paths.Where(p => p.Kind == PlotKind.Sew).Select(p => Box(p.Points)).ToArray();

    private static void DoNotTouch(PlotResult r, double gap)
    {
        for (var i = 0; i < r.Items.Count; i++)
            for (var j = i + 1; j < r.Items.Count; j++)
            {
                var (a, b) = (r.Items[i], r.Items[j]);
                Assert.True(a.Max.X + gap <= b.Min.X + 0.01 || b.Max.X + gap <= a.Min.X + 0.01 || a.Max.Y + gap <= b.Min.Y + 0.01 || b.Max.Y + gap <= a.Min.Y + 0.01,
                    $"{a.Name} y {b.Name} se tocan");
            }
    }

    // ── Tallas ──────────────────────────────────────────────────────────

    [Fact]
    public void De_serie_sale_cada_pieza_en_la_talla_base()
    {
        var r = Build(Plot);
        Assert.Equal(2, r.Items.Count);
        Assert.Equal(2, Cuts(r).Length);
        Assert.All(r.Items, i => Assert.Equal([2], i.Sizes));
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Todas_las_tallas_cada_una_aparte_sin_tocarse_y_dentro_del_papel()
    {
        var r = Build(Plot with { Sizes = PlotSizes.All, PaperWidthMm = 1500, GapMm = 20 });
        Assert.Equal(10, r.Items.Count);
        Assert.Equal(10, Cuts(r).Length);
        DoNotTouch(r, 20);
        var (min, max) = r.Sheet.Bounds;
        Assert.True(min.X >= -0.01 && min.Y >= -0.01 && max.Y <= 1500.01, $"{min} {max}");
        Assert.Empty(r.Warnings);
        // El delantero de la 44 es 10 mm más ancho y 20 más alto que el de la 40.
        var fronts = SewBoxes(Build(Plot with { Sizes = PlotSizes.All, Turn = PlotTurn.None }, [front]));
        Assert.Equal([580, 590, 600, 610, 620], fronts.Select(b => Math.Round(b.Max.Y - b.Min.Y, 3)));
    }

    [Fact]
    public void Una_encima_de_otra_sale_un_dibujo_por_pieza_con_todas_las_tallas_en_su_sitio()
    {
        var r = Build(Plot with { Sizes = PlotSizes.All, Nested = true });
        Assert.Equal(2, r.Items.Count);
        Assert.Equal(10, Cuts(r).Length);
        // La esquina que no crece coincide en todas las tallas; la que crece, se separa 5 × 10 mm.
        var sews = SewBoxes(Build(Plot with { Sizes = PlotSizes.All, Nested = true, Turn = PlotTurn.None }, [front]));
        Assert.All(sews, b => Assert.True(b.Min.NearlyEquals(sews[0].Min, 0.01)));
        for (var i = 1; i < 5; i++) Assert.True((sews[i].Max - sews[i - 1].Max).NearlyEquals(new Vec2(5, 10), 0.01), (sews[i].Max - sews[i - 1].Max).ToString());
    }

    [Fact]
    public void Una_encima_de_otra_apiladas_en_el_punto_elegido()
    {
        var r = Build(Plot with { Sizes = PlotSizes.All, Nested = true, Turn = PlotTurn.None }, [front], new Dictionary<int, int> { [front] = corner });
        var boxes = SewBoxes(r);
        Assert.All(boxes, b => Assert.True(b.Max.NearlyEquals(boxes[0].Max, 0.01)));
        Assert.Equal(-40, boxes[4].Min.Y - boxes[0].Min.Y, 3);
    }

    [Theory]
    [InlineData(PlotSizes.Smallest, "", new[] { 0 })]
    [InlineData(PlotSizes.Largest, "", new[] { 4 })]
    [InlineData(PlotSizes.Base, "", new[] { 2 })]
    [InlineData(PlotSizes.Chosen, "38-42", new[] { 1, 2, 3 })]
    [InlineData(PlotSizes.Chosen, "44, 36", new[] { 0, 4 })]
    [InlineData(PlotSizes.Chosen, "", new[] { 0, 1, 2, 3, 4 })]
    [InlineData(PlotSizes.Breaks, "", new[] { 0, 2, 4 })]
    public void Las_tallas_que_se_elijan(PlotSizes sizes, string chosen, int[] expected)
    {
        var r = Build(Plot with { Sizes = sizes, Chosen = chosen }, [front]);
        Assert.Equal(expected, r.Items.Select(i => i.Sizes.Single()).Order());
    }

    [Fact]
    public void Una_talla_que_no_esta_en_la_tabla_lo_dice() =>
        Assert.Contains("50", Assert.Throws<ArgumentException>(() => Build(Plot with { Sizes = PlotSizes.Chosen, Chosen = "50" })).Message);

    [Fact]
    public void Las_tallas_marcadas_una_a_una_se_recuerdan_por_su_nombre()
    {
        var table = new SizeTable(["XS", "S-M", "T 38", "40"], 3);
        var d = new PatternDocument(table);
        PiecePlot With(params int[] sizes) => Plot.Choosing(table, sizes);
        Assert.Equal(PlotSizes.All, With(0, 1, 2, 3).Sizes);
        Assert.Equal(PlotSizes.Base, With(3).Sizes);
        Assert.Equal(PlotSizes.Base, With().Sizes); // sin ninguna no hay nada que sacar: la base
        // Nombres con guion o con espacio: no se parten.
        Assert.Equal([1, 2], PiecePlotting.SizesOf(d, With(2, 1)));
        Assert.Equal([0, 2], PiecePlotting.SizesOf(d, With(0, 2)));
    }

    [Fact]
    public void Cada_dibujo_lleva_el_borde_de_sus_tallas_para_pintarlo()
    {
        var item = Build(Plot with { Sizes = PlotSizes.All, Nested = true }, [front]).Items.Single();
        Assert.Equal(item.Sizes.Count, item.Cuts.Count);
        var boxes = item.Cuts.Select(Box).ToArray();
        for (var i = 1; i < 5; i++) Assert.True(boxes[i].Max.X - boxes[i].Min.X + boxes[i].Max.Y - boxes[i].Min.Y > boxes[i - 1].Max.X - boxes[i - 1].Min.X + boxes[i - 1].Max.Y - boxes[i - 1].Min.Y);
        Assert.True(boxes[4].Min.X >= item.Min.X - 0.01 && boxes[4].Max.X <= item.Max.X + 0.01);
    }

    [Fact]
    public void Una_pieza_que_no_se_corta_en_una_talla_no_sale_en_esa_talla()
    {
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Fabrics = [new Fabric("Principal", 1500)], Cuts = new Dictionary<int, PieceCut> { [back] = new("Principal", 1, false, ["36", "38"]) } }));
        var r = Build(Plot with { Sizes = PlotSizes.All });
        Assert.Equal([0, 1], r.Items.Where(i => i.PieceId == back).Select(i => i.Sizes[0]).Order());
        Assert.Equal(5, r.Items.Count(i => i.PieceId == front));
        // En la talla base no hay nada de la espalda: se avisa.
        Assert.Contains(Build(Plot).Warnings, w => w.Contains("Espalda"));
    }

    // ── Piezas y papel ──────────────────────────────────────────────────

    [Fact]
    public void Solo_las_piezas_elegidas()
    {
        Assert.Equal([back], Build(Plot, [back]).Items.Select(i => i.PieceId));
        Assert.Empty(Build(Plot, []).Items);
    }

    [Fact]
    public void Se_colocan_juntas_aunque_en_la_mesa_esten_lejos()
    {
        Rect(9000, 9000, 200, 200, "Bolsillo");
        var r = Build(Plot with { PaperWidthMm = 1500 });
        DoNotTouch(r, Plot.GapMm);
        Assert.True(r.Sheet.Bounds.Max.X < 700, r.Sheet.Bounds.Max.X.ToString());
    }

    [Fact]
    public void Como_estan_en_la_mesa_no_se_mueven()
    {
        var r = Build(Plot with { Layout = PlotLayout.OnTable });
        var boxes = Cuts(r).Select(p => Box(p.Points)).ToArray();
        Assert.Equal(500, boxes[1].Min.X - boxes[0].Min.X, 3);
        // Con varias tallas aparte, la mesa no sirve: se montarían. Se colocan en el papel.
        DoNotTouch(Build(Plot with { Layout = PlotLayout.OnTable, Sizes = PlotSizes.All }), Plot.GapMm);
    }

    [Fact]
    public void Girar_para_gastar_menos_papel()
    {
        // Dos piezas de 30 × 60 en un papel de 70 de ancho: de pie van una detrás de otra (65 de largo); tumbadas caben una junto a otra (62).
        var narrow = Plot with { PaperWidthMm = 650, GapMm = 10 };
        double Length(PlotTurn turn) => Build(narrow with { Turn = turn }).Sheet.Bounds.Max.X;
        Assert.True(Length(PlotTurn.LessPaper) <= Math.Min(Length(PlotTurn.None), Length(PlotTurn.Quarter)) + 0.01);
        Assert.NotEqual(Length(PlotTurn.None), Length(PlotTurn.Quarter), 1);
        // Un papel en el que solo cabe girada.
        var r = Build(Plot with { PaperWidthMm = 400, Turn = PlotTurn.LessPaper });
        Assert.Empty(r.Warnings);
        Assert.All(r.Items, i => Assert.True(i.Max.Y - i.Min.Y < 400));
    }

    [Fact]
    public void Una_pieza_mas_ancha_que_el_papel_se_avisa_con_su_nombre()
    {
        var r = Build(Plot with { PaperWidthMm = 310 });
        Assert.Contains(r.Warnings, w => w.Contains("Delantero") && w.Contains("32") && w.Contains("31"));
        Assert.Equal(2, r.Items.Count);
    }

    [Fact]
    public void Agrandar_o_reducir()
    {
        var full = Build(Plot, [front]).Items[0];
        var half = Build(Plot with { ScaleXPct = 50, ScaleYPct = 200 }, [front]).Items[0];
        Assert.Equal((full.Max.X - full.Min.X) / 2, half.Max.X - half.Min.X, 3);
        Assert.Equal((full.Max.Y - full.Min.Y) * 2, half.Max.Y - half.Min.Y, 3);
        Assert.True(Plot.IsRealSize);
        Assert.False((Plot with { ScaleXPct = 50 }).IsRealSize);
        Assert.Throws<ArgumentException>(() => Build(Plot with { ScaleXPct = 0 }));
        Assert.Throws<ArgumentException>(() => Build(Plot with { ScaleYPct = 501 }));
    }

    // ── Qué se dibuja y qué se escribe ──────────────────────────────────

    [Fact]
    public void Se_dibuja_solo_lo_marcado()
    {
        stack.Execute(new AddNotchCommand(front, doc.PieceOf(front).Edges[0].LineId, 80));
        stack.Execute(new AddDrillCommand(front, new Vec2(100, 200), 3));
        PlotKind[] Kinds(PiecePlot p) => Build(p, [front]).Sheet.Paths.Select(x => x.Kind).Distinct().Order().ToArray();
        Assert.Equal([PlotKind.Cut, PlotKind.Sew, PlotKind.Grain, PlotKind.Notch, PlotKind.Drill], Kinds(Plot).Where(k => k != PlotKind.Internal));
        Assert.Equal([PlotKind.Cut], Kinds(Plot with { Sew = false, Internals = false, Grain = false, Notches = false, Drills = false }));
        Assert.Contains(PlotKind.Guide, Kinds(Plot with { Sizes = PlotSizes.All, Nested = true, JoinGrades = true }));
    }

    [Fact]
    public void Se_escribe_lo_marcado_y_la_talla_de_verdad()
    {
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Reference = "CH-12", Fabrics = [new Fabric("Principal", 1500)], Cuts = new Dictionary<int, PieceCut> { [front] = new("Principal", 2, true, null) } }));
        stack.Execute(new AddAnnotationCommand(front, new Vec2(100, 500), "{pieza} T{talla}", 8));
        string All(PiecePlot p) => string.Join("|", Build(p, [front]).Sheet.Texts.Select(t => t.Text));
        var largest = All(Plot with { Sizes = PlotSizes.Largest });
        Assert.Contains("Delantero T44", largest); // el texto propio, con su talla y no con la base
        Assert.Contains("Talla 44", largest);
        Assert.Contains("Cortar 2 (par) · Principal", largest);
        Assert.DoesNotContain("CH-12", largest);
        var more = All(Plot with { Data = PlotData.Name | PlotData.Reference | PlotData.Date | PlotData.Measures });
        Assert.Contains("CH-12", more);
        Assert.Contains("23/12/2026", more);
        Assert.Contains("cm²", more);
        Assert.DoesNotContain("Talla", more);
        Assert.Contains("Tallas 36–44", All(Plot with { Sizes = PlotSizes.All, Nested = true }));
        Assert.Equal("", All(Plot with { Data = PlotData.None, Notes = false }));
    }

    [Fact]
    public void El_texto_cabe_en_una_tira_estrecha()
    {
        var (strip, _) = Rect(0, 2000, 40, 700, "Tapeta de delantero izquierdo");
        var r = Build(Plot with { Grain = false }, [strip]);
        var (min, max) = (r.Items[0].Min, r.Items[0].Max);
        Assert.NotEmpty(r.Sheet.Texts);
        foreach (var t in r.Sheet.Texts)
        {
            var (a, b) = t.Box();
            Assert.True(a.X >= min.X - 0.01 && b.X <= max.X + 0.01 && a.Y >= min.Y - 0.01 && b.Y <= max.Y + 0.01, $"{t.Text}: {a} {b} en {min} {max}");
            Assert.True(t.HeightMm >= 3, t.HeightMm.ToString());
        }
    }

    [Fact]
    public void El_texto_junto_al_hilo_va_en_su_direccion()
    {
        stack.Execute(new SetGrainCommand(front, new Vec2(150, 100), new Vec2(150, 500)));
        var r = Build(Plot with { TextAt = PlotTextAt.Grain }, [front]);
        Assert.All(r.Sheet.Texts, t => Assert.Equal(90, Math.Abs(t.AngleDeg), 3));
    }

    [Fact]
    public void Nombres_de_punto_y_numeros_de_regla()
    {
        var names = doc.PieceOf(front).Edges.SelectMany(e => doc.LineOf(e.LineId).PointIds).Distinct().Select(id => doc.PointOf(id).Name).ToArray();
        var texts = Build(Plot with { PointNames = true }, [front]).Sheet.Texts.Select(t => t.Text).ToArray();
        Assert.All(names, n => Assert.Contains(n, texts));
        Assert.DoesNotContain(names[0], Build(Plot, [front]).Sheet.Texts.Select(t => t.Text));
    }

    // ── Hojas para pegar ────────────────────────────────────────────────

    [Fact]
    public void Las_hojas_en_blanco_no_se_imprimen()
    {
        var sheet = new PlotSheet([
            new PlotPath(PlotKind.Cut, [new Vec2(0, 0), new Vec2(100, 0), new Vec2(100, 100)], true),
            new PlotPath(PlotKind.Cut, [new Vec2(900, 900), new Vec2(990, 900), new Vec2(990, 990)], true)], []);
        var tiles = PrintTiles.Layout(Vec2.Zero, new Vec2(1000, 1000), 210, 210, 10);
        var used = PrintTiles.Used(sheet, tiles);
        Assert.Equal(25, tiles.Count);
        Assert.Equal([(0, 0), (4, 4)], used.Select(t => (t.Row, t.Col)));
        // Una línea que cruza la hoja sin ningún punto dentro también cuenta.
        var crossing = new PlotSheet([new PlotPath(PlotKind.Cut, [new Vec2(-50, 50), new Vec2(1500, 50)], false)], []);
        Assert.Equal(5, PrintTiles.Used(crossing, tiles).Count);
    }

    [Fact]
    public void Para_hojas_se_elige_la_colocacion_que_gasta_menos()
    {
        var page = new PaperPage(210, 297);
        var r = PiecePlotting.BuildForSheets(doc, Plot, When, page);
        var used = PrintTiles.For(r.Sheet, page);
        Assert.NotEmpty(used);
        foreach (var width in new[] { 650.0, 900, 1300 })
            Assert.True(used.Count <= PrintTiles.For(Build(Plot with { PaperWidthMm = width }).Sheet, page).Count);
        DoNotTouch(r, Plot.GapMm);
    }

    [Fact]
    public void Una_pieza_pequena_sale_en_una_sola_hoja()
    {
        var (pocket, _) = Rect(0, 3000, 120, 140, "Bolsillo");
        var page = new PaperPage(210, 297);
        Assert.Single(PrintTiles.For(PiecePlotting.BuildForSheets(doc, Plot, When, page, [pocket]).Sheet, page));
    }

    [Fact]
    public void Sin_ninguna_pieza_no_sale_nada_y_el_papel_no_es_infinito()
    {
        // 1.1.1: con hojas, el papel salía de un ancho sin fin y la vista previa se quedaba dibujando la regla.
        var page = new PaperPage(210, 297);
        foreach (var layout in Enum.GetValues<PlotLayout>())
        {
            var none = PiecePlotting.BuildForSheets(doc, Plot with { Layout = layout }, When, page, []);
            Assert.Empty(none.Items);
            Assert.Null(none.PaperMm);
            Assert.Empty(PrintTiles.For(none.Sheet, page));
            Assert.Empty(PiecePlotting.Build(doc, Plot with { Layout = layout }, When, []).Items);
        }
    }

    [Fact]
    public void Ajustes_guardados_con_valores_raros_vuelven_a_los_de_serie()
    {
        var odd = new PiecePlot { Sizes = (PlotSizes)99, Chosen = null!, PaperWidthMm = double.NaN, GapMm = -5, ScaleXPct = 0, Turn = (PlotTurn)7, Layout = (PlotLayout)9, TextAt = (PlotTextAt)3 }.Normalized();
        Assert.Equal(PiecePlot.Default, odd);
        Assert.Equal(MarkerPlot.Default, new MarkerPlot { ScaleXPct = 900, Frame = (PlotFrame)5 }.Normalized());
    }
}
