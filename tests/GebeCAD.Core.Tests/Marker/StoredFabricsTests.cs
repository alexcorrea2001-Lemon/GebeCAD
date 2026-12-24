using System.Text.Json;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Marker;

/// <summary>0.52: telas guardadas con su nombre, como las «Lay Limits» de AccuMark: se ponen una vez y se usan en cualquier patrón.</summary>
public class StoredFabricsTests
{
    private static readonly MarkerSettings Denim = MarkerSettings.Default with
    {
        Code = "M-1", GapMm = 3, SelvedgeMm = 10, Rotate180Allowed = false, FlipAllowed = false, MaxPlies = 60, MaxSpreadMm = 8000, ShrinkLengthPct = 3, Bundling = Bundling.SameWay, Pattern = new FabricPattern(40, 5, 0, 0),
    };

    private readonly PatternDocument doc;
    private readonly UndoStack stack;
    private readonly int front, collar;

    public StoredFabricsTests()
    {
        (doc, stack, front, collar) = Shirt("Delantero", "Cuello");
    }

    private static (PatternDocument, UndoStack, int, int) Shirt(string one, string two)
    {
        var d = new PatternDocument();
        var s = new UndoStack(d);
        int Piece(string name, double x)
        {
            var rect = Construct.Rectangle(new Vec2(x, 0), 500, 300);
            s.Execute(rect);
            var made = new CreatePieceCommand(rect.CreatedLineIds, name);
            s.Execute(made);
            return made.CreatedId;
        }
        return (d, s, Piece(one, 0), Piece(two, 700));
    }

    private StoredFabric Saved()
    {
        stack.Execute(InfoEdits.Piece(doc, collar, new PieceForm("Cuello", "CUELLO", ""))!);
        stack.Execute(new SetMarkerCommand(doc.Marker with
        {
            FabricWidthMm = 1480, Settings = Denim, Limits = new Dictionary<int, PieceLimits> { [collar] = new() { ExtraGapMm = 5, HalfTurn = true }, [front] = new() { Sides = new SideGaps(10, 0, 0, 0, false) } },
        }, "Tela"));
        return StoredFabrics.From(doc, doc.Marker, "Vaquero", 8);
    }

    [Fact]
    public void Se_guarda_todo_lo_de_la_tela_y_lo_de_cada_tipo_de_pieza()
    {
        var saved = Saved();
        Assert.Equal(("Vaquero", 1480.0, 8), (saved.Name, saved.WidthMm, saved.MaxGarments));
        Assert.Equal("", saved.Settings.Code); // el código es de esa marcada, no de la tela
        Assert.Equal(60, saved.Settings.MaxPlies);
        Assert.Equal(["CUELLO", "Delantero"], saved.Limits.Select(l => l.Piece).Order());
    }

    [Fact]
    public void Se_usa_en_otro_patron_y_cada_pieza_encuentra_lo_suyo()
    {
        var saved = Saved();
        // Otro patrón: su cuello se llama de otra manera, pero es de la misma categoría.
        var (other, own, _, tab) = Shirt("Espalda", "Tirilla");
        own.Execute(InfoEdits.Piece(other, tab, new PieceForm("Tirilla", "cuello", ""))!);
        own.Execute(new SetMarkerCommand(other.Marker with { Settings = MarkerSettings.Default with { Code = "SU-CÓDIGO" } }, "Código"));
        own.Execute(new SetGuestsCommand(StoredFabrics.Applied(other, other.Marker.Key, saved), "Tela"));
        Assert.Equal((1480.0, "SU-CÓDIGO", "Vaquero"), (other.Marker.FabricWidthMm, other.Marker.Options.Code, other.Marker.Options.Category));
        Assert.Equal((Denim.GapMm, Denim.Pattern, false), (other.Marker.Options.GapMm, other.Marker.Options.Pattern, other.Marker.Options.Rotate180Allowed));
        Assert.Equal(5, Assert.Single(other.Marker.Limits).Value.ExtraGapMm);
        Assert.Equal(tab, other.Marker.Limits.Keys.Single());
    }

    [Fact]
    public void Vale_para_todas_las_marcadas_de_ese_tejido()
    {
        var saved = Saved();
        stack.Execute(new SetGuestsCommand(new MarkerSet([doc.Marker with { Settings = null, Limits = new Dictionary<int, PieceLimits>() }, doc.Marker with { Number = 2, Settings = Denim with { Code = "DOS", GapMm = 0 } }], null, []), "Dos"));
        stack.Execute(new SetGuestsCommand(StoredFabrics.Applied(doc, new MarkerKey(doc.Marker.Fabric, 2), saved), "Tela"));
        Assert.All(doc.MarkersOf(doc.Marker.Fabric), m => Assert.Equal(3, m.Options.GapMm));
        Assert.Equal(["", "DOS"], doc.MarkersOf(doc.Marker.Fabric).Select(m => m.Options.Code));
        // Lo que se cambia en la ventana de una, también.
        var second = doc.MarkerOf(new MarkerKey(doc.Marker.Fabric, 2));
        stack.Execute(new SetGuestsCommand(StoredFabrics.ForFabric(doc, second with { Settings = second.Options with { GapMm = 9 } }), "Tela"));
        Assert.All(doc.MarkersOf(doc.Marker.Fabric), m => Assert.Equal(9, m.Options.GapMm));
        Assert.Equal(2, doc.MarkersOf(doc.Marker.Fabric).Count);
    }

    [Fact]
    public void Se_guarda_en_el_ordenador_y_vuelve_igual()
    {
        var saved = Saved();
        var back = JsonSerializer.Deserialize<StoredFabric>(JsonSerializer.Serialize(saved))!;
        Assert.Equal(saved.Settings, back.Settings);
        Assert.Equal((saved.Name, saved.WidthMm, saved.MaxGarments), (back.Name, back.WidthMm, back.MaxGarments));
        Assert.Equal(saved.Limits, back.Limits);
    }

    [Fact]
    public void Las_de_antes_solo_llevaban_las_capas_y_el_largo()
    {
        var old = new StoredFabric { Name = "Punto fino", OnlyLimits = true, Settings = MarkerSettings.Default with { MaxPlies = 30, MaxSpreadMm = 5000 } };
        stack.Execute(new SetMarkerCommand(doc.Marker with { Settings = Denim }, "Tela"));
        stack.Execute(new SetGuestsCommand(StoredFabrics.Applied(doc, doc.Marker.Key, old), "Tela"));
        Assert.Equal((30, 3.0, "Punto fino"), (doc.Marker.Options.MaxPlies, doc.Marker.Options.GapMm, doc.Marker.Options.Category));
        // Una lista estropeada se arregla: sin nombre, repetidas o con datos que no valen.
        StoredFabric[] list = [old, old with { Settings = Denim }, new() { Name = " " }, new() { Name = "Mala", Settings = Denim with { GapMm = -4 } }, null!];
        Assert.Equal(["Punto fino"], StoredFabrics.Clean(list).Select(f => f.Name));
        Assert.Equal(["Lino", "Punto fino"], StoredFabrics.With([old], old with { Name = "Lino" }).Select(f => f.Name));
        Assert.Single(StoredFabrics.With([old], old with { Name = "PUNTO FINO" }));
    }
}
