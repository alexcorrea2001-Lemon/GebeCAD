using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Tests.Output;

/// <summary>0.22 Salida: DXF AAMA/ASTM (exportar e importar), plotter HP-GL e impresión a escala real en hojas.</summary>
public class OutputTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int front;

    public OutputTests()
    {
        stack = new UndoStack(doc);
        // Delantero: 200 × 300 con un lado curvo, margen 1 cm, un piquete, un taladro y una línea interna.
        var pts = new[] { new Vec2(0, 0), new Vec2(200, 0), new Vec2(200, 300), new Vec2(100, 330), new Vec2(0, 300) };
        var outline = new AddGeometryCommand(pts,
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
            (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]),
            (LineKind.Curve, [VertexRef.New(2), VertexRef.New(3), VertexRef.New(4)]),
            (LineKind.Straight, [VertexRef.New(4), VertexRef.New(0)]),
        ], "Contorno");
        stack.Execute(outline);
        var inner = Construct.Line((null, new Vec2(50, 100)), (null, new Vec2(150, 100)));
        stack.Execute(inner);
        var create = PieceEdits.CreateTrace(doc, outline.CreatedLineIds, inner.CreatedLineIds, null, 10, "Delantero");
        stack.Execute(create);
        front = doc.Pieces[0].Id;
        stack.Execute(new AddNotchCommand(front, outline.CreatedLineIds[0], 80));
        stack.Execute(new AddDrillCommand(front, new Vec2(100, 200), 3));
        stack.Execute(new SetModelCommand(GarmentModel.Empty with { Reference = "CH-12", Fabrics = [new Fabric("Principal", 1500)], Cuts = new Dictionary<int, PieceCut> { [front] = new("Principal", 2, true, null) } }));
    }

    private static readonly DateTime When = new(2026, 12, 17, 10, 30, 0);

    private static int Count(string text, string part)
    {
        var n = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    // ── DXF ─────────────────────────────────────────────────────────────

    [Fact]
    public void Dxf_aama_lleva_el_texto_del_modelo_y_de_cada_pieza()
    {
        var dxf = AamaDxf.Write(doc, new DxfOptions(DxfFlavor.Aama, AllSizes: false, "Chaqueta"), When);
        Assert.Contains("Style Name: Chaqueta", dxf);
        Assert.Contains("Sample Size: 40", dxf);
        Assert.Contains("Units: METRIC", dxf);
        Assert.Contains("Piece Name: Delantero", dxf);
        Assert.Contains("Size: 40", dxf);
        Assert.Contains("Quantity: 2", dxf);
        Assert.Contains("Category: Principal", dxf);
        Assert.Equal(1, Count(dxf, "\nBLOCK\n"));
        Assert.Equal(1, Count(dxf, "\nINSERT\n"));
        foreach (var layer in new[] { "1", "2", "4", "7", "8", "13", "14" }) Assert.Contains($"\n  8\n{layer}\n", dxf);
        Assert.DoesNotContain("\n  8\n84\n", dxf);
        Assert.EndsWith("EOF\n", dxf);
    }

    [Fact]
    public void Dxf_astm_con_todas_las_tallas_y_cantidad_por_lados()
    {
        var dxf = AamaDxf.Write(doc, new DxfOptions(DxfFlavor.Astm, AllSizes: true, "Chaqueta"), When);
        Assert.Equal(doc.Sizes.Count, Count(dxf, "\nBLOCK\n"));
        Assert.Contains("Quantity: 1,1", dxf);     // par: una derecha y una izquierda
        Assert.Contains("\n  8\n84\n", dxf);        // curvas de validación del contorno (ASTM)
        foreach (var size in doc.Sizes.Names) Assert.Contains($"Size: {size}", dxf);
    }

    [Fact]
    public void Dxf_ida_y_vuelta_conserva_la_pieza()
    {
        var dxf = AamaDxf.Write(doc, new DxfOptions(DxfFlavor.Aama, AllSizes: true, "Chaqueta"), When);
        var result = AamaDxf.Read(dxf);
        var back = result.Document;
        var piece = Assert.Single(back.Pieces);
        Assert.Equal("Delantero", piece.Name);
        Assert.Equal(10, piece.SeamMm.Average(), 1);
        var area = Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.PieceOf(front))));
        Assert.Equal(area, Math.Abs(Polygon.SignedArea(back.PieceSewLine(piece))), area * 0.005);
        Assert.Single(piece.Notches);
        Assert.Single(piece.Drills);
        Assert.Single(piece.Internals);
        var g = piece.GrainEnd - piece.GrainStart;
        var g0 = doc.PieceOf(front).GrainEnd - doc.PieceOf(front).GrainStart;
        Assert.True(Math.Abs(Math.Atan2(g.Y, g.X) - Math.Atan2(g0.Y, g0.X)) < 1e-6);
        Assert.Equal("40", back.Sizes.BaseName);
        Assert.Contains("talla base", result.Note);
    }

    [Fact]
    public void Dxf_a_mano_en_pulgadas_con_lwpolyline()
    {
        var dxf = string.Join("\n", [
            "0", "SECTION", "2", "BLOCKS",
            "0", "BLOCK", "8", "0", "2", "BOLSILLO", "70", "0", "10", "0", "20", "0",
            "0", "LWPOLYLINE", "8", "1", "90", "4", "70", "1", "10", "0", "20", "0", "10", "2", "20", "0", "10", "2", "20", "1", "10", "0", "20", "1",
            "0", "TEXT", "8", "1", "10", "0", "20", "0", "40", "0.1", "1", "Piece Name: Bolsillo",
            "0", "ENDBLK",
            "0", "ENDSEC",
            "0", "SECTION", "2", "ENTITIES",
            "0", "TEXT", "8", "1", "10", "0", "20", "0", "40", "0.1", "1", "Units: ENGLISH",
            "0", "INSERT", "8", "1", "2", "BOLSILLO", "10", "5", "20", "0",
            "0", "ENDSEC", "0", "EOF", ""]);
        var back = AamaDxf.Read(dxf).Document;
        var piece = Assert.Single(back.Pieces);
        Assert.Equal("Bolsillo", piece.Name);
        var cut = back.PieceCutLine(piece);
        Assert.Equal(50.8, cut.Max(p => p.X) - cut.Min(p => p.X), 6);
        Assert.Equal(25.4, cut.Max(p => p.Y) - cut.Min(p => p.Y), 6);
        Assert.Equal(127, cut.Min(p => p.X), 6); // INSERT en x = 5"
    }

    [Fact]
    public void Dxf_sin_piezas_lo_explica() =>
        Assert.Contains("piezas", Assert.Throws<ArgumentException>(() => AamaDxf.Read("0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n")).Message);

    // ── Plotter e impresión ─────────────────────────────────────────────

    [Fact]
    public void Plt_a_escala_con_40_unidades_por_mm()
    {
        var sheet = PiecePlotting.Build(doc, PiecePlot.Default, When).Sheet;
        var plt = Hpgl.Write(sheet);
        Assert.StartsWith("IN;", plt);
        var b = sheet.Bounds;
        // El corte va de x = −10 a x = 210 mm: 220 mm × 40 = 8800 unidades desde el origen.
        Assert.Equal(220, b.Max.X - b.Min.X, 1);
        Assert.Contains("PD8800,", plt);
        Assert.Contains("LBDelantero", plt);
    }

    [Fact]
    public void Marcada_al_plotter_con_su_marco()
    {
        stack.Execute(new SetMarkerCommand(doc.Marker with { Placements = [new Placement(new MarkerInstance(front, 2, 0), new Vec2(10, 10), false, false)] }, "M"));
        var frame = Assert.Single(MarkerPlotting.Build(doc, doc.Marker, MarkerPlot.Default, When).Paths, p => p.Kind == PlotKind.Frame);
        Assert.Equal(doc.Marker.FabricWidthMm, frame.Points.Max(p => p.Y) - frame.Points.Min(p => p.Y), 6);
    }

    [Fact]
    public void Hojas_para_imprimir_a_escala_real()
    {
        var tiles = PrintTiles.Layout(new Vec2(0, 0), new Vec2(500, 300), pageWidthMm: 190, pageHeightMm: 277, overlapMm: 10);
        Assert.Equal(3 * 2, tiles.Count);
        Assert.Equal((0, 0), (tiles[0].Row, tiles[0].Col));
        Assert.Equal(180, tiles[1].Origin.X, 6);   // cada hoja avanza su ancho menos el solape
        Assert.True(tiles.Max(t => t.Origin.X + t.WidthMm) >= 500);
        Assert.True(tiles.Max(t => t.Origin.Y + t.HeightMm) >= 300);
        Assert.Single(PrintTiles.Layout(new Vec2(0, 0), new Vec2(100, 100), 190, 277, 10));
        Assert.Throws<ArgumentException>(() => PrintTiles.Layout(Vec2.Zero, new Vec2(10, 10), 5, 5, 10));
    }
}
