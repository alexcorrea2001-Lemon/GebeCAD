using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Production;

/// <summary>0.52: variantes de un modelo, como las «model options» de AccuMark: la misma blusa con manga larga o corta, sin hacer otro patrón.</summary>
public class VariantsTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front, longSleeve, shortSleeve, collar;

    public VariantsTests()
    {
        stack = new UndoStack(doc);
        (front, longSleeve, shortSleeve, collar) = (Piece("Delantero", 0, 600), Piece("Manga larga", 700, 550), Piece("Manga corta", 1400, 200), Piece("Cuello", 1700, 100));
        stack.Execute(new SetModelCommand(new GarmentModel("Blusa", "", [new Fabric("Principal", 1500, 10), new Fabric("Contraste", 1400, 10)], new Dictionary<int, PieceCut>
        {
            [front] = new("Principal", 2, true, null), [longSleeve] = new("Principal", 2, true, null), [shortSleeve] = new("Principal", 2, true, null), [collar] = new("Principal", 2, false, null),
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

    private static Dictionary<int, PieceCut?> Without(params int[] pieces) => pieces.ToDictionary(p => p, _ => (PieceCut?)null);

    /// <summary>Manga larga, la de siempre, y manga corta con el cuello en otra tela.</summary>
    private void Two() => stack.Execute(new SetModelCommand(doc.Model with
    {
        Variants = [new GarmentVariant(0, "Manga larga", Without(shortSleeve)), new GarmentVariant(1, "Manga corta", new Dictionary<int, PieceCut?> { [longSleeve] = null, [collar] = new("Contraste", 2, false, null) })],
    }));

    private static int Line(int variant) => MarkerBook.LineOfVariant(variant);

    private string[] Pieces(string fabric) => [.. MarkerGeometry.RequiredInstances(doc, doc.MarkerOf(fabric)).Select(i => $"{MarkerBook.ModelOf(i)} {doc.ForMarkers.PieceOf(i.PieceId).Name}").Distinct()];

    [Fact]
    public void Sin_variantes_todo_sigue_igual()
    {
        Assert.Equal([0], doc.ForMarkers.Models.Select(m => m.Number));
        Assert.Equal("Blusa", doc.ForMarkers.Models.Single().Name);
        Assert.Equal(8, MarkerGeometry.RequiredInstances(doc, doc.Marker).Count);
    }

    [Fact]
    public void Cada_variante_se_corta_con_sus_piezas_y_sus_telas()
    {
        Two();
        Assert.Equal([("Blusa, Manga larga", 0), ("Blusa, Manga corta", Line(1))], doc.ForMarkers.Models.Select(m => (m.Name, m.Number)));
        // De serie se corta la primera; de la otra, nada hasta que se pida.
        Assert.Equal(["0 Delantero", "0 Manga larga", "0 Cuello"], Pieces("Principal"));
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, Line(1), [0, 0, 3, 0, 0]), "Prendas"));
        Assert.Equal(["0 Delantero", "0 Manga larga", "0 Cuello", $"{Line(1)} Delantero", $"{Line(1)} Manga corta"], Pieces("Principal"));
        Assert.Equal([$"{Line(1)} Cuello"], Pieces("Contraste"));
        Assert.Equal(6, MarkerGeometry.RequiredInstances(doc, doc.MarkerOf("Contraste")).Count);
        Assert.Equal((4, 0), (MarkerGeometry.Stats(doc, doc.MarkerOf("Principal")).Garments, MarkerGeometry.Issues(doc, doc.Marker).Count));
    }

    [Fact]
    public void Se_coloca_se_rotula_y_se_guarda_como_un_modelo_mas()
    {
        Two();
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, Line(1), [0, 0, 1, 0, 0]), "Prendas"));
        var m = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "Bajar"));
        Assert.Equal(10, doc.Marker.Placements.Count);
        Assert.Empty(MarkerGeometry.Issues(doc, doc.Marker));
        var placed = doc.Marker.Placements.First(p => MarkerBook.ModelOf(p.Instance) == Line(1));
        Assert.Contains(MarkerPlotting.LinesOf(doc, doc.Marker, placed, MarkerPlot.Default with { Data = MarkerData.Model }), l => l.Text == "Blusa, Manga corta");
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Model, back.Model);
        Assert.Equal(doc.Markers, back.Markers);
        Assert.Equal("Contraste", back.Model.Variants[1].Changes[collar]!.Fabric);
    }

    [Fact]
    public void Al_quitar_una_variante_se_va_lo_suyo()
    {
        Two();
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, Line(1), [0, 0, 1, 0, 0]), "Prendas"));
        var m = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "Bajar"));
        stack.Execute(new SetModelCommand(doc.Model with { Variants = [doc.Model.Variants[0]] }));
        Assert.Equal(6, doc.Marker.Placements.Count);
        Assert.Empty(doc.Marker.Quantities(Line(1)));
        stack.Undo();
        Assert.Equal(10, doc.Marker.Placements.Count);
        // Y si una pieza deja de ir en una variante, se quita de la tela solo la de esa.
        stack.Execute(new SetModelCommand(doc.Model with { Variants = [doc.Model.Variants[0], doc.Model.Variants[1] with { Changes = Without(longSleeve, shortSleeve, collar) }] }));
        Assert.Equal(8, doc.Marker.Placements.Count);
    }

    [Fact]
    public void Lo_que_no_vale_se_dice()
    {
        void Bad(string why, params GarmentVariant[] variants) => Assert.Contains(why, Assert.Throws<ArgumentException>(() => stack.Execute(new SetModelCommand(doc.Model with { Variants = variants }))).Message);
        Bad("nombre", new(0, "Larga", Without()), new(1, " ", Without()));
        Bad("se llaman igual", new(0, "Larga", Without()), new(1, "larga", Without()));
        Bad("ninguna pieza", new(0, "Larga", Without()), new(1, "Nada", Without(front, longSleeve, shortSleeve, collar)));
        Bad("entre 1 y", new(0, "Larga", Without()), new(1, "Corta", new Dictionary<int, PieceCut?> { [collar] = new("Contraste", 0, false, null) }));
    }

    [Fact]
    public void Va_detras_de_las_piezas_los_tejidos_y_las_tallas()
    {
        Two();
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, Line(1), [0, 0, 3, 0, 1]), "Prendas"));
        // Se borra una pieza: su cambio desaparece.
        var kept = doc.Model with { Fabrics = [doc.Model.Fabrics[0], new Fabric("Popelín", 1400, 10)] };
        stack.Execute(new SetModelCommand(kept));
        Assert.Equal("Popelín", doc.Model.Variants[1].Changes[collar]!.Fabric); // el tejido cambia de nombre y la variante lo sigue
        // Con otra tabla de tallas, cada prenda sigue siendo de la suya.
        stack.Execute(new SetSizeTableCommand(["38", "40", "42", "44"], 1));
        Assert.Equal([0, 3, 0, 1], doc.MarkerOf("Principal").Quantities(Line(1)));
    }

    [Fact]
    public void Un_modelo_anadido_puede_venir_en_una_de_sus_variantes()
    {
        Two();
        var other = doc.CloneApart();
        var skirt = new PatternDocument();
        var own = new UndoStack(skirt);
        var rect = Construct.Rectangle(Vec2.Zero, 500, 400);
        own.Execute(rect);
        own.Execute(new CreatePieceCommand(rect.CreatedLineIds, "Falda", seamMm: 0));
        own.Execute(new SetGuestsCommand(MarkerModels.With(skirt, other, "Blusa corta", "", [0, 0, 1, 0, 0], variant: 1), "Añadir"));
        own.Execute(new SetGuestsCommand(MarkerModels.With(skirt, other, "Blusa larga", "", [0, 0, 1, 0, 0], variant: 0), "Añadir"));
        string[] names = [.. MarkerGeometry.RequiredInstances(skirt, skirt.Marker).Select(i => $"{MarkerBook.ModelOf(i)} {skirt.ForMarkers.PieceOf(i.PieceId).Name}").Distinct()];
        Assert.Equal(["0 Falda", "1 Delantero", "1 Manga corta", "1 Cuello", "2 Delantero", "2 Manga larga", "2 Cuello"], names);
        Assert.Equal(1, GbcSerializer.Deserialize(GbcSerializer.Serialize(skirt)).Guests[0].Variant);
        // Se puede cambiar después: lo que ya no lleva se quita de la tela.
        own.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(skirt, skirt.Marker, MarkerGeometry.Unplaced(skirt, skirt.Marker)), "Bajar"));
        own.Execute(new SetGuestsCommand(MarkerModels.Changed(skirt, 1, "Blusa corta", skirt.Guests[0].Fabrics, 0), "Cambiar"));
        Assert.DoesNotContain(skirt.Marker.Placements, p => p.Instance.PieceId == GuestModel.Step + shortSleeve);
        Assert.Contains(MarkerGeometry.Unplaced(skirt, skirt.Marker), i => i.PieceId == GuestModel.Step + longSleeve);
    }

    [Fact]
    public void El_costo_es_el_de_cada_variante()
    {
        Two();
        // Sin orden, una prenda de la primera: delantero, manga larga y cuello.
        var sheet = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        var area = 2 * (600 + 550 + 100) * 300;
        Assert.Equal(area / 1500.0 / 0.8, sheet.Fabrics[0].LengthMm, 3);
        Assert.Equal(["Manga larga", "Manga corta"], sheet.Variants.Select(v => v.Name));
        Assert.Equal(sheet.PerGarment!.Value, sheet.Variants[0].PerGarment!.Value, 6);
        var cheap = 2 * (600 + 200) * 300 / 1500.0 / 0.8 / 1000 * 10 + 2 * 100 * 300 / 1400.0 / 0.8 / 1000 * 10;
        Assert.Equal(cheap, sheet.Variants[1].PerGarment!.Value, 6);
    }
}
