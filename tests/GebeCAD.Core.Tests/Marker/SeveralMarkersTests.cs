using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.52: un tejido puede tener varias marcadas, una detrás de otra, como las que salen de repartir una orden.</summary>
public class SeveralMarkersTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public SeveralMarkersTests()
    {
        stack = new UndoStack(doc);
        var (front, pocket) = (Piece("Delantero", 0), Piece("Bolsillo", 700));
        stack.Execute(new SetModelCommand(new GarmentModel("Blusa", "", [new Fabric("Principal", 1500), new Fabric("Forro", 1400)], new Dictionary<int, PieceCut>
        {
            [front] = new("Principal", 1, false, null), [pocket] = new("Forro", 1, false, null),
        }, [])));
    }

    private int Piece(string name, double x)
    {
        var rect = Construct.Rectangle(new Vec2(x, 0), 500, 300);
        stack.Execute(rect);
        var made = new CreatePieceCommand(rect.CreatedLineIds, name);
        stack.Execute(made);
        return made.CreatedId;
    }

    private void Two() => stack.Execute(new SetGuestsCommand(new MarkerSet(
    [
        doc.MarkerOf("Principal") with { SizeQuantities = [1, 1, 0, 0, 0] },
        doc.MarkerOf("Principal") with { Number = 2, SizeQuantities = [0, 0, 1, 0, 0], Times = new Dictionary<string, int> { ["Rojo"] = 12, ["Azul"] = 8 } },
    ], null, []), "Dos"));

    [Fact]
    public void Un_tejido_puede_tener_varias_marcadas()
    {
        Assert.Equal([new MarkerKey("Principal"), new MarkerKey("Forro")], doc.MarkerKeys);
        Assert.Equal("Principal", doc.NameOf(new MarkerKey("Principal")));
        Two();
        Assert.Equal([new MarkerKey("Principal", 1), new MarkerKey("Principal", 2), new MarkerKey("Forro")], doc.MarkerKeys);
        Assert.Equal(["Principal 1", "Principal 2", "Forro"], doc.MarkerKeys.Select(doc.NameOf));
        Assert.Equal(["Principal", "Forro"], doc.MarkerFabrics);
        Assert.Equal(2, doc.MarkersOf("Principal").Count);
        Assert.Equal(1, doc.MarkerOf(new MarkerKey("Principal", 2)).QuantityOf(2));
        Assert.Equal(20, doc.MarkerOf(new MarkerKey("Principal", 2)).Repeats);
    }

    [Fact]
    public void Cada_una_se_ve_y_se_cambia_por_separado()
    {
        Two();
        doc.ShowMarker(new MarkerKey("Principal", 2));
        Assert.Equal(2, doc.Marker.Number);
        var first = doc.MarkerOf("Principal");
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, doc.Marker, MarkerGeometry.Unplaced(doc, doc.Marker)), "Bajar"));
        Assert.Single(doc.Marker.Placements);
        Assert.Equal(2, doc.Marker.Number);
        Assert.Equal(first, doc.MarkerOf("Principal"));
        // Una que ya no está: la primera del tejido.
        doc.ShowMarker(new MarkerKey("Principal", 7));
        Assert.Equal(new MarkerKey("Principal", 1), doc.Marker.Key);
    }

    [Fact]
    public void Van_detras_de_su_tejido_al_cambiarle_el_nombre()
    {
        Two();
        doc.ShowMarker(new MarkerKey("Principal", 2));
        stack.Execute(new SetModelCommand(doc.Model with { Fabrics = [new Fabric("Popelín", 1500), doc.Model.Fabrics[1]], Cuts = doc.Model.Cuts.ToDictionary(c => c.Key, c => c.Value with { Fabric = c.Value.Fabric == "Principal" ? "Popelín" : c.Value.Fabric }) }));
        Assert.Equal(new MarkerKey("Popelín", 2), doc.Marker.Key);
        Assert.Equal(2, doc.MarkersOf("Popelín").Count);
        stack.Undo();
        Assert.Equal(new MarkerKey("Principal", 2), doc.Marker.Key);
    }

    [Fact]
    public void Se_guardan_y_se_vuelven_a_abrir()
    {
        Two();
        doc.ShowMarker(new MarkerKey("Principal", 2));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Markers, back.Markers);
        Assert.Equal(new MarkerKey("Principal", 2), back.Marker.Key);
        Assert.Equal(12, back.Marker.Times["Rojo"]);
        // Dos con el mismo número no valen.
        var bad = GbcSerializer.Serialize(doc).Replace("\"number\": 2", "\"number\": 1", StringComparison.Ordinal);
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(bad));
    }

    [Fact]
    public void Las_prendas_escritas_para_un_modelo_van_solo_a_la_que_se_ve()
    {
        Two();
        doc.ShowMarker(new MarkerKey("Principal", 2));
        stack.Execute(new SetGuestsCommand(MarkerModels.Ordered(doc, 0, [0, 0, 5, 0, 0]), "Prendas"));
        Assert.Equal([1, 1, 0, 0, 0], doc.MarkerOf("Principal").SizeQuantities);
        Assert.Equal([0, 0, 5, 0, 0], doc.MarkerOf(new MarkerKey("Principal", 2)).SizeQuantities);
        // Un modelo que se añade, igual.
        stack.Execute(new SetGuestsCommand(MarkerModels.With(doc, doc.CloneApart(), "Otra", "", [0, 0, 1, 0, 0]), "Añadir"));
        Assert.Equal((0, 1), (doc.MarkerOf("Principal").Quantities(1).Sum(), doc.MarkerOf(new MarkerKey("Principal", 2)).Quantities(1).Sum()));
    }
}
