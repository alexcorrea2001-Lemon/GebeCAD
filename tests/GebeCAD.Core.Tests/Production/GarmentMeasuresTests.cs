using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Production;

/// <summary>0.47: tabla de medidas de la prenda: se guarda con el patrón, cambia con él y se compara con lo que pide el cliente.</summary>
public class GarmentMeasuresTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42"], 1));
    private readonly UndoStack stack;
    private readonly int piece;
    private readonly IReadOnlyList<int> lines;
    private readonly IReadOnlyList<int> points;

    public GarmentMeasuresTests()
    {
        stack = new UndoStack(doc);
        // 200 × 300; el ancho crece 10 por talla y el alto, 5.
        var g = new AddGeometryCommand([new(0, 0), new(200, 0), new(200, 300), new(0, 300)],
            [.. Enumerable.Range(0, 4).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 4)]))], "C");
        stack.Execute(g);
        (lines, points) = (g.CreatedLineIds, g.CreatedPointIds);
        var create = new CreatePieceCommand(lines, "Delantero", 10);
        stack.Execute(create);
        piece = create.CreatedId;
        stack.Execute(QuickGrade.Make(doc, [piece], [10, 10], [5, 5], false, default));
    }

    private void Put(params GarmentMeasure[] all) => stack.Execute(new SetMeasuresCommand(all));

    private MeasureRow Row(int index = 0) => MeasureTable.Rows(doc)[index];

    private static void Same(double[] expected, IReadOnlyList<double?> actual) => Assert.Equal(expected, actual.Select(v => Math.Round(v!.Value, 6)));

    [Fact]
    public void Largo_de_unas_lineas_en_todas_las_tallas()
    {
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]], times: 2));
        Same([380, 400, 420], Row().Values);
        Put(MeasureTable.OfLines(doc, "Contorno", [lines[0], lines[1]]));
        Same([485, 500, 515], Row().Values);
    }

    [Fact]
    public void Entre_dos_puntos_recto_horizontal_y_vertical()
    {
        Put(MeasureTable.OfPoints(doc, "Diagonal", MeasureKind.Straight, points[0], points[2]),
            MeasureTable.OfPoints(doc, "Ancho", MeasureKind.Horizontal, points[0], points[2]), MeasureTable.OfPoints(doc, "Alto", MeasureKind.Vertical, points[0], points[2]));
        Assert.Equal(Math.Sqrt(200 * 200 + 300 * 300), Row().Values[1]!.Value, 6);
        Same([190, 200, 210], Row(1).Values);
        Same([295, 300, 305], Row(2).Values);
    }

    [Fact]
    public void Cambia_con_el_patron()
    {
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]]));
        stack.Execute(new MovePointCommand(points[1], new Vec2(30, 0)));
        Same([220, 230, 240], Row().Values);
    }

    [Fact]
    public void Si_se_parte_la_linea_sigue_midiendo_lo_mismo()
    {
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]]), MeasureTable.OfLines(doc, "Costado", [lines[1]]));
        stack.Execute(LineEdits.Split(doc, lines[0], true, 60));
        stack.Execute(LineEdits.Split(doc, lines[1], false, 100));
        Same([190, 200, 210], Row().Values);
        Same([295, 300, 305], Row(1).Values);
    }

    [Fact]
    public void Si_se_une_con_la_de_al_lado_tambien()
    {
        stack.Execute(LineEdits.Split(doc, lines[0], true, 60));
        var parts = doc.PieceOf(piece).Edges.Select(e => e.LineId).Where(id => doc.LineOf(id).PointIds.All(p => Math.Abs(doc.PointOf(p).Position.Y) < 1e-9)).ToArray();
        var shorter = parts.MinBy(id => doc.LineLength(doc.LineOf(id)));
        Put(MeasureTable.OfLines(doc, "Trozo", [shorter]));
        stack.Execute(LineEdits.Join(doc, parts));
        // El punto por donde se partió puede desaparecer al unir una recta: entonces se dice, no se inventa.
        var row = Row();
        Assert.True(row.Problem is not null || Math.Abs(row.Values[1]!.Value - 60) < 1e-6);
    }

    [Fact]
    public void Si_se_borra_lo_que_media_lo_dice_y_no_da_un_numero()
    {
        Put(MeasureTable.OfPoints(doc, "Ancho", MeasureKind.Horizontal, points[0], points[2]));
        stack.Execute(new DeletePieceCommand(piece));
        stack.Execute(Deletion.Of(doc, lines, []));
        stack.Execute(Deletion.Of(doc, [], points));
        Assert.All(Row().Values, v => Assert.Null(v));
        Assert.Contains("ya no está", Row().Problem);
    }

    [Fact]
    public void Se_compara_con_lo_pedido_y_su_tolerancia()
    {
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]]) with { Wanted = new Dictionary<string, double> { ["38"] = 190, ["40"] = 204, ["42"] = 230 }, ToleranceMm = 5 });
        var row = Row();
        Assert.Equal([MeasureState.Good, MeasureState.Good, MeasureState.Off], Enumerable.Range(0, 3).Select(row.StateOf));
        Assert.Equal(-20, row.Difference(2)!.Value, 6);
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]]));
        Assert.Equal(MeasureState.None, Row().StateOf(1));
    }

    [Fact]
    public void Se_guarda_y_se_deshace()
    {
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]], 2) with { Wanted = new Dictionary<string, double> { ["40"] = 400 }, ToleranceMm = 3 },
            MeasureTable.OfPoints(doc, "Alto", MeasureKind.Vertical, points[0], points[2]));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Measures, back.Measures);
        Same([380, 400, 420], MeasureTable.Rows(back)[0].Values);
        stack.Undo();
        Assert.Empty(doc.Measures);
    }

    [Fact]
    public void Al_cambiar_el_nombre_de_una_talla_lo_pedido_va_detras()
    {
        Put(MeasureTable.OfLines(doc, "Bajo", [lines[0]]) with { Wanted = new Dictionary<string, double> { ["38"] = 190, ["42"] = 210 } });
        stack.Execute(new SetSizeTableCommand(["S", "40", "42"], 1));
        Assert.Equal(190, doc.Measures[0].Wanted["S"]);
        stack.Execute(new SetSizeTableCommand(["40", "42"], 0));
        Assert.Equal(["42"], doc.Measures[0].Wanted.Keys);
        stack.Undo();
        stack.Undo();
        Assert.Equal(190, doc.Measures[0].Wanted["38"]);
    }

    [Fact]
    public void Tambien_mide_los_largos_y_lo_pedido_sigue_a_su_nombre()
    {
        stack.Execute(new SetSpecialSizesCommand([new Alteration("Largo", new Dictionary<int, Vec2> { [points[2]] = new(0, 1), [points[3]] = new(0, 1) })],
            [new SpecialSize("40 L", "40", new Dictionary<string, double> { ["Largo"] = 40 })]));
        Put(MeasureTable.OfLines(doc, "Costado", [lines[1]]) with { Wanted = new Dictionary<string, double> { ["40 L"] = 340 } });
        Same([295, 300, 305, 340], Row().Values);
        stack.Execute(new SetSpecialSizesCommand(doc.Alterations, [doc.SpecialSizes[0] with { Name = "40 XL" }], new Dictionary<string, string> { ["40 L"] = "40 XL" }));
        Assert.Equal(340, doc.Measures[0].Wanted["40 XL"]);
        stack.Undo();
        Assert.Equal(340, doc.Measures[0].Wanted["40 L"]);
    }

    [Fact]
    public void Lo_que_no_vale_lo_dice()
    {
        var good = MeasureTable.OfLines(doc, "Bajo", [lines[0]]);
        Assert.Contains("nombre", Assert.Throws<ArgumentException>(() => Put(good with { Name = " " })).Message);
        Assert.Contains("repetid", Assert.Throws<ArgumentException>(() => Put(good, good with { Name = "BAJO" })).Message);
        Assert.Throws<ArgumentException>(() => MeasureTable.OfLines(doc, "x", []));
        Assert.Throws<ArgumentException>(() => MeasureTable.OfPoints(doc, "x", MeasureKind.Straight, points[0], points[0]));
        Assert.Throws<ArgumentException>(() => Put(good with { Times = 0 }));
    }

    [Fact]
    public void Para_excel_y_para_imprimir()
    {
        Put(MeasureTable.OfLines(doc, "Bajo; ancho", [lines[0]]) with { Wanted = new Dictionary<string, double> { ["40"] = 210 } });
        var csv = MeasureTable.ToCsv(doc);
        Assert.StartsWith("Medida;38;40;42\n", csv);
        Assert.Contains("\"Bajo; ancho\";19;20;21\n", csv);
        Assert.Contains("Pedido;;21;\n", csv);
        var html = MeasureTable.Html(doc, new DateTime(2026, 12, 23));
        Assert.Contains("Bajo; ancho", html);
        Assert.Contains("20", html);
    }
}
