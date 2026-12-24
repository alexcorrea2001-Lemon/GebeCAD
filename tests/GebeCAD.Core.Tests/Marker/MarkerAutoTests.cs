using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.44: la marcada se coloca sola y se compacta, sin saltarse ningún permiso.</summary>
public class MarkerAutoTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front, back, sleeve, collar;
    private readonly int level; // línea de dentro del delantero, a través del hilo
    private readonly int fold;

    /// <summary>Una blusa: delantero y espalda con sisa y escote, manga con su copa y cuello.</summary>
    public MarkerAutoTests()
    {
        stack = new UndoStack(doc);
        var armhole = Curve(new(420, 250), new(430, 190), new(560, 215), 8);
        var neck = Curve(new(640, 90), new(560, 80), new(560, 0), 6);
        level = Lines([new(100, 20), new(100, 220)], [[0, 1]])[0];
        front = Piece("Delantero", [new(0, 0), new(0, 250), .. armhole, .. neck], [level], null);
        var shape = Draw([.. new Vec2[] { new(0, 1000), new(620, 1000), new(640, 1090) }, .. Curve(new(560, 1215), new(430, 1190), new(420, 1250), 8), new(0, 1250)]);
        fold = shape[0];
        stack.Execute(PieceEdits.CreateTrace(doc, shape, [], fold, 0, "Espalda"));
        back = doc.Pieces[^1].Id;
        sleeve = Piece("Manga", [new(0, 2000), new(0, 2340), .. Curve(new(430, 2380), new(520, 2300), new(570, 2190), 8), .. Curve(new(570, 2180), new(520, 2080), new(430, 1960), 8)], [], null);
        collar = Piece("Cuello", [new(0, 3000), new(380, 3000), new(400, 3070), new(-20, 3070)], [], null);
        stack.Execute(new SetModelCommand(new GarmentModel("R", "", [new Fabric("Principal", 1500, 10)], new Dictionary<int, PieceCut>
        {
            [front] = new("Principal", 2, true, null), [back] = new("Principal", 1, false, null), [sleeve] = new("Principal", 2, true, null), [collar] = new("Principal", 2, false, null),
        }, [])));
    }

    private static Vec2[] Curve(Vec2 a, Vec2 middle, Vec2 b, int steps) =>
        [.. Enumerable.Range(0, steps + 1).Select(i => (double)i / steps).Select(t => a * ((1 - t) * (1 - t)) + middle * (2 * t * (1 - t)) + b * (t * t))];

    private IReadOnlyList<int> Lines(Vec2[] points, int[][] lines)
    {
        var draw = AddGeometryCommand.WithCorners(points, [.. lines.Select(l => (LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)Array.Empty<int>()))], "Líneas");
        stack.Execute(draw);
        return draw.CreatedLineIds;
    }

    private IReadOnlyList<int> Draw(Vec2[] corners) => Lines(corners, [.. corners.Select((_, i) => new[] { i, (i + 1) % corners.Length })]);

    private int Piece(string name, Vec2[] corners, IReadOnlyList<int> inside, int? onFold)
    {
        stack.Execute(PieceEdits.CreateTrace(doc, Draw(corners), inside, onFold, 0, name));
        return doc.Pieces[^1].Id;
    }

    private Markers.Marker M(MarkerSettings? settings = null, int garments = 3) =>
        doc.Marker with { FabricWidthMm = 1500, SizeQuantities = [0, 0, garments, 0, 0], Settings = settings ?? MarkerSettings.Default, Placements = [] };

    private static AutoPlacing For(double seconds, bool keep = false, bool onFold = false) => new(TimeSpan.FromSeconds(seconds), keep, onFold) { Workers = 1 };

    /// <summary>Todo colocado, nada en rojo.</summary>
    private Markers.Marker Right(AutoPlaced made)
    {
        Assert.Empty(made.TooBig);
        Assert.Null(made.Marker.Validate());
        Assert.Empty(MarkerGeometry.Unplaced(doc, made.Marker));
        Assert.True(MarkerGeometry.Issues(doc, made.Marker).Count == 0, string.Join("; ", MarkerGeometry.Issues(doc, made.Marker).Select(i => $"{made.Marker.Placements[i.Key]}: {i.Value}, {MarkerGeometry.BoxOf(doc, doc.Marker, [made.Marker.Placements[i.Key]])}")));
        return made.Marker;
    }

    [Fact]
    public void Coloca_todas_y_aprovecha_mas_que_bajandolas_a_mano()
    {
        var laid = MarkerGeometry.LaidOut(doc, M(), MarkerGeometry.Unplaced(doc, M()));
        var goal = 0.78 * MarkerGeometry.Length(doc, laid);
        var by = new List<double>();
        // Lo que tarda depende de la máquina: para en cuanto llega, y como mucho un minuto.
        using var enough = new CancellationTokenSource();
        var made = Right(MarkerGeometry.PlaceAll(doc, M(), For(60), m =>
        {
            by.Add(MarkerGeometry.Length(doc, m));
            if (by.Count > 1 && by[^1] < goal && MarkerGeometry.EfficiencyPercent(doc, m) > 78) enough.Cancel();
        }, stop: enough.Token));
        Assert.Equal(21, made.Placements.Count);
        Assert.True(MarkerGeometry.Length(doc, made) < goal, $"Mide {MarkerGeometry.Length(doc, made):0}, y tenía que bajar de {goal:0}.");
        Assert.True(MarkerGeometry.EfficiencyPercent(doc, made) > 78, $"Aprovecha {MarkerGeometry.EfficiencyPercent(doc, made):0.0} %.");
        Assert.True(by.Count > 1);
        Assert.True(by.Zip(by.Skip(1)).All(t => t.Second < t.First + 0.01)); // cada aviso es mejor que el anterior
    }

    [Fact]
    public void Con_un_solo_intento_tambien_queda_bien()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Right(MarkerGeometry.PlaceAll(doc, M(garments: 6), For(0)));
        Assert.True(clock.Elapsed.TotalSeconds < 15, $"Tarda {clock.Elapsed.TotalSeconds:0.0} s.");
    }

    [Theory]
    [InlineData(FabricSpread.Open)]
    [InlineData(FabricSpread.FaceToFace)]
    [InlineData(FabricSpread.Folded)]
    [InlineData(FabricSpread.Tubular)]
    public void Respeta_el_tendido_los_permisos_y_las_zonas_malas(FabricSpread spread)
    {
        var settings = MarkerSettings.Default with { Spread = spread, GapMm = 4, SelvedgeMm = 12, Rotate180Allowed = false, FlipAllowed = false, Bundling = Bundling.AlternateGarments };
        var m = M(settings, 2) with
        {
            Limits = new Dictionary<int, PieceLimits> { [collar] = new() { HalfTurn = true, ExtraGapMm = 5 }, [sleeve] = new() { MaxTiltDeg = 3 } },
            Flaws = [new FabricFlaw(new Vec2(200, 300), new Vec2(260, 420)), new FabricFlaw(new Vec2(900, 0), new Vec2(950, 200))],
        };
        var made = Right(MarkerGeometry.PlaceAll(doc, m, For(1.5)));
        Assert.All(made.Placements, p => Assert.False(p.Flipped));
        Assert.All(made.Placements.Where(p => p.Instance.PieceId != sleeve), p => Assert.Equal(0, p.TiltDeg));
    }

    [Theory]
    [InlineData(FabricSpread.Folded)]
    [InlineData(FabricSpread.Tubular)]
    public void Las_del_lomo_van_al_doblez_si_se_pide(FabricSpread spread)
    {
        var made = Right(MarkerGeometry.PlaceAll(doc, M(MarkerSettings.Default with { Spread = spread }, 2), For(1.5, onFold: true)));
        var backs = made.Placements.Where(p => p.Instance.PieceId == back).ToArray();
        Assert.Equal(2, backs.Length); // de cada una doblada sale una espalda
        Assert.All(backs, p => Assert.True(p.Folded));
        Assert.DoesNotContain(made.Placements, p => p.Instance.PieceId != back && p.Folded);
        // Y vuelta a colocar, siguen en él.
        var again = Right(MarkerGeometry.PlaceAll(doc, made, For(0)));
        Assert.Equal(2, again.Placements.Count(p => p.Folded));
    }

    [Fact]
    public void Casa_las_rayas()
    {
        var sleeveLine = doc.PieceOf(sleeve).Edges[0].LineId;
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Match = MatchKind.Plaid, MatchLines = [new MatchLine(front, level), new MatchLine(back, fold), new MatchLine(sleeve, sleeveLine, 2)] }));
        var made = Right(MarkerGeometry.PlaceAll(doc, M(MarkerSettings.Default with { Pattern = new FabricPattern(60, 13, 80, 25), GapMm = 2 }, 2), For(2)));
        Assert.Contains(made.Placements, p => MarkerGeometry.MarksOf(doc, made, p).Count > 0);
    }

    [Fact]
    public void Las_ya_colocadas_se_pueden_dejar_donde_estan()
    {
        var one = new Placement(new MarkerInstance(front, 2, 0), new Vec2(300, 400), false, false);
        var m = M() with { Placements = [one] };
        var made = Right(MarkerGeometry.PlaceAll(doc, m, For(1, keep: true)));
        Assert.Equal(one, made.Placements[0]);
        Assert.NotEqual(one, Right(MarkerGeometry.PlaceAll(doc, m, For(0))).Placements.First(p => p.Instance == one.Instance));
    }

    [Fact]
    public void Las_unidas_van_juntas()
    {
        Placement a = new(new MarkerInstance(collar, 2, 0), new Vec2(3000, 0), false, false, 0, 7), b = new(new MarkerInstance(collar, 2, 1), new Vec2(3010, 80), false, false, 0, 7);
        var made = Right(MarkerGeometry.PlaceAll(doc, M() with { Placements = [a, b] }, For(1)));
        var (na, nb) = (made.Placements.Single(p => p.Instance == a.Instance), made.Placements.Single(p => p.Instance == b.Instance));
        Assert.Equal((7, 7), (na.Group, nb.Group));
        Assert.Equal(b.Offset.X - a.Offset.X, nb.Offset.X - na.Offset.X, 6);
        Assert.Equal(b.Offset.Y - a.Offset.Y, nb.Offset.Y - na.Offset.Y, 6);
    }

    [Fact]
    public void Las_que_no_caben_se_dicen_y_se_quedan_en_la_bandeja()
    {
        var made = MarkerGeometry.PlaceAll(doc, M() with { FabricWidthMm = 450 }, For(0));
        Assert.NotEmpty(made.TooBig);
        Assert.All(made.TooBig, i => Assert.Equal(back, i.PieceId));
        Assert.Equal(made.TooBig.Order(Comparer<MarkerInstance>.Create((a, b) => a.Copy - b.Copy)), MarkerGeometry.Unplaced(doc, made.Marker));
        Assert.Empty(MarkerGeometry.Issues(doc, made.Marker));
        Assert.Empty(MarkerGeometry.PlaceAll(doc, M(garments: 0), For(1)).Marker.Placements);
    }

    /// <summary>Tela, permisos, rayas, zonas malas y piezas partidas al azar: nunca deja nada en rojo ni sin colocar.</summary>
    [Fact]
    public void Con_cualquier_mezcla_de_reglas_no_deja_nada_en_rojo()
    {
        var sleeveLine = doc.PieceOf(sleeve).Edges[0].LineId;
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Match = MatchKind.Plaid, MatchLines = [new MatchLine(front, level, 1), new MatchLine(back, fold), new MatchLine(sleeve, sleeveLine, 2)] }));
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("GEBECAD_MEZCLAS"), out var many) ? many : 8;
        for (var seed = 1; seed <= rounds; seed++)
        {
            var random = new Random(seed);
            bool Coin(double p = 0.5) => random.NextDouble() < p;
            var spread = (FabricSpread)random.Next(4);
            var settings = MarkerSettings.Default with
            {
                Spread = spread, Doubled = Coin(0.8), Bundling = (Bundling)random.Next(3), GapMm = Coin() ? 0 : random.Next(1, 15), SelvedgeMm = Coin() ? 0 : random.Next(1, 25),
                Rotate180Allowed = Coin(), FlipAllowed = Coin(), MaxTiltDeg = Coin(0.6) ? 0 : random.Next(1, 90),
                Pattern = Coin(0.6) ? FabricPattern.None : new FabricPattern(Coin(0.3) ? 0 : random.Next(20, 90), random.Next(20), Coin(0.3) ? 0 : random.Next(20, 90), random.Next(20)),
            };
            var m = doc.Marker with
            {
                FabricWidthMm = (spread == FabricSpread.Folded ? 2 : 1) * random.Next(600, 1700), SizeQuantities = [0, random.Next(2), 1 + random.Next(2), 0, 0], Settings = settings, Placements = [],
                Limits = Coin() ? new Dictionary<int, PieceLimits>() : new Dictionary<int, PieceLimits> { [front] = new() { HalfTurn = Coin(), Flip = Coin(), ExtraGapMm = random.Next(8) }, [collar] = new() { MaxTiltDeg = 90 } },
                Flaws = [.. Enumerable.Range(0, random.Next(4)).Select(_ => new Vec2(random.Next(2500), random.Next(500))).Select(v => new FabricFlaw(v, v + new Vec2(random.Next(5, 200), random.Next(5, 200))))],
            };
            if (Coin(0.3))
            {
                m = MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m));
                m = MarkerGeometry.SplitPiece(doc, m, random.Next(m.Placements.Count), Coin(), 30, 10);
            }
            var made = MarkerGeometry.PlaceAll(doc, m, For(0.5, onFold: Coin()) with { Seed = seed });
            // En el doblez la pieza no puede subir ni bajar: si la raya no cae ahí, no hay manera de casarla.
            var issues = MarkerGeometry.Issues(doc, made.Marker).Where(i => !(made.Marker.Placements[i.Key].Folded && i.Value.Contains("a lo largo"))).ToArray();
            Assert.True(made.TooBig.Count == 0 && MarkerGeometry.Unplaced(doc, made.Marker).Count == 0, $"Mezcla {seed}: quedan {MarkerGeometry.Unplaced(doc, made.Marker).Count} sin colocar, {made.TooBig.Count} por grandes. {settings}");
            Assert.True(issues.Length == 0, $"Mezcla {seed}: {string.Join("; ", issues.Select(i => $"{made.Marker.Placements[i.Key]}: {i.Value}"))}. {settings}");
        }
    }

    [Fact]
    public void Una_pieza_de_la_marcada_se_puede_escribir_en_un_mensaje() =>
        Assert.Contains("parte 2", new MarkerInstance(3, 2, 0, new PiecePart(true, 50, 10, true)).ToString());

    [Fact]
    public void Se_puede_parar_y_da_lo_que_lleve()
    {
        // Se para con la primera mejora: con un reloj, si el ordenador va cargado, el aviso llega tarde.
        using var stop = new CancellationTokenSource();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Right(MarkerGeometry.PlaceAll(doc, M(), For(60), _ => stop.Cancel(), stop: stop.Token));
        Assert.True(clock.Elapsed.TotalSeconds < 30);
    }

    [Fact]
    public void Compactar_acorta_sin_girar_ni_estropear_nada()
    {
        var laid = MarkerGeometry.LaidOut(doc, M(MarkerSettings.Default with { GapMm = 3 }), MarkerGeometry.Unplaced(doc, M()));
        var tight = MarkerGeometry.Compacted(doc, laid, Enumerable.Range(0, laid.Placements.Count));
        Assert.True(MarkerGeometry.Length(doc, tight) < MarkerGeometry.Length(doc, laid) - 10);
        Assert.Empty(MarkerGeometry.Issues(doc, tight));
        Assert.Equal(laid.Placements.Select(p => (p.Rotated180, p.Flipped, p.TiltDeg)), tight.Placements.Select(p => (p.Rotated180, p.Flipped, p.TiltDeg)));
    }

    /// <summary>Con lados rectos y lejos del principio, un número con pocos decimales dejaba dos piezas montadas una diezmilésima. Ninguna de las que enseña puede ir así.</summary>
    [Fact]
    public void Mientras_busca_tampoco_monta_ninguna()
    {
        var belt = Piece("Cinturilla", [new(0, 4000), new(437.3, 4000), new(437.3, 4061.7), new(0, 4061.7)], [], null);
        var yoke = Piece("Canesú", [new(0, 5000), new(283.9, 5000), new(283.9, 5113.1), new(0, 5113.1)], [], null);
        var m = M(garments: 2) with { FabricWidthMm = 700, PieceCopies = new Dictionary<int, int> { [back] = 0, [belt] = 2, [yoke] = 2 }, Flaws = [new FabricFlaw(new Vec2(0, 0), new Vec2(4000, 700))] };
        var seen = 0;
        // Por tiempo, un ordenador lento enseña menos: se sigue hasta haber visto bastantes.
        for (var seed = 1; seed <= 8 || (seen <= 8 && seed <= 80); seed++)
            Right(MarkerGeometry.PlaceAll(doc, m, For(0.15) with { Seed = seed }, x =>
            {
                seen++;
                Assert.Empty(MarkerGeometry.Issues(doc, x));
            }));
        Assert.True(seen > 8);
    }

    /// <summary>Las franjas cubren siempre la pieza: por eso, si no coinciden, no se montan.</summary>
    [Fact]
    public void Las_franjas_cubren_la_pieza_entera()
    {
        Vec2[] shape = [new(0, 0), new(100, 10), new(60, 50), new(100, 90), new(10, 100), new(40, 40)];
        var strips = NestShape.Of([shape], 5, 0, 20, 0, false);
        Assert.Equal((20, 0, 20), (strips.Rows, strips.Bottom, strips.Top));
        for (var x = 0.5; x < 100; x += 1.7)
            for (var y = 0.5; y < 100; y += 1.3)
            {
                var k = (int)(y / 5);
                var inside = strips.Runs.Any(r => k >= r.First && k < r.First + r.Low.Length && x >= r.Low[k - r.First] && x <= r.High[k - r.First]);
                if (Polygon.Contains(shape, new Vec2(x, y))) Assert.True(inside, $"Falta {x};{y}.");
            }
        // Y sobra una pizca: más de lo que se puede equivocar un número con pocos decimales a cien metros del principio.
        Assert.True(strips.Left < -0.004 && strips.Right > 100.004);
        // Con hueco, también lo que queda a esa distancia.
        var wide = NestShape.Of([shape], 5, 0, 20, 12, false);
        Assert.True(wide.Bottom < 0 && wide.Top > 20 && wide.Left <= -11 && wide.Right >= 112);
    }
}
