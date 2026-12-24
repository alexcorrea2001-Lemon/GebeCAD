using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.45: largos dentro de una talla (corto, normal, largo) y arreglos a medida, como las reglas de arreglo y los códigos de talla de AccuMark.</summary>
public class SpecialSizesTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int leg;               // pierna de 300 de ancho × 1000 de alto, con el costado curvo
    private readonly int[] points;          // 0 y 1 abajo (el bajo), 2 arriba a la derecha, 3 arriba a la izquierda, 4 en medio del costado
    private readonly int side;

    public SpecialSizesTests()
    {
        stack = new UndoStack(doc);
        var draw = AddGeometryCommand.WithCorners([new(0, 0), new(300, 0), new(300, 1000), new(0, 1000), new(320, 400)],
            [.. new[] { new[] { 0, 1 }, new[] { 1, 4, 2 }, new[] { 2, 3 }, new[] { 3, 0 } }.Select(l => (l.Length > 2 ? LineKind.Curve : LineKind.Straight, (IReadOnlyList<VertexRef>)[.. l.Select(VertexRef.New)], (IReadOnlyCollection<int>)Array.Empty<int>()))], "Pierna");
        stack.Execute(draw);
        points = [.. draw.CreatedPointIds];
        side = draw.CreatedLineIds[1];
        stack.Execute(PieceEdits.CreateTrace(doc, draw.CreatedLineIds, [], null, 0, "Pierna"));
        leg = doc.Pieces[^1].Id;
        // Crece 10 a lo ancho por talla.
        stack.Execute(new SetGradeCommand(points[1], [.. Enumerable.Repeat(new Vec2(10, 0), 4)]));
        stack.Execute(new SetGradeCommand(points[2], [.. Enumerable.Repeat(new Vec2(10, 0), 4)]));
    }

    private Alteration Length => new("Largo", new Dictionary<int, Vec2> { [points[0]] = new(0, -1), [points[1]] = new(0, -1) });
    private Alteration Waist => new("Cintura", new Dictionary<int, Vec2> { [points[2]] = new(0.25, 0) });

    private static SpecialSize S(string name, string size, params (string Alteration, double Mm)[] amounts) => new(name, size, amounts.ToDictionary(a => a.Alteration, a => a.Mm));

    private void Set(IReadOnlyList<Alteration> alterations, params SpecialSize[] sizes) => stack.Execute(new SetSpecialSizesCommand(alterations, sizes));

    private Vec2 At(int point, string size) => doc.ForSize(doc.CutSizes.Names.ToList().IndexOf(size)).PointOf(points[point]).Position;

    [Fact]
    public void Sale_de_su_talla_y_mueve_cada_punto_su_parte()
    {
        Set([Length, Waist], S("42 L", "42", ("Largo", 50)), S("Ana", "38", ("Largo", -20), ("Cintura", 40)));
        Assert.Equal(["36", "38", "40", "42", "44", "42 L", "Ana"], doc.CutSizes.Names);
        Assert.Equal(5, doc.Sizes.Count); // la tabla de tallas no cambia
        Assert.Equal(new Vec2(0, -50), At(0, "42 L"));
        Assert.Equal(new Vec2(310, -50), At(1, "42 L"));
        Assert.Equal(new Vec2(310, 1000), At(2, "42 L"));
        Assert.Equal(new Vec2(0, 20), At(0, "Ana"));
        Assert.Equal(new Vec2(300, 1000), At(2, "Ana")); // −10 de la talla y +10 de la cuarta parte de la cintura
        Assert.Equal(new Vec2(310, 0), At(1, "42")); // la talla normal, como siempre
    }

    /// <summary>Un punto de en medio de una curva, sin decir nada de él, se mueve en proporción entre los de las puntas.</summary>
    [Fact]
    public void Los_puntos_de_en_medio_van_detras()
    {
        Set([Length], S("40 L", "40", ("Largo", 100)));
        var middle = At(4, "40 L");
        Assert.Equal(320, middle.X, 6);
        Assert.InRange(middle.Y, 330, 345); // a unos cuatro décimos del camino: baja unos seis décimos de lo que baja el bajo
        // Si se le dice que se quede, se queda.
        Set([new("Largo", new Dictionary<int, Vec2>(Length.Points) { [points[4]] = Vec2.Zero })], S("40 L", "40", ("Largo", 100)));
        Assert.Equal(new Vec2(320, 400), At(4, "40 L"));
    }

    [Fact]
    public void Los_piquetes_siguen_en_su_sitio()
    {
        stack.Execute(new AddNotchCommand(leg, side, 200));
        Set([Length], S("40 L", "40", ("Largo", 100)));
        var sized = doc.ForSize(5);
        var (before, after) = (doc.PieceOf(leg).Notches[0].AlongMm, sized.PieceOf(leg).Notches[0].AlongMm);
        Assert.True(after > before + 5); // la parte de abajo se ha estirado
        Assert.True(after < before + 60);
    }

    [Fact]
    public void Se_piden_se_marcan_y_cuestan_como_cualquier_talla()
    {
        stack.Execute(new SetModelCommand(new GarmentModel("R", "", [new Fabric("Principal", 1500, 10)], new Dictionary<int, PieceCut> { [leg] = new("Principal", 2, true, ["40"]) }, [])));
        Set([Length], S("40 L", "40", ("Largo", 100)), S("42 L", "42", ("Largo", 100)));
        var order = ProductionOrder.CreateDefault(doc) with { Quantities = new Dictionary<string, int> { ["40"] = 1, ["40 L"] = 2 } };
        Assert.Null(order.Validate(doc));
        stack.Execute(new SetOrderCommand(order));
        Assert.Equal(6, Cutting.PiecesToCut(doc, doc.Order!)[0].Total);
        Assert.True(Cutting.CutsInSize(doc, leg, 5)); // se corta en la 40, y la 40 L es una 40
        Assert.False(Cutting.CutsInSize(doc, leg, 6));
        var m = OrderPlan.Applied(doc, OrderPlan.All(doc, doc.Order!)).All[0];
        Assert.Equal(6, MarkerGeometry.RequiredInstances(doc, m).Count);
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "M"));
        Assert.Empty(MarkerGeometry.Issues(doc, doc.Marker));
        Assert.Contains("40 Lx2", MarkerGeometry.SuggestCode(doc, doc.Marker, new DateTime(2026, 12, 23)));
        var cost = Costing.Of(doc, doc.Model.Fabrics, Costing.Measures(doc));
        Assert.Equal((3, CostSource.Marker), (cost.Garments, cost.Fabrics[0].Source));
        Assert.True(cost.Fabrics[0].PerSizeMm[5] > cost.Fabrics[0].PerSizeMm[2] * 1.05);
        Assert.Contains("40 L", OrderSheet.Html(doc, doc.Order!, DateTime.Now));
        var sheet = PiecePlotting.Build(doc, PiecePlot.Default with { Sizes = PlotSizes.Chosen, Chosen = "40 L" }, DateTime.Now);
        Assert.NotEmpty(sheet.Sheet.Paths);
        Assert.Contains("40 L", AamaDxf.Write(doc, new DxfOptions(DxfFlavor.Aama, true, "R"), DateTime.Now));
    }

    [Fact]
    public void Un_largo_para_todas_las_tallas_de_una_vez()
    {
        var made = SpecialSizes.ForAll(doc, [], "L", new Dictionary<string, double> { ["Largo"] = 50 });
        Assert.Equal(["36 L", "38 L", "40 L", "42 L", "44 L"], made.Select(s => s.Name));
        Assert.All(made, s => Assert.Equal(50, s.Amounts["Largo"]));
        // Si ya estaba, se cambia lo que mide y no se repite.
        var again = SpecialSizes.ForAll(doc, made, "l", new Dictionary<string, double> { ["Largo"] = 60 });
        Assert.Equal(5, again.Count);
        Assert.All(again, s => Assert.Equal(60, s.Amounts["Largo"]));
    }

    [Fact]
    public void Se_sabe_que_tallas_son_de_un_largo()
    {
        Assert.Equal("L", SpecialSizes.SuffixOf(S("40 L", "40")));
        Assert.Equal("extra largo", SpecialSizes.SuffixOf(S("40 extra largo", "40")));
        Assert.Null(SpecialSizes.SuffixOf(S("40 L", "42"))); // el nombre no es el de su talla
        Assert.Null(SpecialSizes.SuffixOf(S("Ana", "40")));
        Assert.Null(SpecialSizes.SuffixOf(S("40 L", "40") with { Custom = true }));
    }

    [Theory]
    [InlineData("2", "Cintura", "40", 20)]
    [InlineData("-1,5", "Cintura", "40", -15)]
    [InlineData("+3", "Cintura", "42", 30)]
    [InlineData("=76", "Cintura", "40", 40)]  // la 40 mide 72: hacen falta 4 más
    [InlineData("= 74", "Cintura", "42", -20)] // la 42 mide 76
    [InlineData("", "Cintura", "40", 0)]
    public void Se_escribe_lo_que_se_cambia_o_lo_que_mide_el_cliente(string text, string alteration, string size, double mm)
    {
        var waist = Waist with { Measures = new Dictionary<string, double> { ["40"] = 720, ["42"] = 760 } };
        Assert.Equal(alteration, waist.Name);
        Assert.Equal(mm, SpecialSizes.ParseAmount(text, waist, size), 6);
    }

    [Fact]
    public void Lo_mal_escrito_se_explica()
    {
        Assert.Contains("mide", Assert.Throws<ArgumentException>(() => SpecialSizes.ParseAmount("=76", Waist, "40")).Message);
        Assert.Throws<ArgumentException>(() => SpecialSizes.ParseAmount("mucho", Waist, "40"));
        Assert.Throws<ArgumentException>(() => Set([Length], S("40", "40"))); // ya hay una talla que se llama así
        Assert.Throws<ArgumentException>(() => Set([Length], S("A", "40"), S("a", "42")));
        Assert.Throws<ArgumentException>(() => Set([Length], S("A", "50")));
        Assert.Throws<ArgumentException>(() => Set([Length], S("A", "40", ("Cintura", 10))));
        Assert.Throws<ArgumentException>(() => Set([Length, Length]));
        Assert.Throws<ArgumentException>(() => Set([Length], S("", "40")));
    }

    /// <summary>La marcada apunta las tallas por su sitio: al quitar una especial o añadir una talla normal, cada pieza sigue siendo de la suya.</summary>
    [Fact]
    public void La_marcada_y_la_orden_van_detras_al_cambiar_las_tallas()
    {
        Set([Length], S("40 C", "40", ("Largo", -50)), S("40 L", "40", ("Largo", 50)));
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Quantities = new Dictionary<string, int> { ["40 C"] = 1, ["40 L"] = 3 } }));
        var m = doc.Marker with { SizeQuantities = [0, 0, 1, 0, 0, 1, 2] };
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "M"));
        Assert.Equal(4, doc.Marker.Placements.Count);

        Set([Length], S("40 L", "40", ("Largo", 50)));
        Assert.Equal([0, 0, 1, 0, 0, 2], doc.Marker.SizeQuantities);
        Assert.Equal([2, 5, 5], doc.Marker.Placements.Select(p => p.Instance.SizeIndex).Order());
        Assert.Equal(["40 L"], doc.Order!.Quantities.Keys);

        stack.Execute(new SetSizeTableCommand([.. doc.Sizes.Names, "46"], 2));
        Assert.Equal([0, 0, 1, 0, 0, 0, 2], doc.Marker.SizeQuantities);
        Assert.Equal([2, 6, 6], doc.Marker.Placements.Select(p => p.Instance.SizeIndex).Order());

        stack.Execute(new SetSizeTableCommand(["36", "38", "42", "44"], 2)); // sin la 40 no puede haber 40 L
        Assert.Empty(doc.SpecialSizes);
        Assert.Empty(doc.Marker.Placements);
        for (var i = 0; i < 3; i++) stack.Undo();
        Assert.Equal(["40 C", "40 L"], doc.SpecialSizes.Select(s => s.Name));
        Assert.Equal(4, doc.Marker.Placements.Count);
        Assert.Equal(2, doc.Order!.Quantities.Count);
    }

    [Fact]
    public void Con_otro_nombre_sigue_siendo_la_misma()
    {
        Set([Length], S("40 L", "40", ("Largo", 50)));
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Quantities = new Dictionary<string, int> { ["40 L"] = 3 } }));
        var m = doc.Marker with { SizeQuantities = [0, 0, 0, 0, 0, 2] };
        stack.Execute(new SetMarkerCommand(MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), "M"));
        stack.Execute(new SetSpecialSizesCommand([Length], [S("Ana", "38", ("Largo", 10)), S("40 Largo", "40", ("Largo", 50))], new Dictionary<string, string> { ["40 L"] = "40 Largo" }));
        Assert.Equal(3, doc.Order!.Quantities["40 Largo"]);
        Assert.Equal([0, 0, 0, 0, 0, 0, 2], doc.Marker.SizeQuantities);
        Assert.Equal([6, 6], doc.Marker.Placements.Select(p => p.Instance.SizeIndex));
    }

    [Fact]
    public void Puntos_de_un_arreglo()
    {
        var one = SpecialSizes.WithPoints([], "Largo", [points[0], points[1]], new Vec2(0, -1));
        Assert.Equal(2, one[0].Points.Count);
        var two = SpecialSizes.WithPoints(one, "largo", [points[1]], new Vec2(0, -0.5)); // sin repetir el arreglo, aunque se escriba distinto
        Assert.Equal((1, "Largo", new Vec2(0, -0.5)), (two.Count, two[0].Name, two[0].Points[points[1]]));
        Assert.Single(SpecialSizes.WithoutPoints(two, "Largo", [points[0]])[0].Points);
        Assert.Throws<ArgumentException>(() => SpecialSizes.WithPoints([], " ", [points[0]], new Vec2(0, 1)));
    }

    [Fact]
    public void Se_guarda_y_se_abre()
    {
        Set([Length with { Measures = new Dictionary<string, double> { ["40"] = 1000 } }, Waist], S("40 L", "40", ("Largo", 50)), S("Ana", "38", ("Largo", -20), ("Cintura", 40)) with { Custom = true });
        stack.Execute(new SetOrderCommand(ProductionOrder.CreateDefault(doc) with { Quantities = new Dictionary<string, int> { ["Ana"] = 1 } }));
        stack.Execute(new SetMarkerCommand(doc.Marker with { SizeQuantities = [0, 0, 0, 0, 0, 0, 1], Placements = [new Placement(new MarkerInstance(leg, 6, 0), Vec2.Zero, false, false)] }, "M"));
        var json = GbcSerializer.Serialize(doc);
        var back = GbcSerializer.Deserialize(json);
        Assert.Equal(doc.SpecialSizes, back.SpecialSizes);
        Assert.Equal(doc.Alterations, back.Alterations);
        Assert.Equal(doc.Marker, back.Marker);
        Assert.Equal(1, back.Order!.QuantityOf("Ana"));
        Assert.Equal(json, GbcSerializer.Serialize(back));
        Assert.True(back.SpecialSizes[1].Custom);
        Assert.Throws<GbcFormatException>(() => GbcSerializer.Deserialize(json.Replace("\"size\": \"38\"", "\"size\": \"37\"")));
    }

    /// <summary>Al girar la pieza, lo que bajaba por la pierna sigue bajando por ella.</summary>
    [Fact]
    public void El_arreglo_gira_con_la_pieza()
    {
        Set([Length], S("40 L", "40", ("Largo", 100)));
        double Tall(PatternDocument d) => Polygon.Perimeter(d.PieceCutLine(d.PieceOf(leg)));
        var before = Tall(doc.ForSize(5));
        stack.Execute(PieceMoves.Rotate(doc, leg, 90, Vec2.Zero));
        Assert.Equal(before, Tall(doc.ForSize(5)), 3);
        Assert.Equal(1, Math.Abs(doc.Alterations[0].Points[points[0]].X), 6);
        stack.Undo();
        Assert.Equal(new Vec2(0, -1), doc.Alterations[0].Points[points[0]]);
    }

    /// <summary>Al borrar un punto, el arreglo sigue con los demás.</summary>
    [Fact]
    public void Un_punto_que_ya_no_esta_no_estorba()
    {
        Set([new("Largo", new Dictionary<int, Vec2>(Length.Points) { [9999] = new(0, 1) })], S("40 L", "40", ("Largo", 50)));
        Assert.Equal(new Vec2(0, -50), At(0, "40 L"));
        Assert.Equal(2, doc.Alterations[0].Points.Count);
    }
}
