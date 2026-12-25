using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.42: colocar en la marcada como AccuMark: arrimar en ocho direcciones, girar, voltear y mover varias, centrar, unir, bajar prendas y copiar otra marcada.</summary>
public class MarkerPlacingTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int bar; // 300 a lo largo × 100 a lo ancho, hilo a lo largo

    public MarkerPlacingTests()
    {
        stack = new UndoStack(doc);
        bar = Piece(Vec2.Zero, 300, 100, "Delantero");
    }

    private int Piece(Vec2 at, double w, double h, string name)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, name, seamMm: 0);
        stack.Execute(c);
        return c.CreatedId;
    }

    private Placement P(int copy, double x, double y, bool turned = false, bool flipped = false, double tilt = 0, int group = 0) =>
        new(new MarkerInstance(bar, 2, copy), new Vec2(x, y), turned, flipped, tilt, group);

    private Markers.Marker M(params Placement[] placements) => doc.Marker with { FabricWidthMm = 500, SizeQuantities = [0, 0, 6, 0, 0], Placements = placements };

    private static void At(double x, double y, Placement p, double tolerance = 0.02)
    {
        Assert.Equal(x, p.Offset.X, tolerance);
        Assert.Equal(y, p.Offset.Y, tolerance);
    }

    // ---------- Arrimar ----------

    [Theory]
    [InlineData(-1, 0, 0, 250)]
    [InlineData(0, -1, 400, 0)]
    [InlineData(0, 1, 400, 400)]
    [InlineData(-1, -1, 0, 100)] // en diagonal hasta tocar, y después resbala: acaba encima de la otra, contra el principio
    [InlineData(-1, 1, 0, 400)]
    public void Arrimar_hacia_cualquier_lado(int dx, int dy, double x, double y) =>
        At(x, y, MarkerGeometry.Slide(doc, M(P(0, 0, 0), P(1, 400, 250)), [1], dx, dy).Placements[1]);

    [Fact]
    public void A_la_derecha_para_en_la_siguiente_o_al_final_de_la_marcada()
    {
        At(400, 0, MarkerGeometry.Slide(doc, M(P(0, 700, 0), P(1, 20, 0)), [1], 1, 0).Placements[1]);
        At(700, 300, MarkerGeometry.Slide(doc, M(P(0, 700, 0), P(1, 20, 300)), [1], 1, 0).Placements[1]);
        At(20, 0, MarkerGeometry.Slide(doc, M(P(0, 20, 0)), [0], 1, 0).Placements[0]);
    }

    [Fact]
    public void Arrimar_respeta_la_separacion_y_el_orillo()
    {
        var m = M(P(0, 0, 12), P(1, 400, 250)) with { Settings = MarkerSettings.Default with { GapMm = 8, SelvedgeMm = 12 } };
        At(0, 120, MarkerGeometry.Slide(doc, m, [1], -1, -1).Placements[1]);
        At(400, 388, MarkerGeometry.Slide(doc, m, [1], 0, 1).Placements[1]);
        Assert.Empty(MarkerGeometry.Issues(doc, MarkerGeometry.Slide(doc, m, [1], -1, -1)));
    }

    /// <summary>Dejada encima de otra, sale justo hasta tocarla: es lo que se quiere al soltarla más o menos en su sitio.</summary>
    [Fact]
    public void Si_empieza_encima_de_otra_sale_hasta_tocarla()
    {
        At(300, 50, MarkerGeometry.Slide(doc, M(P(0, 0, 0), P(1, 200, 50)), [1], -1, 0).Placements[1]);
        At(200, 100, MarkerGeometry.Slide(doc, M(P(0, 0, 0), P(1, 200, 50)), [1], 0, -1).Placements[1]);
        // Hacia abajo no hay sitio por encima: se queda como estaba.
        var tight = M(P(0, 0, 0), P(1, 200, 50)) with { FabricWidthMm = 150 };
        At(200, 50, MarkerGeometry.Slide(doc, tight, [1], 0, -1).Placements[1]);
    }

    [Fact]
    public void Varias_a_la_vez_cada_una_por_su_lado()
    {
        var m = MarkerGeometry.Slide(doc, M(P(0, 900, 0), P(1, 500, 50), P(2, 600, 300)), [0, 1, 2], -1, 0);
        At(0, 50, m.Placements[1]);
        At(300, 0, m.Placements[0]);
        At(0, 300, m.Placements[2]);
    }

    /// <summary>Las unidas se mueven como si fueran una sola pieza.</summary>
    [Fact]
    public void Las_unidas_se_arriman_juntas()
    {
        var m = M(P(0, 500, 0, group: 1), P(1, 560, 100, group: 1), P(2, 0, 100));
        Assert.Equal([0, 1], MarkerGeometry.WithGroups(m, [1]));
        var moved = MarkerGeometry.Slide(doc, m, [1], -1, 0);
        At(300, 100, moved.Placements[1]);
        At(240, 0, moved.Placements[0]);
    }

    [Fact]
    public void Unir_y_separar()
    {
        var m = MarkerGeometry.Grouped(M(P(0, 0, 0), P(1, 300, 0), P(2, 600, 0), P(3, 900, 0)), [0, 1]);
        m = MarkerGeometry.Grouped(m, [2, 3]);
        Assert.Equal([1, 1, 2, 2], m.Placements.Select(p => p.Group));
        Assert.Equal([0, 0, 2, 2], MarkerGeometry.Ungrouped(m, [1]).Placements.Select(p => p.Group));
        Assert.Throws<ArgumentException>(() => MarkerGeometry.Grouped(m, [0]));
    }

    /// <summary>Una pieza con hueco: la otra entra hasta el fondo y no se queda en el primer borde que cruza en línea.</summary>
    [Fact]
    public void Entra_en_un_hueco()
    {
        Vec2[] u = [new(0, 0), new(300, 0), new(300, 100), new(100, 100), new(100, 200), new(300, 200), new(300, 300), new(0, 300)];
        Vec2[] small = [new(500, 100), new(600, 100), new(600, 200), new(500, 200)];
        Assert.Equal(400, Sliding.Reach([new Wall(small, 0)], [new Wall(u, 0)], new Vec2(-1, 0), 500)!.Value, 0.02);
        Vec2[] high = [.. small.Select(v => v + new Vec2(0, 30))];
        Assert.Equal(200, Sliding.Reach([new Wall(high, 0)], [new Wall(u, 0)], new Vec2(-1, 0), 500)!.Value, 0.02);
        Assert.Null(Sliding.Reach([new Wall(small, 0)], [new Wall(u, 0)], new Vec2(1, 0), 500)); // no hay nada en su camino
    }

    [Fact]
    public void La_separacion_se_mide_tambien_en_las_puntas()
    {
        // Un rombo que pasa cerca de una esquina: el sitio más cercano es de punta a lado, en diagonal.
        Vec2[] diamond = [new(300, 0), new(350, 50), new(300, 100), new(250, 50)];
        Vec2[] box = [new(0, 50), new(100, 50), new(100, 200), new(0, 200)];
        var move = Sliding.Reach([new Wall(diamond, 0)], [new Wall(box, 10)], new Vec2(-1, 0), 500)!.Value;
        var placed = diamond.Select(v => v - new Vec2(move, 0)).ToArray();
        Assert.Equal(10, Measurements.Closest(placed, true, box, true).Distance, 0.03);
    }

    // ---------- Girar, voltear y mover ----------

    [Fact]
    public void Girar_90_en_su_sitio_y_dentro_de_la_tela()
    {
        var m = M(P(0, 200, 200));
        var turned = MarkerGeometry.Turned(doc, m, [0], 90);
        var p = turned.Placements[0];
        Assert.Equal((90.0, false), (p.TiltDeg, p.Rotated180));
        At(300, 100, p); // mismo centro: ahora mide 100 × 300
        var shape = MarkerGeometry.PlacedShape(doc, doc.Marker, p);
        Assert.Equal(100, shape.Max(v => v.X) - shape.Min(v => v.X), 6);
        // Cuatro veces 90° y vuelve a estar como al principio.
        for (var i = 0; i < 3; i++) turned = MarkerGeometry.Turned(doc, turned, [0], 90);
        Assert.Equal(m.Placements[0] with { Offset = Vec2.Zero }, turned.Placements[0] with { Offset = Vec2.Zero });
        At(200, 200, turned.Placements[0]);
        // Junto al orillo no se sale: entra.
        At(100, 0, MarkerGeometry.Turned(doc, M(P(0, 0, 0)), [0], 90).Placements[0]);
    }

    [Theory]
    [InlineData(180, true, 0)]
    [InlineData(-90, true, 90)] // 270° es media vuelta y 90° más
    [InlineData(45, false, 45)]
    [InlineData(-45, false, -45)]
    [InlineData(135, true, -45)]
    [InlineData(360, false, 0)]
    public void El_giro_se_guarda_como_media_vuelta_mas_lo_que_falte(double degrees, bool half, double tilt)
    {
        var p = MarkerGeometry.Turned(doc, M(P(0, 200, 200)), [0], degrees).Placements[0];
        Assert.Equal(half, p.Rotated180);
        Assert.Equal(tilt, p.TiltDeg, 9);
        var map = MarkerGeometry.PlacedMap(doc, doc.Marker, p);
        var g = map.Linear(new Vec2(1, 0));
        var angle = Math.Atan2(g.Y, g.X) * 180 / Math.PI;
        Assert.Equal(0, Math.IEEERemainder(angle - degrees, 360), 6);
    }

    [Fact]
    public void Voltear_una_inclinada_la_refleja_de_arriba_abajo()
    {
        var m = M(P(0, 100, 100, tilt: 20));
        var flipped = MarkerGeometry.Flipped(doc, m, [0]);
        Assert.Equal((true, -20.0), (flipped.Placements[0].Flipped, flipped.Placements[0].TiltDeg));
        var (a, b) = (MarkerGeometry.PlacedShape(doc, doc.Marker, m.Placements[0]), MarkerGeometry.PlacedShape(doc, doc.Marker, flipped.Placements[0]));
        var middle = (a.Min(v => v.Y) + a.Max(v => v.Y)) / 2;
        for (var i = 0; i < a.Count; i++) Assert.True(new Vec2(a[i].X, 2 * middle - a[i].Y).NearlyEquals(b[i], 1e-6));
    }

    [Fact]
    public void Las_unidas_giran_y_se_voltean_como_una_sola()
    {
        var m = M(P(0, 200, 150, group: 1), P(1, 200, 250, group: 1));
        var turned = MarkerGeometry.Turned(doc, m, [0], 180);
        At(200, 250, turned.Placements[0]);
        At(200, 150, turned.Placements[1]);
        var flipped = MarkerGeometry.Flipped(doc, m, [1]);
        At(200, 250, flipped.Placements[0]);
        Assert.All(flipped.Placements, p => Assert.True(p.Flipped));
        // Sueltas, cada una en su sitio.
        var loose = MarkerGeometry.Turned(doc, M(P(0, 200, 150), P(1, 200, 250)), [0, 1], 180);
        At(200, 150, loose.Placements[0]);
    }

    [Fact]
    public void Enderezar_quita_lo_inclinado_y_deja_la_media_vuelta()
    {
        var p = MarkerGeometry.Straightened(doc, M(P(0, 200, 200, turned: true, tilt: 10)), [0]).Placements[0];
        Assert.Equal((0.0, true), (p.TiltDeg, p.Rotated180));
    }

    [Fact]
    public void Mover_poco_a_poco_sin_salirse()
    {
        var m = M(P(0, 10, 10), P(1, 400, 10));
        At(15, 7, MarkerGeometry.Moved(doc, m, [0], new Vec2(5, -3)).Placements[0]);
        // Si una llega al borde, se paran todas: no cambian entre ellas.
        var moved = MarkerGeometry.Moved(doc, m, [0, 1], new Vec2(-50, 0));
        At(0, 10, moved.Placements[0]);
        At(390, 10, moved.Placements[1]);
    }

    [Fact]
    public void Centrar_en_el_hueco()
    {
        var narrow = M(P(0, 0, 0), P(1, 320, 0), P(2, 700, 0)) with { FabricWidthMm = 100 };
        At(350, 0, MarkerGeometry.Centered(doc, narrow, [1]).Placements[1]);
        // Sin nada a la derecha solo se centra a lo ancho.
        At(320, 200, MarkerGeometry.Centered(doc, M(P(0, 320, 30)), [0]).Placements[0]);
    }

    // ---------- Límites y zonas malas ----------

    [Fact]
    public void Inclinar_mas_de_lo_permitido_se_avisa()
    {
        var m = M(P(0, 100, 100, tilt: 45));
        Assert.Contains("hilo", MarkerGeometry.Issues(doc, m)[0]);
        Assert.Empty(MarkerGeometry.Issues(doc, m with { Settings = MarkerSettings.Default with { MaxTiltDeg = 45 } }));
        Assert.NotNull((m with { Settings = MarkerSettings.Default with { MaxTiltDeg = 91 } }).Validate());
        Assert.NotNull((m with { Settings = MarkerSettings.Default with { MaxTiltDeg = -1 } }).Validate());
        Assert.NotNull(M(P(0, 100, 100, tilt: double.NaN)).Validate());
    }

    [Fact]
    public void Zona_mala_no_se_pisa()
    {
        var m = M(P(0, 600, 0)) with { Flaws = [new FabricFlaw(new Vec2(100, 50), new Vec2(150, 500))] };
        At(150, 0, MarkerGeometry.Slide(doc, m, [0], -1, 0).Placements[0]);
        var on = m with { Placements = [P(0, 0, 0)] };
        Assert.Contains("zona mala", MarkerGeometry.Issues(doc, on)[0]);
        Assert.Empty(MarkerGeometry.Issues(doc, m));
        Assert.NotNull((m with { Flaws = [new FabricFlaw(new Vec2(100, 50), new Vec2(90, 60))] }).Validate());
        Assert.NotEqual(m, m with { Flaws = [] });
    }

    // ---------- Bajar prendas y copiar otra marcada ----------

    [Fact]
    public void Bajar_piezas_las_deja_en_orden_detras_de_lo_colocado()
    {
        var m = M(P(0, 0, 0));
        var all = MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m));
        Assert.Equal(6, all.Placements.Count);
        Assert.Empty(MarkerGeometry.Unplaced(doc, all));
        Assert.Empty(MarkerGeometry.Issues(doc, all));
        Assert.All(all.Placements.Skip(1), p => Assert.True(p.Offset.X >= 300));
        At(0, 0, all.Placements[0]);
    }

    [Fact]
    public void Prendas_pendientes_por_talla()
    {
        var back = Piece(new Vec2(0, 500), 200, 80, "Espalda");
        var m = doc.Marker with { SizeQuantities = [0, 1, 2, 0, 0], PieceCopies = new Dictionary<int, int> { [bar] = 2 } };
        var garments = MarkerGeometry.PendingGarments(doc, m);
        Assert.Equal([(1, 0), (2, 0), (2, 1)], garments.Select(g => (g.SizeIndex, g.Number)));
        Assert.Equal([new(bar, 2, 2), new(bar, 2, 3), new(back, 2, 1)], garments[2].Pieces);
        // La que ya tiene una pieza puesta solo baja las que le faltan.
        garments = MarkerGeometry.PendingGarments(doc, m with { Placements = [new Placement(new MarkerInstance(bar, 2, 2), Vec2.Zero, false, false)] });
        Assert.Equal(2, garments[2].Pieces.Count);
    }

    /// <summary>Copiar otra marcada: cada prenda en el sitio de la que le toca por orden de talla, centrada donde estaba la otra pieza.</summary>
    [Fact]
    public void Copiar_la_colocacion_de_otra_marcada()
    {
        var back = Piece(new Vec2(0, 500), 200, 80, "Espalda");
        var source = doc.Marker with
        {
            FabricWidthMm = 500, SizeQuantities = [0, 0, 1, 0, 0],
            Placements = [P(0, 0, 0, turned: true), new Placement(new MarkerInstance(back, 2, 0), new Vec2(10, 200), false, true, 5)],
        };
        stack.Execute(new SetMarkerCommand(source, "M"));
        var other = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        stack.Execute(new SetGradeCommand(doc.Points.Where(p => p.Position is { X: > 250, Y: < 200 }).Select(p => p.Id).First(), [.. Enumerable.Repeat(new Vec2(20, 0), 4)]));
        var target = doc.Marker with { SizeQuantities = [0, 0, 0, 2, 0], Placements = [] };
        var (copied, left) = MarkerGeometry.CopyLayout(doc, target, other, other.Marker);
        Assert.Equal(2, copied.Placements.Count);
        Assert.Equal(2, left); // la segunda prenda no tenía a quién copiar
        Assert.All(copied.Placements, p => Assert.Equal((3, 0), (p.Instance.SizeIndex, p.Instance.Copy)));
        Assert.True(copied.Placements[0].Rotated180);
        Assert.Equal((true, 5.0), (copied.Placements[1].Flipped, copied.Placements[1].TiltDeg));
        for (var i = 0; i < 2; i++)
            Assert.True(Middle(MarkerGeometry.PlacedShape(other, other.Marker, source.Placements[i])).NearlyEquals(Middle(MarkerGeometry.PlacedShape(doc, doc.Marker, copied.Placements[i])), i == 0 ? 11 : 1e-6));
    }

    private static Vec2 Middle(IReadOnlyList<Vec2> s) => new((s.Min(v => v.X) + s.Max(v => v.X)) / 2, (s.Min(v => v.Y) + s.Max(v => v.Y)) / 2);

    /// <summary>Una orden normal: 60 piezas con curvas. Arrimarlas todas en diagonal no puede hacer esperar.</summary>
    [Fact]
    public void Arrimar_muchas_piezas_es_rapido()
    {
        var (sleeveDoc, undo) = (new PatternDocument(), (UndoStack?)null);
        undo = new UndoStack(sleeveDoc);
        var draw = AddGeometryCommand.WithCorners([new(0, 0), new(180, 25), new(400, 0), new(430, 150), new(310, 260), new(215, 300), new(120, 260), new(-30, 150)],
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2)], []), (LineKind.Straight, [VertexRef.New(2), VertexRef.New(3)], []),
             (LineKind.Curve, [VertexRef.New(3), VertexRef.New(4), VertexRef.New(5), VertexRef.New(6), VertexRef.New(7)], []), (LineKind.Straight, [VertexRef.New(7), VertexRef.New(0)], [])], "Manga");
        undo.Execute(draw);
        undo.Execute(new CreatePieceCommand(draw.CreatedLineIds, "Manga", 10));
        var m = sleeveDoc.Marker with { SizeQuantities = [0, 0, 60, 0, 0] };
        m = MarkerGeometry.LaidOut(sleeveDoc, m, MarkerGeometry.Unplaced(sleeveDoc, m));
        var points = MarkerGeometry.PlacedShape(sleeveDoc, sleeveDoc.Marker, m.Placements[0]).Count;
        // El mejor de varios intentos: con las demás pruebas a la vez, uno suelto puede tardar lo que sea.
        var (seconds, slid) = (double.MaxValue, m);
        for (var n = 0; n < 3 && seconds >= 3; n++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            slid = MarkerGeometry.Slide(sleeveDoc, m, Enumerable.Range(0, 60), -1, -1);
            seconds = Math.Min(seconds, clock.Elapsed.TotalSeconds);
        }
        Assert.Empty(MarkerGeometry.Issues(sleeveDoc, slid));
        Assert.True(MarkerGeometry.Length(sleeveDoc, slid) < MarkerGeometry.Length(sleeveDoc, m));
        // En el servidor, con las demás pruebas a la vez, ronda 1 s; antes de mirar solo donde coinciden las piezas eran 3,5.
        Assert.True(seconds < 3.0, $"Tarda {seconds:0.00} s con {points} puntos por pieza.");
    }

    // ---------- Archivo ----------

    [Fact]
    public void Se_guarda_todo_lo_nuevo()
    {
        var m = M(P(0, 0, 0, tilt: 12.5, group: 3), P(1, 400, 0, group: 3)) with
        {
            Settings = MarkerSettings.Default with { MaxTiltDeg = 15 }, Flaws = [new FabricFlaw(new Vec2(100, 50), new Vec2(150, 60))],
        };
        stack.Execute(new SetMarkerCommand(m, "M"));
        Assert.Equal(m, GbcSerializer.Deserialize(GbcSerializer.Serialize(doc)).Marker);
    }
}
