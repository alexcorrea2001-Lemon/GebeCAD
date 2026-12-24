using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.43: cómo se tiende la tela, el sentido de las prendas, los permisos de cada pieza y casar rayas y cuadros.</summary>
public class MarkerSpreadTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front; // 300 a lo largo × 100, con un pico: no es simétrica
    private readonly int back;  // 300 × 160, simétrica, con su lomo a media altura
    private readonly int level; // línea de dentro del delantero, a través del hilo, a 200 del principio
    private readonly int fold;

    public MarkerSpreadTests()
    {
        stack = new UndoStack(doc);
        var shape = Draw([new(0, 0), new(300, 0), new(300, 60), new(0, 100)]);
        level = Lines([new(200, 0), new(200, 70)], [[0, 1]])[0];
        stack.Execute(PieceEdits.CreateTrace(doc, shape, [level], null, 0, "Delantero"));
        front = doc.Pieces[^1].Id;
        shape = Draw([new(0, 580), new(300, 580), new(300, 660), new(0, 660)]);
        fold = shape[0];
        stack.Execute(PieceEdits.CreateTrace(doc, shape, [], fold, 0, "Espalda"));
        back = doc.Pieces[^1].Id;
        stack.Execute(new SetModelCommand(new GarmentModel("R", "", [new Fabric("Principal", 1000, 10)], new Dictionary<int, PieceCut>
        {
            [front] = new("Principal", 2, true, null), [back] = new("Principal", 1, false, null),
        }, [])));
    }

    private IReadOnlyList<int> Lines(Vec2[] points, int[][] lines)
    {
        var draw = AddGeometryCommand.WithCorners(points, [.. lines.Select(l => (LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)Array.Empty<int>()))], "Líneas");
        stack.Execute(draw);
        return draw.CreatedLineIds;
    }

    private IReadOnlyList<int> Draw(Vec2[] corners) => Lines(corners, [.. corners.Select((_, i) => new[] { i, (i + 1) % corners.Length })]);

    private static MarkerInstance I(int piece, int copy = 0, int size = 2) => new(piece, size, copy);

    private Markers.Marker M(MarkerSettings settings, params Placement[] placements) =>
        doc.Marker with { FabricWidthMm = 1000, SizeQuantities = [0, 0, 2, 0, 0], Settings = settings, Placements = placements };

    private static MarkerSettings On(FabricSpread spread) => MarkerSettings.Default with { Spread = spread };

    private static Placement P(MarkerInstance i, double x, double y) => new(i, new Vec2(x, y), false, false);

    private int Count(Markers.Marker m, int piece) => MarkerGeometry.RequiredInstances(doc, m).Count(i => i.PieceId == piece);

    // ---------- Tendido ----------

    /// <summary>Con la tela en dos hojas, de cada pieza colocada salen dos: el par sale solo y la espalda vale para dos prendas.</summary>
    [Theory]
    [InlineData(FabricSpread.Open, 4, 2)]
    [InlineData(FabricSpread.FaceToFace, 2, 1)]
    [InlineData(FabricSpread.Folded, 2, 1)]
    [InlineData(FabricSpread.Tubular, 2, 1)]
    public void Cuantas_se_colocan_segun_el_tendido(FabricSpread spread, int fronts, int backs)
    {
        var m = M(On(spread));
        Assert.Equal(fronts, Count(m, front));
        Assert.Equal(backs, Count(m, back));
        Assert.Equal(4, Count(m with { Settings = m.Options with { Doubled = false } }, front));
        Assert.Equal(spread == FabricSpread.Open, MarkerGeometry.StartsFlipped(doc, m, I(front, 1)));
    }

    /// <summary>Una pieza suelta que no es simétrica sale una del derecho y otra del revés: hay que colocarlas todas, y se dice.</summary>
    [Fact]
    public void La_que_no_es_simetrica_no_se_comparte()
    {
        stack.Execute(new SetModelCommand(doc.Model.WithCut(front, new PieceCut("Principal", 1, false, null))));
        var m = M(On(FabricSpread.FaceToFace) with { FlipAllowed = false });
        Assert.Equal(2, Count(m, front));
        Assert.Contains(MarkerGeometry.Stats(doc, m).Warnings, w => w.Contains("Delantero"));
        // Si la tela es igual por las dos caras, la del revés también vale.
        Assert.Equal(1, Count(m with { Settings = m.Options with { FlipAllowed = true } }, front));
    }

    [Fact]
    public void Doblada_a_lo_largo_queda_la_mitad_del_ancho_y_el_doblez_abajo()
    {
        var m = M(On(FabricSpread.Folded) with { SelvedgeMm = 20 }, P(I(front), 0, 0));
        Assert.Equal(500, m.LayWidthMm);
        Assert.Empty(MarkerGeometry.Issues(doc, m)); // abajo es doblez: sin resguardo
        Assert.Contains("orillo", MarkerGeometry.Issues(doc, m with { Placements = [P(I(front), 0, 400)] })[0]);
        Assert.Equal(380, MarkerGeometry.Slide(doc, m, [0], 0, 1).Placements[0].Offset.Y, 0.02);
        Assert.Equal(24000.0 / (300 * 500) * 100, MarkerGeometry.EfficiencyPercent(doc, m), 6);
    }

    [Fact]
    public void Capas_y_tela_con_la_tela_enfrentada()
    {
        var m = M(On(FabricSpread.FaceToFace), P(I(front), 0, 0));
        stack.Execute(new SetMarkerCommand(m, "M"));
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Quantities = new Dictionary<string, int> { ["40"] = 10 } }));
        // Dos prendas por cada dos hojas: 5 pares de hojas.
        var s = MarkerGeometry.Stats(doc, doc.Marker);
        Assert.Equal(10, s.Plies);
        Assert.Equal(3000, s.TotalFabricMm!.Value, 6);
        s = MarkerGeometry.Stats(doc, doc.Marker with { Settings = On(FabricSpread.Tubular) });
        Assert.Equal(5, s.Plies);
        Assert.Equal(1500, s.TotalFabricMm!.Value, 6);
    }

    [Fact]
    public void El_costo_cuenta_las_dos_hojas()
    {
        var m = M(On(FabricSpread.FaceToFace));
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "M"));
        var length = MarkerGeometry.Length(doc, doc.Marker);
        var open = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc)).Fabrics[0];
        Assert.Equal((CostSource.Marker, 2), (open.Source, open.Plies));
        Assert.Equal(2 * length, open.LengthMm, 6);
        // Piezas de dos prendas: cuatro delanteros y dos espaldas en dos hojas.
        Assert.Equal(100 - (4 * 24000 + 2 * 48000) / (2 * length * 1000) * 100, open.WastePct, 6);
        stack.Execute(new SetMarkerCommand(doc.Marker with { Settings = On(FabricSpread.Tubular) }, "M"));
        var tube = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc)).Fabrics[0];
        Assert.Equal(length, tube.LengthMm, 6);
        Assert.Equal(open.WastePct, tube.WastePct, 6);
    }

    /// <summary>Una zona mala lejos no hace dejar vacía toda la tela que hay antes: se rodea.</summary>
    [Fact]
    public void Bajar_todas_rodea_las_zonas_malas()
    {
        var m = M(MarkerSettings.Default) with { Flaws = [new FabricFlaw(new Vec2(100, 120), new Vec2(200, 300)), new FabricFlaw(new Vec2(3000, 0), new Vec2(3100, 900))] };
        var all = MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m));
        Assert.Empty(MarkerGeometry.Unplaced(doc, all));
        Assert.Empty(MarkerGeometry.Issues(doc, all));
        Assert.True(MarkerGeometry.Length(doc, all) < 3000);
        // De orillo a orillo: no hay más remedio que ponerse detrás.
        m = M(MarkerSettings.Default) with { Flaws = [new FabricFlaw(new Vec2(50, 0), new Vec2(80, 1000))] };
        all = MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m));
        Assert.Empty(MarkerGeometry.Issues(doc, all));
    }

    // ---------- En el doblez ----------

    /// <summary>La tela doblada a lo largo solo tiene doblez abajo: con media vuelta, la pieza sigue en él, aunque la tela no se pueda voltear.</summary>
    [Fact]
    public void Media_pieza_con_media_vuelta_sigue_en_el_doblez()
    {
        var m = MarkerGeometry.Folded(doc, M(On(FabricSpread.Folded) with { FlipAllowed = false }, P(I(back), 40, 200)), [0]);
        var turned = MarkerGeometry.Turned(doc, m, [0], 180);
        Assert.True(turned.Placements[0].Rotated180);
        Assert.Equal(0, MarkerGeometry.PlacedShape(doc, doc.Marker, turned.Placements[0]).Min(v => v.Y), 6);
        Assert.Empty(MarkerGeometry.Issues(doc, turned));
    }

    [Fact]
    public void Varias_a_la_vez_en_el_doblez_no_se_montan()
    {
        var m = M(On(FabricSpread.Folded) with { GapMm = 5 }, P(I(back), 40, 0), P(I(back, 1), 40, 200), P(I(front), 380, 0));
        var folded = MarkerGeometry.Folded(doc, m, [0, 1]);
        Assert.All(folded.Placements.Take(2), p => Assert.True(p.Folded));
        Assert.Empty(MarkerGeometry.Issues(doc, folded));
        Assert.Equal(40, folded.Placements[0].Offset.X, 6);
    }

    [Fact]
    public void Media_pieza_en_el_doblez()
    {
        var m = M(On(FabricSpread.Folded), P(I(back), 40, 200));
        Assert.True(MarkerGeometry.CanFold(doc, m, I(back)));
        Assert.False(MarkerGeometry.CanFold(doc, m, I(front))); // no tiene línea de lomo
        Assert.False(MarkerGeometry.CanFold(doc, M(MarkerSettings.Default), I(back))); // la tela no está doblada
        var folded = MarkerGeometry.Folded(doc, m, [0]);
        var p = folded.Placements[0];
        Assert.True(p.Folded);
        var shape = MarkerGeometry.PlacedShape(doc, doc.Marker, p);
        Assert.Equal((0.0, 80.0), (shape.Min(v => v.Y), Math.Round(shape.Max(v => v.Y), 6)));
        Assert.Equal(40, shape.Min(v => v.X), 6);
        Assert.Empty(MarkerGeometry.Issues(doc, folded));
        // De una doblada sale una: para dos prendas hacen falta dos.
        Assert.Equal(2, Count(folded, back));
        Assert.Contains("doblez", MarkerGeometry.Issues(doc, folded with { Placements = [p with { Offset = new Vec2(40, 100) }] })[0]);
        // Al arrimarla no se separa del doblez.
        Assert.Equal(0, MarkerGeometry.Slide(doc, folded, [0], -1, 1).Placements[0].Offset.Y, 6);
        Assert.False(MarkerGeometry.Folded(doc, folded, [0]).Placements[0].Folded);
        Assert.Throws<ArgumentException>(() => MarkerGeometry.Folded(doc, M(On(FabricSpread.Folded), P(I(front), 0, 0)), [0]));
    }

    [Fact]
    public void En_tubular_el_otro_doblez_es_el_de_arriba()
    {
        var m = MarkerGeometry.Folded(doc, M(On(FabricSpread.Tubular), P(I(back), 0, 0)), [0]);
        var up = MarkerGeometry.Flipped(doc, m, [0]);
        Assert.Equal(1000, MarkerGeometry.PlacedShape(doc, doc.Marker, up.Placements[0]).Max(v => v.Y), 6);
        Assert.Empty(MarkerGeometry.Issues(doc, up));
    }

    // ---------- Sentido de las prendas y permisos ----------

    [Fact]
    public void Sentido_de_las_prendas()
    {
        var one = MarkerSettings.Default with { Rotate180Allowed = false };
        var m = M(one) with { SizeQuantities = [0, 2, 1, 0, 0] };
        bool Turned(Markers.Marker x, int size, int copy) => MarkerGeometry.StartsRotated(doc, x, I(back, copy, size));
        Assert.False(Turned(m, 1, 1));
        var alternate = m with { Settings = one with { Bundling = Bundling.AlternateGarments } };
        Assert.Equal([false, true, false], new[] { Turned(alternate, 1, 0), Turned(alternate, 1, 1), Turned(alternate, 2, 0) });
        var sizes = m with { Settings = one with { Bundling = Bundling.AlternateSizes } };
        Assert.Equal([false, false, true], new[] { Turned(sizes, 1, 0), Turned(sizes, 1, 1), Turned(sizes, 2, 0) });
        // Bajan ya en su sentido, y lo que se señala es ir al contrario que su prenda.
        var down = MarkerGeometry.LaidOut(doc, alternate, MarkerGeometry.Unplaced(doc, alternate));
        Assert.Contains(down.Placements, p => p.Rotated180);
        Assert.Empty(MarkerGeometry.Issues(doc, down));
        var wrong = down with { Placements = [.. down.Placements.Select((p, i) => i == 0 ? p with { Rotated180 = !p.Rotated180 } : p)] };
        Assert.Contains("prenda", MarkerGeometry.Issues(doc, wrong)[0]);
    }

    [Fact]
    public void Permisos_de_cada_pieza()
    {
        var m = M(MarkerSettings.Default with { Rotate180Allowed = false }, P(I(front), 0, 0) with { Rotated180 = true }, P(I(back), 0, 200) with { Rotated180 = true, TiltDeg = 0 }) with
        {
            Limits = new Dictionary<int, PieceLimits> { [front] = new() { HalfTurn = true, Flip = false, MaxTiltDeg = 3 } },
        };
        Assert.Equal([1], MarkerGeometry.Problems(doc, m));
        Assert.Contains("voltear", MarkerGeometry.Issues(doc, m with { Placements = [P(I(front), 0, 0) with { Flipped = true }] })[0]);
        Assert.Empty(MarkerGeometry.Issues(doc, m with { Placements = [P(I(front), 0, 0) with { TiltDeg = 3 }] }));
        Assert.Single(MarkerGeometry.Issues(doc, m with { Placements = [P(I(back), 0, 0) with { TiltDeg = 3 }] }));
        Assert.NotNull((m with { Limits = new Dictionary<int, PieceLimits> { [front] = new() { ExtraGapMm = -1 } } }).Validate());
    }

    [Fact]
    public void Hueco_extra_alrededor_de_una_pieza()
    {
        var m = M(MarkerSettings.Default with { GapMm = 2 }, P(I(front), 0, 0), P(I(back), 500, 0), P(I(front, 1), 500, 400), P(I(front, 2), 0, 400)) with
        {
            Limits = new Dictionary<int, PieceLimits> { [back] = new() { ExtraGapMm = 6 } },
        };
        var slid = MarkerGeometry.Slide(doc, m, [1, 2], -1, 0);
        Assert.Equal(308, slid.Placements[1].Offset.X, 0.02);
        Assert.Equal(302, slid.Placements[2].Offset.X, 0.02);
        Assert.Contains("cerca", MarkerGeometry.Issues(doc, m with { Placements = [P(I(front), 0, 0), P(I(back), 305, 0)] })[0]);
        // Y a mano, para una sola vez: dejar 1 cm, o montarlas 1 cm.
        Assert.Equal(318, MarkerGeometry.Slide(doc, m, [1], -1, 0, leaveMm: 10).Placements[1].Offset.X, 0.02);
        Assert.Equal(298, MarkerGeometry.Slide(doc, m, [1], -1, 0, leaveMm: -10).Placements[1].Offset.X, 0.02);
    }

    // ---------- Casar rayas y cuadros ----------

    private void Match(MatchKind kind, params MatchLine[] lines) =>
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Match = kind, MatchLines = lines }));

    private static readonly FabricPattern Across = new(0, 0, 70, 15); // rayas a través cada 7 cm, la primera a 1,5

    [Fact]
    public void Al_arrimar_la_linea_de_casado_cae_en_la_raya()
    {
        Match(MatchKind.Stripes, new MatchLine(front, level));
        var m = M(MarkerSettings.Default with { Pattern = Across }, P(I(front), 900, 0), P(I(front, 1), 1500, 0));
        var slid = MarkerGeometry.Slide(doc, m, [0, 1], -1, 0);
        // La línea va a 200 de su principio: el primer sitio que cae en 15, 85, 155, 225… es 225 (x = 25).
        Assert.Equal(25, slid.Placements[0].Offset.X, 0.02);
        // La segunda, desde 325: su línea a 525, y la siguiente raya está en 575.
        Assert.Equal(375, slid.Placements[1].Offset.X, 0.02);
        Assert.Empty(MarkerGeometry.Issues(doc, slid));
        Assert.Contains("casa", MarkerGeometry.Issues(doc, m with { Placements = [P(I(front), 30, 0)] })[0]);
        // Sin raya en la tela no hay nada que casar.
        Assert.Equal(0, MarkerGeometry.Slide(doc, m with { Settings = MarkerSettings.Default }, [0], -1, 0).Placements[0].Offset.X, 0.02);
    }

    [Fact]
    public void Raya_a_lo_largo_se_coloca_a_lo_ancho()
    {
        Match(MatchKind.Plaid, new MatchLine(back, fold));
        // La línea de la espalda va a 80 de su borde de abajo; rayas a lo largo cada 50, la primera a 10.
        var m = M(MarkerSettings.Default with { Pattern = new FabricPattern(50, 10, 0, 0) }, P(I(back), 300, 47));
        var slid = MarkerGeometry.Slide(doc, m, [0], -1, 0).Placements[0];
        Assert.Equal((0.0, 30.0), (Math.Round(slid.Offset.X, 2), Math.Round(slid.Offset.Y, 2))); // 110, la más cercana a 127
        Assert.Equal(30, MarkerGeometry.Slide(doc, m, [0], 0, -1).Placements[0].Offset.Y, 0.02);
        // Al soltarla sin arrimar, al sitio más cercano que casa.
        Assert.Equal(30, MarkerGeometry.Snapped(doc, m, [m.Placements[0]], [])[0].Offset.Y, 0.02);
    }

    /// <summary>Con número, las piezas de una prenda casan entre ellas, y la primera va donde quiera.</summary>
    [Fact]
    public void Casar_entre_piezas_de_la_misma_prenda()
    {
        Match(MatchKind.Stripes, new MatchLine(front, level, 2));
        var m = M(MarkerSettings.Default with { Pattern = Across }, P(I(front), 33, 0), P(I(front, 1), 900, 200), P(I(front, 2), 900, 400));
        Assert.Empty(MarkerGeometry.Issues(doc, m with { Placements = [m.Placements[0]] }));
        var slid = MarkerGeometry.Slide(doc, m, [1, 2], -1, 0);
        Assert.Equal(33, slid.Placements[1].Offset.X, 0.02); // misma prenda: igual que la primera
        Assert.Equal(0, slid.Placements[2].Offset.X, 0.02); // otra prenda: no tiene con quién casar
        Assert.Contains(1, MarkerGeometry.Problems(doc, m));
        Assert.DoesNotContain(2, MarkerGeometry.Problems(doc, m));
    }

    // ---------- Partir, alinear, repetir ----------

    [Fact]
    public void Partir_una_pieza_con_su_costura_y_volver_a_juntarla()
    {
        var m = M(MarkerSettings.Default, P(I(back), 100, 50));
        var split = MarkerGeometry.SplitPiece(doc, m, 0, across: true, 120, 10);
        Assert.Equal(2, split.Placements.Count);
        var (a, b) = (MarkerGeometry.PlacedShape(doc, doc.Marker, split.Placements[0]), MarkerGeometry.PlacedShape(doc, doc.Marker, split.Placements[1]));
        Assert.Equal((100.0, 230.0), (Math.Round(a.Min(v => v.X), 6), Math.Round(a.Max(v => v.X), 6))); // 12 cm y su costura
        Assert.Equal(190, b.Max(v => v.X) - b.Min(v => v.X), 6); // los 18 que quedan y la suya
        Assert.Equal(230, b.Min(v => v.X), 6);
        Assert.Empty(MarkerGeometry.Issues(doc, split));
        Assert.Null(split.Validate());
        var pending = MarkerGeometry.Unplaced(doc, split with { Placements = [split.Placements[0]] });
        Assert.Contains(split.Placements[1].Instance, pending);
        Assert.DoesNotContain(I(back), pending);
        stack.Execute(new SetMarkerCommand(split, "M"));
        Assert.Equal(split, GbcSerializer.Deserialize(GbcSerializer.Serialize(doc)).Marker);
        var joined = MarkerGeometry.JoinPiece(doc, split, 1);
        Assert.Empty(joined.Splits);
        Assert.Equal(m.Placements[0].Instance, Assert.Single(joined.Placements).Instance);
        Assert.Throws<ArgumentException>(() => MarkerGeometry.SplitPiece(doc, m, 0, true, 299, 10));
        // Lo de dentro de la pieza se reparte con ella.
        Assert.All(MarkerGeometry.PlacedPaths(doc, doc.Marker, split.Placements[0]).SelectMany(p => p.Points), v => Assert.True(v.X <= 230.001));
    }

    [Fact]
    public void Alinear_elegir_las_de_la_derecha_y_repetir()
    {
        var m = M(MarkerSettings.Default, P(I(front), 100, 150), P(I(back), 500, 120), P(I(front, 1), 900, 400));
        Assert.Equal(150, MarkerGeometry.Aligned(doc, m, [0, 1], 0, -1).Placements[1].Offset.Y, 6);
        Assert.Equal(90, MarkerGeometry.Aligned(doc, m, [0, 1], 0, 1).Placements[1].Offset.Y, 6);
        Assert.Equal(100, MarkerGeometry.Aligned(doc, m, [0, 1], -1, 0).Placements[1].Offset.X, 6);
        Assert.Equal([1, 2], MarkerGeometry.RightOf(doc, m, 0));
        var twice = MarkerGeometry.Repeated(doc, m with { Settings = MarkerSettings.Default with { Pattern = Across } });
        Assert.Equal([0, 0, 4, 0, 0], twice.SizeQuantities);
        Assert.Equal(6, twice.Placements.Count);
        Assert.Null(twice.Validate());
        Assert.Equal(0, Math.IEEERemainder(twice.Placements[3].Offset.X - 100, 70), 6); // la raya cae igual
        Assert.True(twice.Placements[3].Offset.X >= 1200);
        // Con una zona mala detrás, se corre hasta no pisarla.
        twice = MarkerGeometry.Repeated(doc, m with { Flaws = [new FabricFlaw(new Vec2(1400, 100), new Vec2(1600, 300))] });
        Assert.DoesNotContain("zona mala", string.Join("; ", MarkerGeometry.Issues(doc, twice).Values));
    }

    [Fact]
    public void Se_guarda_y_lo_de_antes_se_queda_como_estaba()
    {
        var settings = new MarkerSettings("M", 1, 2, FabricSpread.Folded, true, false, "Punto", null, null)
        {
            Doubled = false, Bundling = Bundling.AlternateSizes, Pattern = new FabricPattern(10, 1, 20, 2), MaxTiltDeg = 2,
        };
        Match(MatchKind.Plaid, new MatchLine(front, level, 3));
        stack.Execute(new SetMarkerCommand(M(settings, P(I(back), 0, 0) with { Folded = true }) with
        {
            Limits = new Dictionary<int, PieceLimits> { [back] = new() { HalfTurn = false, ExtraGapMm = 3 } },
        }, "M"));
        var text = GbcSerializer.Serialize(doc);
        var again = GbcSerializer.Deserialize(text);
        Assert.Equal(doc.Marker, again.Marker);
        Assert.Equal(3, again.Order!.MatchLines[0].Number);
        // Un tubular de antes contaba todas las piezas: sigue igual.
        var root = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        var s = root["markers"]![0]!["settings"]!.AsObject();
        foreach (var k in new[] { "spread", "doubled", "bundling", "pattern" }) s.Remove(k);
        s["tubular"] = true;
        root["formatVersion"] = 23;
        var old = GbcSerializer.Deserialize(root.ToJsonString()).Marker.Options;
        Assert.Equal((FabricSpread.Tubular, false), (old.Spread, old.Doubled));
    }

    [Fact]
    public void En_el_papel_sale_el_cuadro_y_como_se_tiende()
    {
        var m = M(On(FabricSpread.FaceToFace) with { Pattern = Across }, P(I(front), 0, 0));
        var sheet = MarkerPlotting.Build(doc, m, MarkerPlot.Default, new DateTime(2026, 12, 23));
        Assert.Contains(sheet.Texts, t => t.Text.Contains("enfrentada"));
        Assert.Equal([15.0, 85, 155, 225, 295], sheet.Paths.Where(p => p.Kind == PlotKind.Guide).Select(p => p.Points[0].X));
        Assert.DoesNotContain(MarkerPlotting.Build(doc, m, MarkerPlot.Default with { Pattern = false }, new DateTime(2026, 12, 23)).Paths, p => p.Kind == PlotKind.Guide);
    }
}
