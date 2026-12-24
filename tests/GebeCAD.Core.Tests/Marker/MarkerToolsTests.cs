using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.51: dar la vuelta a la marcada, líneas de guía, hueco por lado, tela que encoge, retocar una pieza, qué se escribe en cada una y medir. Como en AccuMark.</summary>
public class MarkerToolsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int bar;   // 300 × 100, hilo a lo largo
    private readonly int wedge; // 300 × 100 con pico: no es simétrica

    public MarkerToolsTests()
    {
        stack = new UndoStack(doc);
        bar = Piece([new(0, 0), new(300, 0), new(300, 100), new(0, 100)], "Delantero");
        wedge = Piece([new(0, 500), new(300, 500), new(300, 540), new(0, 600)], "Manga");
        stack.Execute(new SetModelCommand(new GarmentModel("REF", "", [new Fabric("Principal", 1000)],
            new Dictionary<int, PieceCut> { [bar] = new("Principal", 1, false, null), [wedge] = new("Principal", 2, true, null) }, [])));
    }

    private int Piece(Vec2[] corners, string name)
    {
        var draw = AddGeometryCommand.WithCorners(corners, [.. corners.Select((_, i) => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % corners.Length)], (IReadOnlyCollection<int>)Array.Empty<int>()))], "Líneas");
        stack.Execute(draw);
        var c = new CreatePieceCommand(draw.CreatedLineIds, name, seamMm: 0);
        stack.Execute(c);
        return c.CreatedId;
    }

    private static Placement P(int piece, int copy, double x, double y, bool turned = false, bool flipped = false, double tilt = 0) => new(new MarkerInstance(piece, 2, copy), new Vec2(x, y), turned, flipped, tilt);

    private Markers.Marker M(params Placement[] placements) => doc.Marker with { FabricWidthMm = 1000, SizeQuantities = [0, 0, 6, 0, 0], Placements = placements };

    private static void Same(IEnumerable<Vec2> expected, IEnumerable<Vec2> actual)
    {
        var (a, b) = (expected.ToList(), actual.ToList());
        Assert.Equal(a.Count, b.Count);
        Assert.All(a, v => Assert.Contains(b, w => w.DistanceTo(v) < 1e-6));
    }

    private static (Vec2 Min, Vec2 Max) Box(IReadOnlyList<Vec2> s) => (new Vec2(s.Min(v => v.X), s.Min(v => v.Y)), new Vec2(s.Max(v => v.X), s.Max(v => v.Y)));

    // ---------- Huecos de dentro (0.54) ----------

    [Fact]
    public void Otra_pieza_cabe_en_el_hueco_de_una_y_el_hueco_no_cuenta_como_tela_aprovechada()
    {
        var patch = Piece([new(0, 900), new(40, 900), new(40, 930), new(0, 930)], "Parche");
        stack.Execute(new SetModelCommand(doc.Model with { Cuts = new Dictionary<int, PieceCut>(doc.Model.Cuts) { [patch] = new("Principal", 1, false, null) } }));
        var m = M(P(bar, 0, 0, 0), P(patch, 0, 110, 30));
        Assert.Contains("solapa", MarkerGeometry.Issues(doc, m)[1]);
        var before = MarkerGeometry.EfficiencyPercent(doc, m);
        var window = Construct.Rectangle(new Vec2(90, 10), 100, 80);
        stack.Execute(window);
        stack.Execute(HoleEdits.Make(doc, bar, new Vec2(120, 50), 5));
        Assert.Empty(MarkerGeometry.Issues(doc, m));
        Assert.True(MarkerGeometry.EfficiencyPercent(doc, m) < before - 1);
        // Pegado al borde del hueco: con separación, avisa; si se sale de él, se solapa.
        var near = M(P(bar, 0, 0, 0), P(patch, 0, 97, 30)) with { Settings = MarkerSettings.Default with { GapMm = 5 } };
        Assert.Contains("demasiado cerca", MarkerGeometry.Issues(doc, near)[1]);
        Assert.Contains("solapa", MarkerGeometry.Issues(doc, M(P(bar, 0, 0, 0), P(patch, 0, 85, 30)))[1]);
    }

    // ---------- Dar la vuelta ----------

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Dar_la_vuelta_a_la_marcada_entera_la_refleja_tal_cual(bool ends, bool sides)
    {
        var m = M(P(bar, 0, 0, 0), P(wedge, 0, 310, 200, tilt: 10), P(wedge, 1, 50, 700, turned: true, flipped: true));
        var length = MarkerGeometry.Length(doc, m);
        var turned = MarkerGeometry.Mirrored(doc, m, ends, sides);
        for (var i = 0; i < 3; i++)
            Same(MarkerGeometry.PlacedShape(doc, m, m.Placements[i]).Select(v => new Vec2(ends ? length - v.X : v.X, sides ? 1000 - v.Y : v.Y)), MarkerGeometry.PlacedShape(doc, turned, turned.Placements[i]));
        Assert.Equal(length, MarkerGeometry.Length(doc, turned), 6);
        // Dos veces, como estaba.
        var back = MarkerGeometry.Mirrored(doc, turned, ends, sides);
        for (var i = 0; i < 3; i++) Assert.True(back.Placements[i].Offset.NearlyEquals(m.Placements[i].Offset, 1e-6));
    }

    [Fact]
    public void Las_lineas_de_guia_dan_la_vuelta_con_ella()
    {
        var m = M(P(bar, 0, 0, 0), P(bar, 1, 700, 0)) with { Guides = [new MarkerGuide(GuideKind.Across, new(400, 0), default, "A"), new MarkerGuide(GuideKind.Along, new(0, 300), default, "")] };
        var turned = MarkerGeometry.Mirrored(doc, m, true, true);
        Assert.Equal((600.0, 700.0), (turned.Guides[0].From.X, turned.Guides[1].From.Y));
    }

    // ---------- Líneas de guía ----------

    [Fact]
    public void Las_piezas_paran_en_la_linea_de_guia()
    {
        var m = M(P(bar, 0, 600, 400)) with { Guides = [new MarkerGuide(GuideKind.Across, new(200, 0), default, ""), new MarkerGuide(GuideKind.Along, new(0, 150), default, "")] };
        var left = MarkerGeometry.Slide(doc, m, [0], -1, 0);
        Assert.Equal(200, left.Placements[0].Offset.X, 0.03);
        Assert.Equal(150, MarkerGeometry.Slide(doc, left, [0], 0, -1).Placements[0].Offset.Y, 0.03);
        // Si se pone encima de la línea, se la salta: así se hace en AccuMark.
        var over = MarkerGeometry.Slide(doc, m with { Placements = [P(bar, 0, 100, 400)] }, [0], -1, 0);
        Assert.Equal(0, over.Placements[0].Offset.X, 0.03);
        Assert.Empty(MarkerGeometry.Issues(doc, over));
    }

    [Fact]
    public void Al_poner_la_linea_las_que_la_cruzan_van_a_la_bandeja()
    {
        var m = M(P(bar, 0, 0, 0), P(bar, 1, 300, 0), P(bar, 2, 100, 500));
        var (now, gone) = MarkerGeometry.WithGuide(doc, m, new MarkerGuide(GuideKind.Across, new(300, 0), default, "Tono 2"));
        Assert.Equal(1, gone);
        Assert.Equal([0, 1], now.Placements.Select(p => p.Instance.Copy)); // tocarla no es cruzarla
        Assert.Equal("Tono 2", now.Guides[0].Text);
        // A mano, entre dos puntos: solo ese trozo.
        (now, gone) = MarkerGeometry.WithGuide(doc, m, new MarkerGuide(GuideKind.Free, new(150, 400), new(150, 700), ""));
        Assert.Equal((1, 2), (gone, now.Placements.Count));
    }

    [Fact]
    public void Colocar_sola_respeta_las_lineas()
    {
        var m = M() with { Guides = [new MarkerGuide(GuideKind.Across, new(400, 0), default, ""), new MarkerGuide(GuideKind.Along, new(0, 350), default, "")] };
        var made = MarkerGeometry.PlaceAll(doc.CloneApart(), m, new AutoPlacing(TimeSpan.Zero)).Marker;
        Assert.Equal(18, made.Placements.Count);
        Assert.All(made.Placements, p =>
        {
            var (min, max) = Box(MarkerGeometry.PlacedShape(doc, made, p));
            Assert.True(max.X <= 400.05 || min.X >= 399.95, $"cruza la de 400: {min.X}–{max.X}");
            Assert.True(max.Y <= 350.05 || min.Y >= 349.95, $"cruza la de 350: {min.Y}–{max.Y}");
        });
    }

    [Theory]
    [InlineData(380)]
    [InlineData(60)]  // por debajo no cabe ninguna
    [InlineData(950)] // por encima, tampoco
    public void Al_bajar_piezas_no_se_ponen_encima_de_las_lineas(double along)
    {
        var m = M() with { Guides = [new MarkerGuide(GuideKind.Across, new(400, 0), default, ""), new MarkerGuide(GuideKind.Along, new(0, along), default, "")] };
        var laid = MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m));
        Assert.Equal(18, laid.Placements.Count);
        Assert.Empty(MarkerGeometry.Issues(doc, laid));
        Assert.All(m.Guides, g => Assert.Equal(0, MarkerGeometry.WithGuide(doc, laid with { Guides = [] }, g).Gone));
    }

    [Fact]
    public void Por_donde_se_propone_la_linea()
    {
        var m = M(P(bar, 0, 0, 0), P(bar, 1, 310, 0));
        Assert.Equal(610, MarkerGeometry.GuideAt(doc, m, GuideKind.Across), 6); // al final de lo que hay
        Assert.Equal(500, MarkerGeometry.GuideAt(doc, m, GuideKind.Along), 6);  // por la mitad
        var halved = m with { Guides = [new MarkerGuide(GuideKind.Along, new(0, 500), default, "")] };
        Assert.Equal(250, MarkerGeometry.GuideAt(doc, halved, GuideKind.Along), 6); // y otra vez por la mitad
    }

    // ---------- Hueco por lado ----------

    private Markers.Marker Sided(bool cut, params Placement[] placements) => M(placements) with
    {
        Limits = new Dictionary<int, PieceLimits> { [bar] = new() { Sides = new SideGaps(20, 5, 0, 10, cut) } },
    };

    [Fact]
    public void El_hueco_de_cada_lado_se_respeta_y_gira_con_la_pieza()
    {
        // 20 al principio, 5 al final, 0 abajo, 10 arriba.
        var m = Sided(false, P(bar, 0, 0, 0), P(bar, 1, 600, 0));
        Assert.Equal(325, MarkerGeometry.Slide(doc, m, [1], -1, 0).Placements[1].Offset.X, 0.03);
        // Con media vuelta, el principio queda a la derecha: 5 + 5.
        m = Sided(false, P(bar, 0, 0, 0), P(bar, 1, 600, 0, turned: true));
        Assert.Equal(310, MarkerGeometry.Slide(doc, m, [1], -1, 0).Placements[1].Offset.X, 0.03);
        m = Sided(false, P(bar, 0, 0, 0), P(bar, 1, 0, 600));
        Assert.Equal(110, MarkerGeometry.Slide(doc, m, [1], 0, -1).Placements[1].Offset.Y, 0.03);
        // Al borde de la tela no le hace falta.
        Assert.Equal(0, MarkerGeometry.Slide(doc, Sided(false, P(bar, 0, 80, 60)), [0], -1, 0).Placements[0].Offset.X, 0.03);
    }

    [Fact]
    public void Si_otra_entra_en_su_hueco_sale_en_rojo()
    {
        Assert.Contains("hueco", MarkerGeometry.Issues(doc, Sided(false, P(bar, 0, 0, 0), P(bar, 1, 310, 0)))[1]);
        Assert.Empty(MarkerGeometry.Issues(doc, Sided(false, P(bar, 0, 0, 0), P(bar, 1, 325, 0))));
        var m = Sided(false);
        Assert.Empty(MarkerGeometry.Issues(doc, MarkerGeometry.PlaceAll(doc.CloneApart(), m, new AutoPlacing(TimeSpan.Zero)).Marker));
        Assert.Empty(MarkerGeometry.Issues(doc, MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m))));
    }

    [Fact]
    public void Cortada_en_bloque_el_contorno_es_el_agrandado()
    {
        var m = Sided(true, P(bar, 0, 0, 0));
        var (min, max) = Box(MarkerGeometry.PlacedShape(doc, m, m.Placements[0]));
        Assert.Equal((0.0, 0.0, 325.0, 110.0), (min.X, min.Y, max.X, max.Y));
        // Y dentro sigue estando la pieza de verdad, en su sitio.
        var own = MarkerGeometry.PlacedPaths(doc, m, m.Placements[0]).Single(p => p.Kind == PlotKind.Internal && p.Closed);
        var (a, b) = Box(own.Points);
        Assert.Equal((20.0, 0.0, 320.0, 100.0), (a.X, a.Y, b.X, b.Y));
        // El hueco solo guarda el sitio: el contorno no cambia.
        m = Sided(false, P(bar, 0, 0, 0));
        Assert.Equal(300, Box(MarkerGeometry.PlacedShape(doc, m, m.Placements[0])).Max.X, 6);
        Assert.Equal(325, Box(MarkerGeometry.SpaceOf(doc, m, m.Placements[0])!).Max.X - Box(MarkerGeometry.SpaceOf(doc, m, m.Placements[0])!).Min.X, 6);
        Assert.Null(MarkerGeometry.SpaceOf(doc, M(P(bar, 0, 0, 0)), P(bar, 0, 0, 0)));
    }

    [Fact]
    public void Agrandar_un_contorno_con_entrantes()
    {
        // Una U: con 30 a cada lado, el hueco de en medio (50) se cierra del todo por dentro, pero no por arriba… porque arriba no crece.
        Vec2[] u = [new(0, 0), new(250, 0), new(250, 200), new(150, 200), new(150, 100), new(100, 100), new(100, 200), new(0, 200)];
        var narrow = Polygon.Expanded(u, 10, 10, 0, 0);
        Assert.Equal((-10.0, 0.0, 260.0, 200.0), Four(Box(narrow)));
        Assert.Equal(270 * 200 - 30 * 100, Polygon.SignedArea(narrow), 3);
        var closed = Polygon.Expanded(u, 30, 30, 0, 0);
        Assert.Equal(310 * 200, Polygon.SignedArea(closed), 3);
        // Un triángulo: por cada lado, lo suyo.
        Vec2[] triangle = [new(0, 0), new(100, 0), new(0, 100)];
        var grown = Polygon.Expanded(triangle, 5, 10, 3, 7);
        Assert.Equal((-5.0, -3.0, 110.0, 107.0), Four(Box(grown)));
        Assert.Equal(5000 + 15 * 100 + 10 * 100 + 15 * 10, Polygon.SignedArea(grown), 3);
        Assert.Equal(u, Polygon.Expanded(u, 0, 0, 0, 0));

        static (double, double, double, double) Four((Vec2 Min, Vec2 Max) b) => (Math.Round(b.Min.X, 6), Math.Round(b.Min.Y, 6), Math.Round(b.Max.X, 6), Math.Round(b.Max.Y, 6));
    }

    [Fact]
    public void Agrandar_cualquier_contorno_da_uno_limpio_que_lo_contiene()
    {
        var random = new Random(4);
        for (var n = 0; n < 60; n++)
        {
            var count = random.Next(5, 60);
            Vec2[] star = [.. Enumerable.Range(0, count).Select(i => new Vec2(Math.Cos(i * Math.Tau / count), Math.Sin(i * Math.Tau / count)) * (60 + 140 * random.NextDouble()))];
            var (l, r, b, t) = (random.NextDouble() * 40, random.NextDouble() * 40, random.NextDouble() * 40, random.NextDouble() * 40);
            var grown = Polygon.Expanded(star, l, r, b, t);
            Assert.True(Polygon.SignedArea(grown) > Polygon.SignedArea(star));
            // Cada punto corrido hacia cualquier esquina del hueco queda dentro o en el borde.
            foreach (var v in star)
                foreach (var c in new[] { new Vec2(-l, -b), new Vec2(r, -b), new Vec2(r, t), new Vec2(-l, t) })
                    Assert.True(Polygon.Contains(grown, v + c * 0.999) || Polyline.Closest([.. grown, grown[0]], v + c).Distance < 0.2, $"{n}: {v + c}");
            var (min, max) = (Box(star), Box(grown));
            Assert.Equal(min.Min.X - l, max.Min.X, 6);
            Assert.Equal(min.Max.Y + t, max.Max.Y, 6);
        }
    }

    // ---------- Tela que encoge ----------

    [Fact]
    public void Si_la_tela_encoge_las_piezas_se_cortan_mas_grandes()
    {
        // El ejemplo del manual: con un 25 % en los dos sentidos, la pieza se divide entre 0,75.
        var m = M(P(bar, 0, 0, 0)) with { Settings = MarkerSettings.Default with { ShrinkLengthPct = 25, ShrinkWidthPct = 25 } };
        var (_, max) = Box(MarkerGeometry.PlacedShape(doc, m, m.Placements[0]));
        Assert.Equal((400.0, 133.333), (Math.Round(max.X, 3), Math.Round(max.Y, 3)));
        // Y si da de sí un 10 % a lo largo, más pequeña.
        m = m with { Settings = MarkerSettings.Default with { ShrinkLengthPct = -10 } };
        (_, max) = Box(MarkerGeometry.PlacedShape(doc, m, m.Placements[0]));
        Assert.Equal((272.727, 100.0), (Math.Round(max.X, 3), Math.Round(max.Y, 3)));
        Assert.Equal(272.727, MarkerGeometry.Length(doc, m), 3);
    }

    [Fact]
    public void Lo_que_encoge_va_con_la_tela_aunque_se_gire_la_pieza()
    {
        var m = M(P(bar, 0, 0, 0, tilt: 90)) with { Settings = MarkerSettings.Default with { ShrinkLengthPct = 20, MaxTiltDeg = 90 } };
        var (_, max) = Box(MarkerGeometry.PlacedShape(doc, m, m.Placements[0]));
        Assert.Equal((125.0, 300.0), (Math.Round(max.X, 3), Math.Round(max.Y, 3)));
        // Lo de dentro va con ella.
        Assert.All(MarkerGeometry.PlacedPaths(doc, m, m.Placements[0]).SelectMany(p => p.Points), v => Assert.InRange(v.X, -0.01, 125.01));
        Assert.NotNull((MarkerSettings.Default with { ShrinkLengthPct = 80 }).Validate(1000));
    }

    // ---------- Retocar una pieza en la marcada ----------

    [Fact]
    public void Un_arreglo_en_una_sola_pieza_de_la_marcada()
    {
        var end = doc.Points.Where(p => p.Position.X == 300 && p.Position.Y <= 100).ToDictionary(p => p.Id, _ => new Vec2(1, 0));
        stack.Execute(new SetSpecialSizesCommand([new Alteration("Largo", end)], []));
        var m = M(P(bar, 0, 0, 0), P(bar, 1, 400, 0), P(wedge, 0, 0, 300));
        var now = MarkerGeometry.Retouched(doc, m, [0], "Largo", 25);
        Assert.Equal((325.0, 300.0), (Wide(now, 0), Wide(now, 1)));
        Assert.Equal(300, Wide(MarkerGeometry.Retouched(doc, now, [0], "Largo", 0), 0)); // a cero, como estaba
        Assert.Contains("no mueve", Assert.Throws<ArgumentException>(() => MarkerGeometry.Retouched(doc, m, [2], "Largo", 25)).Message);
        Assert.Throws<ArgumentException>(() => MarkerGeometry.Retouched(doc, m, [0], "Otro", 25));
        // El patrón no cambia, y se guarda.
        Assert.Equal(300, doc.PieceCutLine(doc.PieceOf(bar)).Max(v => v.X));
        stack.Execute(new SetMarkerCommand(now, "Retocar"));
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Marker, opened.Marker);
        Assert.Equal(325, MarkerGeometry.PlacedShape(opened, opened.Marker, opened.Marker.Placements[0]).Max(v => v.X), 6);

        double Wide(Markers.Marker x, int i) => Math.Round(Box(MarkerGeometry.PlacedShape(doc, x, x.Placements[i])) is var b ? b.Max.X - b.Min.X : 0, 6);
    }

    // ---------- Qué se escribe ----------

    private IReadOnlyList<string> Written(Markers.Marker m, MarkerPlot plot) => [.. MarkerPlotting.Build(doc, m, plot, new DateTime(2026, 12, 24)).Texts.Select(t => t.Text)];

    [Fact]
    public void Se_elige_que_se_escribe_en_cada_pieza()
    {
        stack.Execute(InfoEdits.Piece(doc, bar, InfoEdits.ReadPiece(doc, bar) with { Category = "Delantero", Description = "Con vista" })!);
        var m = M(P(bar, 0, 0, 0), P(wedge, 0, 0, 200), P(wedge, 1, 0, 400, flipped: true), P(bar, 1, 400, 0));
        var plot = MarkerPlot.Default with { Info = false };
        Assert.Equal(["Delantero", "Talla 40"], Written(m, plot).Take(2)); // como hasta ahora
        plot = plot with { Data = MarkerData.Size | MarkerData.Garment | MarkerData.Side | MarkerData.Text, Text = "Muestra" };
        Assert.Equal(["Talla 40", "Prenda 1", "Muestra", "Talla 40", "Prenda 1", "Derecha", "Muestra", "Talla 40", "Prenda 1", "Izquierda", "Muestra", "Talla 40", "Prenda 2", "Muestra"], Written(m, plot));
        plot = plot with { Data = MarkerData.Garment | MarkerData.Side, FirstGarment = "C", DrawnIsLeft = true };
        Assert.Equal(["Prenda C", "Prenda C", "Izquierda", "Prenda C", "Derecha", "Prenda D"], Written(m, plot));
        plot = plot with { Data = MarkerData.Model | MarkerData.Category | MarkerData.Description };
        Assert.Equal(["REF", "Delantero", "Con vista"], Written(m, plot).Take(3));
        Assert.Empty(Written(m, plot with { Data = MarkerData.None }));
    }

    [Fact]
    public void Una_categoria_puede_llevar_otra_cosa()
    {
        stack.Execute(InfoEdits.Piece(doc, wedge, InfoEdits.ReadPiece(doc, wedge) with { Category = "Manga", Description = "" })!);
        var m = M(P(bar, 0, 0, 0), P(wedge, 0, 0, 200));
        var plot = MarkerPlot.Default with { Info = false, ByCategory = [new CategoryData("manga", MarkerData.Size)] };
        Assert.Equal(["Delantero", "Talla 40", "Talla 40"], Written(m, plot));
    }

    [Theory]
    [InlineData("1", 0, "1")]
    [InlineData("100", 3, "103")]
    [InlineData("A", 25, "Z")]
    [InlineData("A", 26, "AA")]
    [InlineData("y", 2, "AA")]
    [InlineData("", 1, "2")]
    [InlineData("¿?", 1, "2")]
    public void El_numero_de_prenda_va_seguido(string first, int index, string code) => Assert.Equal(code, MarkerPlotting.GarmentCode(first, index));

    [Fact]
    public void Con_la_tela_en_dos_hojas_cada_pieza_es_de_dos_prendas()
    {
        var m = M(P(bar, 1, 0, 0), P(wedge, 1, 0, 200)) with { Settings = MarkerSettings.Default with { Spread = FabricSpread.FaceToFace } };
        var plot = MarkerPlot.Default with { Info = false, Data = MarkerData.Garment | MarkerData.Side };
        // La suelta sale dos veces, de la 3.ª y la 4.ª prenda; del par salen las dos de la 2.ª.
        Assert.Equal(["Prendas 3 y 4", "Prenda 2", "Derecha e izquierda"], Written(m, plot));
    }

    [Fact]
    public void Las_lineas_de_guia_salen_en_el_plotter_con_su_texto()
    {
        var m = M(P(bar, 0, 0, 0)) with { Guides = [new MarkerGuide(GuideKind.Across, new(200, 0), default, "Tono 2"), new MarkerGuide(GuideKind.Free, new(10, 200), new(250, 400), "")] };
        var sheet = MarkerPlotting.Build(doc, m, MarkerPlot.Default with { Info = false }, DateTime.Today);
        Assert.Equal(2, sheet.Paths.Count(p => p.Kind == PlotKind.Guide));
        Assert.Contains(sheet.Texts, t => t.Text == "Tono 2");
        Assert.DoesNotContain(MarkerPlotting.Build(doc, m, MarkerPlot.Default with { Guides = false }, DateTime.Today).Paths, p => p.Kind == PlotKind.Guide);
        // La que cae más allá de las piezas no gasta papel.
        var far = m with { Guides = [new MarkerGuide(GuideKind.Across, new(900, 0), default, "Lejos"), new MarkerGuide(GuideKind.Free, new(200, 500), new(900, 500), "")] };
        Assert.Equal(300, MarkerPlotting.Build(doc, far, MarkerPlot.Default with { Info = false }, DateTime.Today).Bounds.Max.X, 6);
    }

    // ---------- Medir ----------

    [Fact]
    public void Medir_engancha_a_las_esquinas_a_los_bordes_y_a_la_tela()
    {
        var m = M(P(bar, 0, 0, 0), P(bar, 1, 420, 300)) with { Guides = [new MarkerGuide(GuideKind.Across, new(800, 0), default, "")] };
        Assert.Equal(new Vec2(300, 100), MarkerGeometry.SnapPoint(doc, m, new(304, 97), 8));
        Assert.Equal(new Vec2(150, 100), MarkerGeometry.SnapPoint(doc, m, new(150, 104), 8));
        Assert.Equal(new Vec2(500, 1000), MarkerGeometry.SnapPoint(doc, m, new(500, 996), 8));
        Assert.Equal(new Vec2(800, 650), MarkerGeometry.SnapPoint(doc, m, new(797, 650), 8));
        Assert.Equal(new Vec2(350, 220), MarkerGeometry.SnapPoint(doc, m, new(350, 220), 8)); // en la tela, donde se pincha
        var (distance, from, to) = MarkerGeometry.Between(doc, m, 0, 1);
        Assert.Equal(new Vec2(120, 200).Length, distance, 6);
        Assert.Equal((new Vec2(300, 100), new Vec2(420, 300)), (from, to));
    }

    // ---------- Se guarda ----------

    [Fact]
    public void Todo_se_guarda_y_se_abre()
    {
        var m = Sided(true, P(bar, 0, 0, 0)) with
        {
            Settings = MarkerSettings.Default with { ShrinkLengthPct = 3, ShrinkWidthPct = -1.5 },
            Guides = [new MarkerGuide(GuideKind.Across, new(200, 0), default, "Tono 2"), new MarkerGuide(GuideKind.Free, new(10, 200), new(250, 400), "")],
        };
        stack.Execute(new SetMarkerCommand(m, "Guardar"));
        Assert.Equal(doc.Marker, GbcSerializer.Deserialize(GbcSerializer.Serialize(doc)).Marker);
        Assert.NotEqual(doc.Marker, doc.Marker with { Guides = [] });
        Assert.NotNull((m with { Guides = [new MarkerGuide(GuideKind.Free, new(1, 1), new(1, 1), "")] }).Validate());
        Assert.NotNull((m with { Guides = [new MarkerGuide(GuideKind.Across, new(1, 1), default, new string('x', 21))] }).Validate());
        Assert.NotNull(new PieceLimits { Sides = new SideGaps(-1, 0, 0, 0, false) }.Validate());
    }
}
