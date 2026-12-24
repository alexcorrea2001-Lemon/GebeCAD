using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.51: varios modelos en la misma marcada, como en AccuMark: una chaqueta y su pantalón, cada uno con sus tallas, sus tejidos y sus cantidades.</summary>
public class MarkerModelsTests
{
    private readonly PatternDocument doc;
    private readonly UndoStack stack;
    private readonly int front, lining;
    private readonly PatternDocument trousers;
    private readonly int leg, pocket;

    public MarkerModelsTests()
    {
        (doc, stack) = New();
        front = Piece(stack, Vec2.Zero, 600, 300, "Delantero");
        lining = Piece(stack, new Vec2(0, 500), 500, 280, "Forro delantero");
        stack.Execute(new SetModelCommand(new GarmentModel("CHAQUETA", "", [new Fabric("Algodón", 1500, 10), new Fabric("Forro", 1400)],
            new Dictionary<int, PieceCut> { [front] = new("Algodón", 2, true, null), [lining] = new("Forro", 2, true, null) }, [])));

        // El pantalón tiene otras tallas y llama de otra manera a su tejido.
        (trousers, var other) = New(new SizeTable(["S", "M", "L"], 1));
        leg = Piece(other, Vec2.Zero, 1000, 250, "Pierna");
        pocket = Piece(other, new Vec2(0, 500), 200, 180, "Bolsillo");
        foreach (var end in trousers.Points.Where(p => p.Position.X == 1000).Select(p => p.Id).ToArray()) other.Execute(new SetGradeCommand(end, [new Vec2(20, 0), new Vec2(20, 0)]));
        other.Execute(new SetModelCommand(new GarmentModel("PANTALÓN", "", [new Fabric("Tela", 1500), new Fabric("forro", 1400)],
            new Dictionary<int, PieceCut> { [leg] = new("Tela", 2, true, null), [pocket] = new("forro", 4, true, null) }, [])));
    }

    private static (PatternDocument, UndoStack) New(SizeTable? sizes = null)
    {
        var d = sizes is null ? new PatternDocument() : new PatternDocument(sizes);
        return (d, new UndoStack(d));
    }

    private static int Piece(UndoStack stack, Vec2 at, double w, double h, string name)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, name, seamMm: 0);
        stack.Execute(c);
        return c.CreatedId;
    }

    private GuestModel Add(params int[] quantities)
    {
        stack.Execute(new SetGuestsCommand(MarkerModels.With(doc, trousers, "Pantalón", "pantalon.gbc", quantities.Length > 0 ? quantities : [0, 1, 0]), "Añadir modelo"));
        return doc.Guests[^1];
    }

    private IEnumerable<string> Names(Markers.Marker m) => MarkerGeometry.RequiredInstances(doc, m).Select(i => $"{doc.ForMarkers.PieceOf(i.PieceId).Name} {doc.ForMarkers.SizeName(i)}");

    [Fact]
    public void Las_piezas_del_otro_modelo_van_a_la_marcada_de_su_tejido_con_sus_tallas()
    {
        var guest = Add(1, 0, 2);
        // «Tela» no se llama como ninguno de los nuestros: va con el primero. «forro» sí, aunque esté en minúsculas.
        Assert.Equal(("Algodón", "Forro"), (guest.Fabrics["Tela"], guest.Fabrics["forro"]));
        Assert.Equal(["Delantero 40", "Delantero 40", "Pierna S", "Pierna S", "Pierna L", "Pierna L", "Pierna L", "Pierna L"], Names(doc.MarkerOf("Algodón")));
        Assert.Equal(2 + 12, MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Forro")).Count);
        // Y no cambia nada del patrón: ni sus piezas ni sus tallas.
        Assert.Equal((2, 5), (doc.Pieces.Count, doc.Sizes.Count));
        stack.Undo();
        Assert.Empty(doc.Guests);
        Assert.Equal(["Delantero 40", "Delantero 40"], Names(doc.MarkerOf("Algodón")));
    }

    [Fact]
    public void Cada_pieza_se_coloca_con_la_forma_de_su_talla()
    {
        var guest = Add(1, 0, 1);
        var id = guest.IdOf(leg);
        double Wide(int size) => MarkerGeometry.InstanceShape(doc, doc.Marker, new MarkerInstance(id, size, 0)).Max(v => v.X);
        Assert.Equal((980.0, 1020.0), (Math.Round(Wide(0), 3), Math.Round(Wide(2), 3)));
        var m = MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker));
        Assert.Empty(MarkerGeometry.Unplaced(doc, m));
        Assert.Empty(MarkerGeometry.Issues(doc, m));
        var stats = MarkerGeometry.Stats(doc, m);
        Assert.Equal(3, stats.Garments);
        // La segunda de cada par, volteada: también en el otro modelo.
        Assert.Equal(3, m.Placements.Count(p => p.Flipped));
    }

    [Fact]
    public void Se_coloca_sola_y_se_arrima_como_las_demas()
    {
        Add(0, 2, 0);
        var auto = MarkerGeometry.PlaceAll(doc.CloneApart(), doc.Marker, new AutoPlacing(TimeSpan.Zero));
        Assert.Empty(auto.TooBig);
        Assert.Equal(6, auto.Marker.Placements.Count);
        Assert.Empty(MarkerGeometry.Issues(doc, auto.Marker));
        var far = auto.Marker with { Placements = [.. auto.Marker.Placements.Select((p, i) => i == 5 ? p with { Offset = p.Offset + new Vec2(3000, 0) } : p)] };
        Assert.True(MarkerGeometry.Length(doc, MarkerGeometry.Slide(doc, far, [5], -1, 0)) < MarkerGeometry.Length(doc, far) - 900);
    }

    [Fact]
    public void Las_prendas_se_bajan_modelo_a_modelo_y_repetir_dobla_las_de_todos()
    {
        var guest = Add(0, 1, 0);
        var waiting = MarkerGeometry.PendingGarments(doc, doc.Marker);
        Assert.Equal([(0, 2), (guest.Number, 1)], waiting.Select(g => (g.Model, g.SizeIndex)));
        var m = MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker));
        var twice = MarkerGeometry.Repeated(doc, m);
        Assert.Equal(2, twice.QuantityOf(guest.Number, 1));
        Assert.Equal(8, twice.Placements.Count);
        Assert.Empty(MarkerGeometry.Unplaced(doc, twice));
    }

    [Fact]
    public void Quitar_el_modelo_quita_lo_suyo_de_todas_las_marcadas()
    {
        var guest = Add(0, 1, 0);
        foreach (var fabric in doc.MarkerFabrics)
            stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.MarkerOf(fabric), MarkerGeometry.Unplaced(doc, doc.MarkerOf(fabric))), "Bajar"));
        Assert.Contains(doc.MarkerOf("Forro").Placements, p => p.Instance.PieceId == guest.IdOf(pocket));
        stack.Execute(new SetGuestsCommand(MarkerModels.Without(doc, guest.Number), "Quitar modelo"));
        Assert.All(doc.Markers, m => Assert.All(m.Placements, p => Assert.True(p.Instance.PieceId < GuestModel.Step)));
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
        stack.Undo();
        Assert.Contains(doc.MarkerOf("Forro").Placements, p => p.Instance.PieceId == guest.IdOf(pocket));
    }

    [Fact]
    public void Un_modelo_nuevo_no_hereda_lo_del_que_se_quito()
    {
        var guest = Add(0, 1, 0);
        stack.Execute(new SetMarkerCommand(doc.Marker with { Limits = new Dictionary<int, PieceLimits> { [guest.IdOf(leg)] = new() { Flip = false }, [front] = new() { HalfTurn = false } },
            PieceCopies = new Dictionary<int, int> { [guest.IdOf(leg)] = 5 } }, "Permisos"));
        stack.Execute(new SetGuestsCommand(MarkerModels.Without(doc, guest.Number), "Quitar modelo"));
        Assert.Equal([front], doc.Marker.Limits.Keys);
        Assert.Empty(doc.Marker.PieceCopies);
        Assert.Empty(doc.Marker.GuestQuantities);
    }

    [Fact]
    public void Se_guarda_y_se_abre_con_el_proyecto()
    {
        var guest = Add(1, 0, 1);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        var back = Assert.Single(opened.Guests);
        Assert.Equal((guest.Number, "Pantalón", "pantalon.gbc"), (back.Number, back.Name, back.Path));
        Assert.Equal([1, 0, 1], back.Quantities);
        Assert.Equal(["S", "M", "L"], back.Doc.Sizes.Names);
        Assert.Equal(guest.Fabrics.OrderBy(f => f.Key), back.Fabrics.OrderBy(f => f.Key));
        Assert.Equal(doc.Marker, opened.Marker);
        Assert.Equal(MarkerGeometry.Length(doc, doc.Marker), MarkerGeometry.Length(opened, opened.Marker), 6);
        Assert.Equal(GbcSerializer.Serialize(doc), GbcSerializer.Serialize(opened));
    }

    [Fact]
    public void Lo_de_dentro_del_otro_proyecto_no_se_arrastra()
    {
        // Su marcada, su orden y sus propios modelos añadidos no pintan nada aquí.
        var (third, t) = New();
        Piece(t, Vec2.Zero, 100, 50, "Vivo");
        var s = new UndoStack(trousers);
        s.Execute(new SetGuestsCommand(MarkerModels.With(trousers, third, "Otro", "", [0, 0, 1, 0, 0]), "Añadir"));
        var guest = Add();
        Assert.Empty(guest.Doc.Guests);
        Assert.Empty(guest.Doc.Markers);
        Assert.Single(trousers.Guests);
    }

    [Fact]
    public void Traer_tambien_su_marcada_hecha_detras_de_la_nuestra()
    {
        // AccuMark, «Marker/Attach»: dos marcadas acabadas del mismo ancho, una detrás de otra.
        var other = new UndoStack(trousers);
        other.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(trousers, trousers.Marker with { SizeQuantities = [0, 1, 0] }, MarkerGeometry.Unplaced(trousers, trousers.Marker)), "Bajar"));
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        var mine = MarkerGeometry.Length(doc, doc.Marker);
        stack.Execute(new SetGuestsCommand(MarkerModels.With(doc, trousers, "Pantalón", "", [0, 1, 0], attach: true), "Añadir modelo"));
        Assert.Equal(4, doc.Marker.Placements.Count);
        Assert.Equal(mine + MarkerGeometry.Length(trousers, trousers.Marker), MarkerGeometry.Length(doc, doc.Marker), 3);
        Assert.Empty(MarkerGeometry.Issues(doc, doc.Marker));
        Assert.Empty(MarkerGeometry.Unplaced(doc, doc.Marker));
    }

    [Fact]
    public void Juntar_marcadas_de_distinto_ancho_no_se_puede()
    {
        var other = new UndoStack(trousers);
        other.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(trousers, trousers.Marker with { FabricWidthMm = 1200 }, MarkerGeometry.Unplaced(trousers, trousers.Marker)), "Bajar"));
        Assert.False(MarkerModels.CanAttach(doc, trousers, out var why));
        Assert.Contains("ancho", why);
        Assert.Throws<ArgumentException>(() => MarkerModels.With(doc, trousers, "Pantalón", "", [0, 1, 0], attach: true));
    }

    [Fact]
    public void Las_prendas_y_los_tejidos_de_un_modelo_se_cambian_en_todas_sus_marcadas()
    {
        var guest = Add(0, 2, 0);
        foreach (var fabric in doc.MarkerFabrics)
            stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.MarkerOf(fabric), MarkerGeometry.Unplaced(doc, doc.MarkerOf(fabric))), "Bajar"));
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, guest.Number, [1, 1, 0]), "Prendas"));
        Assert.Equal([1, 1, 0], doc.Guests[0].Quantities);
        Assert.All(doc.Markers, m => Assert.Equal([1, 1, 0], m.Quantities(guest.Number)));
        // Lo que ya no se pide se quita de la tela; lo demás no se mueve.
        Assert.Equal(2 + 2, doc.MarkerOf("Algodón").Placements.Count);
        Assert.Equal(2, MarkerGeometry.Unplaced(doc, doc.MarkerOf("Algodón")).Count);

        // Su forro, con nuestra tela principal; y su tela, aquí no se corta.
        stack.Execute(new SetGuestsCommand(MarkerModels.Changed(doc, guest.Number, "Pantalón corto", new Dictionary<string, string> { ["Tela"] = "", ["forro"] = "Algodón" }), "Tejidos"));
        Assert.Equal("Pantalón corto", doc.Guests[0].Name);
        Assert.Equal(2, doc.MarkerOf("Algodón").Placements.Count);
        Assert.Equal(2 + 8, MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Algodón")).Count);
        Assert.Equal(2, MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Forro")).Count);
        Assert.Throws<ArgumentException>(() => MarkerModels.Ordered(doc, guest.Number, [-1, 0, 0]));

        // Y todo de una vez, en un solo paso que se deshace.
        stack.Execute(new SetGuestsCommand(MarkerModels.Edited(doc, guest.Number, "Bermuda", new Dictionary<string, string> { ["Tela"] = "Algodón", ["forro"] = "Forro" }, [0, 0, 3]), "Modelo"));
        Assert.Equal(2 + 6, MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Algodón")).Count);
        Assert.Equal(2 + 12, MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Forro")).Count);
        stack.Undo();
        Assert.Equal("Pantalón corto", doc.Guests[0].Name);
    }

    [Fact]
    public void Las_prendas_de_nuestro_patron_se_cambian_igual()
    {
        // Sin ninguna marcada empezada, valen para la de todos los tejidos.
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, 0, [0, 1, 2, 0, 0]), "Prendas"));
        Assert.All(doc.MarkerFabrics, f => Assert.Equal([0, 1, 2, 0, 0], doc.MarkerOf(f).SizeQuantities));
        Add(0, 1, 0);
        foreach (var fabric in doc.MarkerFabrics)
            stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.MarkerOf(fabric), MarkerGeometry.Unplaced(doc, doc.MarkerOf(fabric))), "Bajar"));
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, 0, [0, 0, 1, 0, 0]), "Prendas"));
        Assert.Equal(["Delantero 40", "Delantero 40", "Pierna M", "Pierna M"], Names(doc.MarkerOf("Algodón")));
        // Lo que sobra sale de la tela, y lo del otro modelo no se toca.
        Assert.Equal(4, doc.MarkerOf("Algodón").Placements.Count);
        Assert.Empty(MarkerGeometry.Unplaced(doc, doc.MarkerOf("Forro")));
    }

    [Fact]
    public void Se_ve_como_quedaria_antes_de_hacerlo()
    {
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        var before = GbcSerializer.Serialize(doc);
        var now = MarkerModels.Applied(doc, MarkerModels.With(doc, trousers, "Pantalón", "", [0, 1, 0]));
        // Lo que ya está en la tela, en su sitio; lo demás, detrás y sin pisarse.
        var (laid, placed) = MarkerModels.AsLaid(now, "Algodón");
        Assert.Equal((2, 4), (placed, laid.Placements.Count));
        Assert.Equal(doc.Marker.Placements, laid.Placements.Take(2));
        Assert.Empty(MarkerGeometry.Issues(now, laid));
        Assert.Equal((0, 6), (MarkerModels.AsLaid(now, "Forro").Placed, MarkerModels.AsLaid(now, "Forro").Laid.Placements.Count));
        // Y el proyecto sigue como estaba.
        Assert.Equal(before, GbcSerializer.Serialize(doc));
    }

    [Fact]
    public void Volver_a_leer_el_archivo_conserva_lo_colocado()
    {
        var guest = Add(0, 1, 0);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        // En su proyecto se añade una talla por abajo y se borra el bolsillo.
        var other = new UndoStack(trousers);
        other.Execute(new SetSizeTableCommand(["XS", "S", "M", "L"], 2));
        other.Execute(new DeletePieceCommand(pocket));
        stack.Execute(new SetGuestsCommand(MarkerModels.Refreshed(doc, guest.Number, trousers), "Actualizar modelo"));
        var now = Assert.Single(doc.Guests);
        Assert.Equal([0, 0, 1, 0], now.Quantities);
        Assert.Equal([0, 0, 1, 0], doc.Marker.Quantities(guest.Number));
        var kept = doc.Marker.Placements.Where(p => p.Instance.PieceId == guest.IdOf(leg)).ToArray();
        Assert.Equal(2, kept.Length);
        Assert.All(kept, p => Assert.Equal("M", doc.ForMarkers.SizeName(p.Instance)));
    }

    [Fact]
    public void Cambiar_nuestras_tallas_no_toca_las_suyas()
    {
        var guest = Add(0, 1, 0);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        var before = doc.Marker.Placements.Where(p => p.Instance.PieceId >= GuestModel.Step).ToArray();
        stack.Execute(new SetSizeTableCommand(["34", "36", "38", "40", "42", "44"], 3));
        Assert.Equal(before, doc.Marker.Placements.Where(p => p.Instance.PieceId >= GuestModel.Step));
        Assert.Equal(1, doc.Marker.QuantityOf(guest.Number, 1));
    }

    [Fact]
    public void El_costo_se_reparte_por_la_tela_que_ocupa_cada_modelo()
    {
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        Add(0, 1, 0);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        var measure = Costing.Measures(doc).Single(x => x.Fabric == "Algodón");
        Assert.Null(measure.Problem);
        // 2 × 600 × 300 de los nuestros y 2 × 1000 × 250 de los suyos.
        Assert.Equal(MarkerGeometry.Length(doc, doc.Marker) * 360_000 / 860_000, measure.LengthMm, 1);
    }

    [Fact]
    public void Los_rotulos_y_el_codigo_dicen_de_que_modelo_es()
    {
        Add(0, 1, 0);
        var m = MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker));
        Assert.Equal("CHAQUETA Algodón 150 40x1 Pantalón Mx1 261224", MarkerGeometry.SuggestCode(doc, m, new DateTime(2026, 12, 24)));
        var sheet = MarkerPlotting.Build(doc, m, MarkerPlot.Default, new DateTime(2026, 12, 24));
        Assert.Contains(sheet.Texts, t => t.Text.Contains("Pantalón"));
        Assert.Contains(sheet.Texts, t => t.Text.Contains("M × 1"));
    }

    [Fact]
    public void Lo_que_no_vale_se_dice()
    {
        Assert.Throws<ArgumentException>(() => MarkerModels.With(doc, new PatternDocument(), "Vacío", "", [0, 0, 1, 0, 0]));
        Assert.Throws<ArgumentException>(() => MarkerModels.With(doc, trousers, " ", "", [0, 1, 0]));
        Assert.Throws<ArgumentException>(() => MarkerModels.With(doc, trousers, "Pantalón", "", [0, 0, 0]));
    }
}
