using System.Globalization;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;

namespace GebeCAD.Core.Tests.Output;

/// <summary>0.46: abrir un DXF con todas sus tallas (un bloque por talla, o la talla base con su tabla de reglas).</summary>
public class DxfNestTests
{
    private static readonly DateTime When = new(2026, 12, 23);

    // ── Un DXF hecho a mano ──────────────────────────────────────────────

    private sealed record Part(string Type, string Layer, IReadOnlyList<Vec2> Points, string Text = "");

    private static Part Outline(params (double X, double Y)[] p) => new("POLY", "1", [.. p.Select(q => new Vec2(q.X, q.Y))]);

    private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    private static string Dxf(string units, string? sample, params (string Piece, string? Size, Vec2 Insert, Part[] Parts)[] blocks)
    {
        var o = new List<string> { "0", "SECTION", "2", "BLOCKS" };
        void At(Vec2 p) => o.AddRange(["10", N(p.X), "20", N(p.Y), "30", "0"]);
        var n = 0;
        foreach (var b in blocks)
        {
            o.AddRange(["0", "BLOCK", "8", "0", "2", $"B{n++}", "70", "0"]);
            At(default);
            foreach (var part in b.Parts)
            {
                if (part.Type is "POLY" or "OPEN")
                {
                    o.AddRange(["0", "POLYLINE", "8", part.Layer, "66", "1", "70", part.Type == "POLY" ? "1" : "0"]);
                    foreach (var p in part.Points)
                    {
                        o.AddRange(["0", "VERTEX", "8", part.Layer]);
                        At(p);
                    }
                    o.AddRange(["0", "SEQEND"]);
                }
                else
                {
                    o.AddRange(["0", part.Type, "8", part.Layer]);
                    At(part.Points[0]);
                    if (part.Type == "TEXT") o.AddRange(["40", "5", "1", part.Text]);
                    if (part.Type == "LINE") o.AddRange(["11", N(part.Points[1].X), "21", N(part.Points[1].Y)]);
                }
            }
            o.AddRange(["0", "TEXT", "8", "1", "10", "0", "20", "0", "40", "5", "1", $"Piece Name: {b.Piece}"]);
            if (b.Size is not null) o.AddRange(["0", "TEXT", "8", "1", "10", "0", "20", "0", "40", "5", "1", b.Size.Contains(':') ? b.Size : $"Size: {b.Size}"]);
            o.AddRange(["0", "ENDBLK", "8", "0"]);
        }
        o.AddRange(["0", "ENDSEC", "0", "SECTION", "2", "ENTITIES", "0", "TEXT", "8", "1", "10", "0", "20", "0", "40", "5", "1", $"Units: {units}"]);
        if (sample is not null) o.AddRange(["0", "TEXT", "8", "1", "10", "0", "20", "0", "40", "5", "1", $"Sample Size: {sample}"]);
        for (var i = 0; i < n; i++)
        {
            o.AddRange(["0", "INSERT", "8", "1", "2", $"B{i}"]);
            At(blocks[i].Insert);
        }
        o.AddRange(["0", "ENDSEC", "0", "EOF", ""]);
        return string.Join("\n", o);
    }

    private static Part Rect(double w, double h) => Outline((0, 0), (w, 0), (w, h), (0, h));

    private static (double W, double H) SizeOf(PatternDocument doc, int piece, int size)
    {
        var d = doc.ForSize(size);
        var cut = d.PieceCutLine(d.PieceOf(piece));
        return (cut.Max(p => p.X) - cut.Min(p => p.X), cut.Max(p => p.Y) - cut.Min(p => p.Y));
    }

    private static void Same(double expected, double actual) => Assert.Equal(expected, actual, 3);

    // ── Un bloque por talla ──────────────────────────────────────────────

    [Fact]
    public void Un_bloque_por_talla_se_convierte_en_una_pieza_escalada()
    {
        var read = AamaDxf.Read(Dxf("METRIC", "40", ("Manga", "38", default, [Rect(180, 90)]), ("Manga", "40", default, [Rect(200, 100)]), ("Manga", "42", default, [Rect(230, 105)])));
        var doc = read.Document;
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal(["38", "40", "42"], doc.Sizes.Names);
        Assert.Equal("40", doc.Sizes.BaseName);
        Assert.Equal((180, 90), SizeOf(doc, piece.Id, 0));
        Assert.Equal((200, 100), SizeOf(doc, piece.Id, 1));
        Assert.Equal((230, 105), SizeOf(doc, piece.Id, 2));
        Assert.Equal(4, piece.Edges.Count);
        Assert.Contains("3 tallas", read.Note);
        Assert.Equal((3, 0), (read.Pieces[0].Sizes, read.Pieces[0].Warnings.Count));
    }

    [Fact]
    public void Las_tallas_salen_en_orden_aunque_el_archivo_las_traiga_revueltas()
    {
        var doc = AamaDxf.Read(Dxf("METRIC", "M", ("A", "XL", default, [Rect(130, 50)]), ("A", "S", default, [Rect(100, 50)]), ("A", "M", default, [Rect(110, 50)]), ("A", "L", default, [Rect(120, 50)]))).Document;
        Assert.Equal(["S", "M", "L", "XL"], doc.Sizes.Names);
        Assert.Equal("M", doc.Sizes.BaseName);
        Same(130, SizeOf(doc, doc.Pieces[0].Id, 3).W);
        var numbers = AamaDxf.Read(Dxf("METRIC", "8", ("A", "10", default, [Rect(130, 50)]), ("A", "6", default, [Rect(100, 50)]), ("A", "8", default, [Rect(110, 50)]))).Document;
        Assert.Equal(["6", "8", "10"], numbers.Sizes.Names);
    }

    [Fact]
    public void En_pulgadas_y_con_cada_talla_dibujada_en_otro_sitio()
    {
        var doc = AamaDxf.Read(Dxf("ENGLISH", "40", ("Manga", "Size Name: 38", new Vec2(-50, 0), [Rect(9, 4)]), ("Manga", "Size Name: 40", new Vec2(3, 0), [Rect(10, 5)]), ("Manga", "Size Name: 42", new Vec2(70, 0), [Rect(11, 6)]))).Document;
        var id = Assert.Single(doc.Pieces).Id;
        Same(9 * 25.4, SizeOf(doc, id, 0).W);
        Same(6 * 25.4, SizeOf(doc, id, 2).H);
        Assert.Equal(3 * 25.4, doc.PieceCutLine(doc.PieceOf(id)).Min(p => p.X), 6);
        // Apiladas: ninguna talla se va lejos de la base.
        Assert.All(doc.Points, p => Assert.All(p.Grade ?? [], g => Assert.True(g.Length < 80)));
    }

    [Fact]
    public void Si_a_una_pieza_le_falta_una_talla_se_reparte_y_se_avisa()
    {
        var read = AamaDxf.Read(Dxf("METRIC", "40",
            ("A", "38", default, [Rect(180, 90)]), ("A", "40", default, [Rect(200, 100)]), ("A", "42", default, [Rect(220, 110)]), ("A", "44", default, [Rect(240, 120)]),
            ("B", "38", new Vec2(0, 500), [Rect(50, 50)]), ("B", "40", new Vec2(0, 500), [Rect(60, 50)]), ("B", "44", new Vec2(0, 500), [Rect(80, 50)])));
        var b = read.Document.Pieces.Single(p => p.Name == "B").Id;
        Same(70, SizeOf(read.Document, b, 2).W);
        Same(80, SizeOf(read.Document, b, 3).W);
        Assert.Contains("42", Assert.Single(read.Pieces.Single(p => p.Name == "B").Warnings));
    }

    [Fact]
    public void Una_pieza_que_solo_viene_en_la_base_es_igual_en_todas_las_tallas()
    {
        var read = AamaDxf.Read(Dxf("METRIC", "40", ("A", "38", default, [Rect(180, 90)]), ("A", "40", default, [Rect(200, 100)]), ("Presilla", "40", new Vec2(0, 300), [Rect(60, 20)])));
        var id = read.Document.Pieces.Single(p => p.Name == "Presilla").Id;
        Assert.Equal((60, 20), SizeOf(read.Document, id, 0));
        Assert.Contains("Solo", Assert.Single(read.Pieces[1].Warnings));
    }

    [Fact]
    public void Si_una_pieza_no_trae_la_base_se_calcula_con_las_que_trae()
    {
        var read = AamaDxf.Read(Dxf("METRIC", "40",
            ("A", "38", default, [Rect(180, 90)]), ("A", "40", default, [Rect(200, 100)]), ("A", "42", default, [Rect(220, 110)]),
            ("B", "38", new Vec2(0, 500), [Rect(50, 50)]), ("B", "42", new Vec2(0, 500), [Rect(70, 50)])));
        var b = read.Document.Pieces.Single(p => p.Name == "B").Id;
        Same(50, SizeOf(read.Document, b, 0).W);
        Same(60, SizeOf(read.Document, b, 1).W);
        Same(70, SizeOf(read.Document, b, 2).W);
    }

    [Fact]
    public void Dos_piezas_con_el_mismo_nombre_no_se_mezclan()
    {
        var doc = AamaDxf.Read(Dxf("METRIC", "40",
            ("Vista", "38", default, [Rect(180, 90)]), ("Vista", "40", default, [Rect(200, 100)]),
            ("Vista", "38", new Vec2(0, 500), [Rect(50, 50)]), ("Vista", "40", new Vec2(0, 500), [Rect(60, 50)]))).Document;
        Assert.Equal(2, doc.Pieces.Count);
        Assert.Equal([180, 50], doc.Pieces.Select(p => Math.Round(SizeOf(doc, p.Id, 0).W, 6)));
    }

    [Fact]
    public void Una_esquina_que_solo_esta_en_una_talla_se_avisa()
    {
        var read = AamaDxf.Read(Dxf("METRIC", "40", ("A", "40", default, [Rect(200, 300)]), ("A", "42", default, [Outline((0, 0), (210, 0), (260, 150), (210, 310), (0, 310))])));
        Assert.Contains("talla 42", Assert.Single(read.Pieces[0].Warnings));
    }

    [Fact]
    public void Las_piezas_amontonadas_en_el_mismo_sitio_se_separan()
    {
        var doc = AamaDxf.Read(Dxf("METRIC", "40", ("A", "40", default, [Rect(200, 300)]), ("B", "40", default, [Rect(150, 300)]), ("C", "40", default, [Rect(90, 100)]))).Document;
        var boxes = doc.Pieces.Select(p => doc.PieceCutLine(p)).Select(c => (Min: c.Min(p => p.X), Max: c.Max(p => p.X))).OrderBy(b => b.Min).ToArray();
        Assert.True(boxes[0].Max < boxes[1].Min && boxes[1].Max < boxes[2].Min);
    }

    [Fact]
    public void Un_bolsillo_por_dentro_conserva_sus_esquinas_y_crece()
    {
        Part Pocket(double w) => new("OPEN", "8", [new(20, 20), new(20 + w, 20), new(20 + w, 60), new(20, 60), new(20, 20)]);
        var doc = AamaDxf.Read(Dxf("METRIC", "40", ("A", "40", default, [Rect(200, 300), Pocket(50)]), ("A", "42", default, [Rect(210, 310), Pocket(60)]))).Document;
        var line = Assert.Single(doc.Pieces[0].Internals).LineId;
        Same(2 * 50 + 2 * 40, doc.LineLength(doc.LineOf(line)));
        Same(2 * 60 + 2 * 40, doc.ForSize(1).LineLength(doc.LineOf(line)));
    }

    [Fact]
    public void Taladros_piquetes_y_textos()
    {
        Part[] Parts(double w, double notch, double drill) =>
            [Rect(w, 100), new("POINT", "4", [new(notch, 0)]), new("POINT", "80", [new(w, 50)]), new("POINT", "13", [new(drill, 40)]), new("TEXT", "15", [new(30, 30)], "Forro")];
        var doc = AamaDxf.Read(Dxf("METRIC", "40", ("A", "40", default, Parts(200, 50, 70)), ("A", "42", default, Parts(240, 90, 80)))).Document;
        var (piece, big) = (doc.Pieces[0], doc.ForSize(1).Pieces[0]);
        Assert.Equal(new Vec2(70, 40), piece.Drills[0].Position);
        Assert.Equal(new Vec2(80, 40), big.Drills[0].Position);
        Assert.Equal(2, piece.Notches.Count);
        Assert.True(doc.NotchGeometry(piece, piece.Notches[0]).Outer.NearlyEquals(new Vec2(50, 0), 1e-6));
        Assert.True(doc.ForSize(1).NotchGeometry(big, big.Notches[0]).Outer.NearlyEquals(new Vec2(90, 0), 1e-6));
        Assert.Equal(NotchShape.T, doc.NotchTypes[piece.Notches[1].Type - 1].Shape);
        Assert.Equal("Forro", Assert.Single(piece.Annotations).Text);
    }

    [Fact]
    public void Cada_costura_con_su_margen()
    {
        // Costura de 200 × 100; el corte, a 1 cm salvo el bajo, a 3.
        var doc = AamaDxf.Read(Dxf("METRIC", "40", ("A", "40", default, [Outline((-10, -30), (210, -30), (210, 110), (-10, 110)), Rect(200, 100) with { Layer = "14" }]))).Document;
        Assert.Equal([10, 10, 10, 30], doc.Pieces[0].SeamMm.Order());
    }

    // ── Ida y vuelta con lo que exporta GEBECAD ──────────────────────────

    private static PatternDocument Graded()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var g = new AddGeometryCommand([new(0, 0), new(200, 0), new(205, 200), new(150, 300), new(80, 330), new(0, 340), new(170, 240)],
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
            (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]),
            (LineKind.Curve, [VertexRef.New(2), VertexRef.New(6), VertexRef.New(3)]),
            (LineKind.Straight, [VertexRef.New(3), VertexRef.New(4)]),
            (LineKind.Straight, [VertexRef.New(4), VertexRef.New(5)]),
            (LineKind.Straight, [VertexRef.New(5), VertexRef.New(0)]),
        ], "C");
        stack.Execute(g);
        var inner = Construct.Line((null, new Vec2(30, 100)), (null, new Vec2(160, 110)));
        stack.Execute(inner);
        stack.Execute(PieceEdits.CreateTrace(doc, g.CreatedLineIds, inner.CreatedLineIds, null, 10, "Delantero"));
        var id = doc.Pieces[0].Id;
        void Grade(int i, double x, double y) => stack.Execute(new SetGradeCommand(g.CreatedPointIds[i], [.. Enumerable.Range(0, doc.Sizes.StepCount).Select(k => new Vec2(x * (1 + 0.1 * k), y))]));
        Grade(1, 5, 0);
        Grade(2, 5, 3);
        Grade(6, 3, 4);
        Grade(3, 2, 6);
        Grade(4, 1, 6);
        Grade(5, 0, 6);
        stack.Execute(new SetGradesCommand([inner.CreatedPointIds[1]], [.. Enumerable.Repeat(new Vec2(4, 1), 4)]));
        stack.Execute(new AddNotchCommand(id, g.CreatedLineIds[1], 80));
        stack.Execute(new AddDrillCommand(id, new Vec2(90, 200), 3));
        stack.Execute(new GradeDrillCommand(id, 0, [.. Enumerable.Repeat(new Vec2(2, 3), 4)]));
        return doc;
    }

    private static double Apart(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b) =>
        LineParts.Deviation([.. a, a[0]], [.. b, b[0]]);

    private static void AssertSame(PatternDocument doc, PatternDocument back, double tolerance)
    {
        Assert.Equal(doc.Sizes, back.Sizes);
        var (piece, copy) = (doc.Pieces[0], Assert.Single(back.Pieces));
        for (var k = 0; k < doc.Sizes.Count; k++)
        {
            var (a, b) = (doc.ForSize(k), back.ForSize(k));
            var (pa, pb) = (a.PieceOf(piece.Id), b.PieceOf(copy.Id));
            Assert.InRange(Apart(a.PieceSewLine(pa), b.PieceSewLine(pb)), 0, tolerance);
            Assert.InRange(Apart(a.PieceCutLine(pa), b.PieceCutLine(pb)), 0, tolerance);
            Assert.InRange(pa.Drills[0].Position.DistanceTo(pb.Drills[0].Position), 0, 0.01);
            Assert.InRange(a.NotchGeometry(pa, pa.Notches[0]).Outer.DistanceTo(b.NotchGeometry(pb, pb.Notches[0]).Outer), 0, 0.6);
            Assert.InRange(Apart(a.LinePolyline(a.LineOf(pa.Internals[0].LineId)), b.LinePolyline(b.LineOf(pb.Internals[0].LineId))), 0, 0.01);
        }
    }

    [Theory]
    [InlineData(DxfFlavor.Aama)]
    [InlineData(DxfFlavor.Astm)]
    public void Ida_y_vuelta_con_todas_las_tallas(DxfFlavor flavor)
    {
        var doc = Graded();
        var read = AamaDxf.Read(AamaDxf.Write(doc, new DxfOptions(flavor, AllSizes: true, "M"), When));
        AssertSame(doc, read.Document, 0.4);
        Assert.Empty(read.Pieces[0].Warnings);
        // Y con pocos puntos: los de las esquinas y los justos para la curva.
        Assert.InRange(read.Document.Pieces[0].Edges.Sum(e => read.Document.LineOf(e.LineId).PointIds.Count - 1), 6, 12);
    }

    /// <summary>Piezas al azar (de 5 a 9 esquinas, unas costuras rectas y otras curvas, cada punto con su regla): cada talla sale como era.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ida_y_vuelta_de_muchas_piezas_al_azar(bool rules)
    {
        var worst = new List<string>();
        for (var seed = 1; seed <= 40; seed++)
        {
            var random = new Random(seed);
            double R(double a, double b) => a + random.NextDouble() * (b - a);
            var doc = new PatternDocument();
            var stack = new UndoStack(doc);
            var n = random.Next(5, 10);
            Vec2 On(double turn, double r) => new(r * 1.2 * Math.Cos(turn * 2 * Math.PI), r * Math.Sin(turn * 2 * Math.PI));
            var pts = Enumerable.Range(0, n).Select(i => On((i + R(-0.2, 0.2)) / n, R(170, 260))).ToList();
            var lines = new List<(LineKind, IReadOnlyList<VertexRef>)>();
            for (var i = 0; i < n; i++)
            {
                var (a, b) = (pts[i], pts[(i + 1) % n]);
                if (random.Next(2) == 0)
                {
                    lines.Add((LineKind.Straight, [VertexRef.New(i), VertexRef.New((i + 1) % n)]));
                    continue;
                }
                var d = b - a;
                pts.Add((a + b) * 0.5 + new Vec2(d.Y, -d.X) * R(-0.12, 0.15));
                lines.Add((LineKind.Curve, [VertexRef.New(i), VertexRef.New(pts.Count - 1), VertexRef.New((i + 1) % n)]));
            }
            var g = new AddGeometryCommand(pts, lines, "C");
            stack.Execute(g);
            var create = new CreatePieceCommand(g.CreatedLineIds, "P", 10);
            stack.Execute(create);
            foreach (var id in g.CreatedPointIds)
            {
                var step = doc.PointOf(id).Position * 0.03 + new Vec2(R(-2, 2), R(-2, 2));
                stack.Execute(new SetGradeCommand(id, [.. Enumerable.Repeat(step, 4)]));
            }
            DxfImport read;
            if (rules)
            {
                var (dxf, rul) = AamaDxf.WriteWithRules(doc, new DxfOptions(DxfFlavor.Aama, false, "M"), When);
                read = AamaDxf.Read(dxf, rul);
            }
            else read = AamaDxf.Read(AamaDxf.Write(doc, new DxfOptions(DxfFlavor.Aama, true, "M"), When));
            Assert.True(read.Pieces[0].Warnings.Count == 0, $"{seed}: {string.Join(" ", read.Pieces[0].Warnings)}");
            for (var k = 0; k < doc.Sizes.Count; k++)
            {
                var (a, b) = (doc.ForSize(k), read.Document.ForSize(k));
                var apart = Apart(a.PieceSewLine(a.Pieces[0]), b.PieceSewLine(b.Pieces[0]));
                if (apart > (rules ? 0.9 : 0.5)) worst.Add($"{seed}/{k}: {apart:0.00}");
            }
        }
        Assert.True(worst.Count == 0, string.Join(" · ", worst));
    }

    // ── La talla base con su tabla de reglas ─────────────────────────────

    private const string Rules = "UNITS: METRIC\nGRADE RULE TABLE: T\nNUMBER OF SIZES: 3\nSIZE LIST: 38 40 42\nSAMPLE SIZE: 40\n"
        + "RULE: DELTA 1\n0,0\n0,0\n0,0\nRULE: DELTA 7\n-10,0\n0,0\n12,0\nRULE: DELTA 8\n-10,-4\n0,0\n12,5\nRULE: DELTA 9\n0,-4\n0,0\n0,5\n";

    private static Part Rule(int number, double x, double y, string layer = "1") => new("TEXT", layer, [new(x, y)], $"# {number}");

    [Fact]
    public void La_base_con_numeros_de_regla_y_su_tabla()
    {
        var dxf = Dxf("METRIC", "40", ("A", "40", default, [Outline((0, 0), (100, 0), (200, 0), (200, 100), (0, 100)), Rule(1, 0, 0), Rule(7, 200, 0), Rule(8, 200, 100), Rule(9, 0, 100)]));
        var read = AamaDxf.Read(dxf, Rules);
        var doc = read.Document;
        Assert.Equal(["38", "40", "42"], doc.Sizes.Names);
        Assert.Equal((190, 96), SizeOf(doc, doc.Pieces[0].Id, 0));
        Assert.Equal((212, 105), SizeOf(doc, doc.Pieces[0].Id, 2));
        // Las reglas quedan en la biblioteca con su número, y los puntos enlazados a ellas.
        Assert.Equal([1, 7, 8, 9], doc.GradeRules.Select(r => r.Number).Order());
        Assert.Equal(8, doc.RuleNumberOf(doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(200, 100), 1e-6)).Id));
        Assert.Empty(read.Pieces[0].Warnings);
    }

    [Fact]
    public void Con_numeros_de_regla_pero_sin_la_tabla_se_dice()
    {
        var read = AamaDxf.Read(Dxf("METRIC", "40", ("A", "40", default, [Rect(200, 100), Rule(7, 200, 0)])));
        Assert.Contains(".rul", read.Note);
    }

    [Fact]
    public void La_linea_de_referencia_dice_hacia_donde_es_horizontal()
    {
        var dxf = Dxf("METRIC", "40", ("A", "40", default, [Rect(200, 100), new("LINE", "5", [new(50, 20), new(50, 80)]), Rule(1, 0, 0), Rule(1, 200, 0), Rule(7, 200, 100), Rule(7, 0, 100)]));
        var doc = AamaDxf.Read(dxf, Rules).Document;
        Assert.Equal((200, 112), SizeOf(doc, doc.Pieces[0].Id, 2));
    }

    [Fact]
    public void Las_reglas_puestas_en_el_corte_valen_para_la_costura()
    {
        var dxf = Dxf("METRIC", "40", ("A", "40", default, [Outline((-10, -10), (210, -10), (210, 110), (-10, 110)), Rect(200, 100) with { Layer = "14" },
            Rule(1, -10, -10), Rule(7, 210, -10), Rule(8, 210, 110), Rule(9, -10, 110)]));
        var doc = AamaDxf.Read(dxf, Rules).Document;
        Same(220 + 12, SizeOf(doc, doc.Pieces[0].Id, 2).W);
        Same(120 + 5, SizeOf(doc, doc.Pieces[0].Id, 2).H);
        Assert.Equal(10, doc.Pieces[0].SeamMm.Average());
    }

    [Fact]
    public void Exportar_la_base_con_reglas_y_volver_a_leerla()
    {
        var doc = Graded();
        var (dxf, rul) = AamaDxf.WriteWithRules(doc, new DxfOptions(DxfFlavor.Astm, AllSizes: false, "M"), When);
        Assert.Contains("Grade Rule Table: M", dxf);
        Assert.Contains("\n# 1\n", dxf);
        Assert.Contains("SIZE LIST: 36 38 40 42 44", rul);
        var back = AamaDxf.Read(dxf, rul).Document;
        AssertSame(doc, back, 0.8);
        Assert.InRange(back.Pieces[0].Edges.Sum(e => back.LineOf(e.LineId).PointIds.Count - 1), 6, 12);
    }
}
