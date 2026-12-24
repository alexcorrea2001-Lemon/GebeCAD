using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.49: pieza simétrica. Se dibuja media y la otra mitad se hace sola.</summary>
public class MirroredPieceTests : LinesFixture
{
    /// <summary>Media pieza de 160 × 100 al lomo por la izquierda (x = 0). Líneas: bajo, derecha, arriba, izquierda.</summary>
    private (int Piece, int[] Lines) Half(double seam = 10, MirrorNotches notches = MirrorNotches.None)
    {
        var (piece, lines) = Box(seam);
        Stack.Execute(PieceEdits.MakeMirrored(Doc, piece, lines[3], notches));
        return (piece, lines);
    }

    private PatternDocument Whole => Doc.Whole;

    private double WholeWidth(int piece, int? size = null)
    {
        var doc = (size is int k ? Doc.ForSize(k) : Doc).Whole;
        var cut = doc.PieceCutLine(doc.PieceOf(piece));
        return cut.Max(v => v.X) - cut.Min(v => v.X);
    }

    [Fact]
    public void Se_guarda_media_y_sale_entera()
    {
        var (piece, _) = Half();
        Assert.Equal(4, Doc.PieceOf(piece).Edges.Count);
        Assert.Equal(6, Whole.PieceOf(piece).Edges.Count);
        Assert.Equal(340, WholeWidth(piece), 6);
        Assert.Equal(320 * 100, Math.Abs(Polygon.SignedArea(Whole.PieceSewLine(Whole.PieceOf(piece)))), 6);
        // El patrón no cambia por mirarlo entero.
        Assert.Equal(4, Doc.Lines.Count);
        Assert.Equal(4, Doc.Points.Count);
    }

    [Fact]
    public void En_el_lomo_no_hay_costura()
    {
        var (piece, _) = Half();
        var cut = Doc.PieceCutLine(Doc.PieceOf(piece));
        Assert.Equal(0, cut.Min(v => v.X), 6);
        Assert.Equal(170, cut.Max(v => v.X), 6);
        Stack.Execute(new SetSeamCommand(piece, null, 20));
        Assert.Equal(0, Doc.PieceCutLine(Doc.PieceOf(piece)).Min(v => v.X), 6);
        Assert.Equal(360, WholeWidth(piece), 6);
    }

    [Fact]
    public void Al_tocar_la_mitad_cambia_la_otra()
    {
        var (piece, lines) = Half(0);
        Stack.Execute(new MovePointCommand(Doc.LineOf(lines[1]).EndPointId, new Vec2(20, 0)));
        var sew = Whole.PieceSewLine(Whole.PieceOf(piece));
        Assert.Equal(180, sew.Max(v => v.X), 6);
        Assert.Equal(-180, sew.Min(v => v.X), 6);
        Stack.Undo();
        Assert.Equal(-160, Whole.PieceSewLine(Whole.PieceOf(piece)).Min(v => v.X), 6);
    }

    [Fact]
    public void Una_linea_partida_en_el_lomo_sigue_siendo_lomo()
    {
        var (piece, lines) = Half();
        Stack.Execute(LineEdits.Split(Doc, lines[3], true, 30));
        Assert.Equal(5, Doc.PieceOf(piece).Edges.Count);
        Assert.True(Doc.IsMirrored(Doc.PieceOf(piece)));
        Assert.Equal(6, Whole.PieceOf(piece).Edges.Count);
        Assert.Equal(0, Doc.PieceCutLine(Doc.PieceOf(piece)).Min(v => v.X), 6);
    }

    [Fact]
    public void Lo_de_dentro_sale_en_los_dos_lados_y_lo_que_cae_en_el_lomo_una_vez()
    {
        var (piece, lines) = Half();
        var inner = Line([new(20, 50), new(80, 50)]);
        var onlyHere = Line([new(20, 70), new(60, 70)]);
        Stack.Execute(new ApplyEditCommand("", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new(inner, false), new(onlyHere, false)]).WithDrills([new(new Vec2(40, 40), 3), new(new Vec2(0, 60), 3)]));
            return b;
        }));
        Stack.Execute(new AddNotchCommand(piece, lines[0], 100));
        Stack.Execute(PieceEdits.OneSide(Doc, piece, onlyHere, true));
        var p = Whole.PieceOf(piece);
        Assert.Equal(3, p.Internals.Count(i => !i.Fold));
        Assert.Single(p.Internals, i => i.Fold);
        Assert.Equal(3, p.Drills.Count);
        Assert.Contains(p.Drills, x => x.Position.NearlyEquals(new Vec2(-40, 40), 1e-9));
        Assert.Equal(2, p.Notches.Count);
        Stack.Execute(PieceEdits.OneSide(Doc, piece, onlyHere, false));
        Assert.Equal(4, Whole.PieceOf(piece).Internals.Count(i => !i.Fold));
    }

    [Theory]
    [InlineData(MirrorNotches.None, 0)]
    [InlineData(MirrorNotches.Start, 1)]
    [InlineData(MirrorNotches.End, 1)]
    [InlineData(MirrorNotches.Both, 2)]
    public void Piquetes_en_las_puntas_del_lomo(MirrorNotches where, int count)
    {
        var (piece, _) = Half(10, where);
        var half = Doc.PieceOf(piece);
        var whole = Whole.PieceOf(piece);
        Assert.Equal(count, half.Notches.Count);
        Assert.Equal(count, whole.Notches.Count);
        for (var i = 0; i < count; i++)
        {
            // Van por el lomo, y se ven igual en la mitad que en la entera.
            var (outer, inside) = Doc.NotchGeometry(half, half.Notches[i]);
            Assert.Equal(0, outer.X, 6);
            Assert.Equal(0, inside.X, 6);
            Assert.True(outer.Y is < 0 or > 100);
            Near(Whole.NotchGeometry(whole, whole.Notches[i]).Outer, outer);
        }
    }

    [Fact]
    public void El_escalado_del_lomo_tambien_se_refleja_en_cada_talla()
    {
        var (piece, lines) = Half(0);
        var steps = Doc.Sizes.StepCount;
        // El lado sin costura no crece; crece el centro: 5 mm por talla hacia fuera.
        foreach (var id in Doc.LineOf(lines[3]).PointIds) Stack.Execute(new SetGradeCommand(id, [.. Enumerable.Repeat(new Vec2(-5, 0), steps)]));
        var k = Doc.Sizes.BaseIndex + 1;
        Assert.Equal(330, WholeWidth(piece, k), 6);
        // Y al sacarla entera de verdad, también.
        Stack.Execute(PieceEdits.OpenMirrored(Doc, piece));
        Assert.False(Doc.IsMirrored(Doc.PieceOf(piece)));
        Assert.Equal(6, Doc.PieceOf(piece).Edges.Count);
        var sew = Doc.ForSize(k).PieceSewLine(Doc.ForSize(k).PieceOf(piece));
        Assert.Equal(330, sew.Max(v => v.X) - sew.Min(v => v.X), 6);
    }

    [Fact]
    public void Se_puede_dejar_solo_la_mitad_y_vuelve_su_costura()
    {
        var (piece, _) = Half();
        Stack.Execute(PieceEdits.DropMirrored(Doc, piece));
        Assert.False(Doc.IsMirrored(Doc.PieceOf(piece)));
        Assert.Equal(-10, Doc.PieceCutLine(Doc.PieceOf(piece)).Min(v => v.X), 6);
        Assert.Same(Doc, Doc.Whole);
    }

    [Fact]
    public void El_lomo_tiene_que_ser_un_tramo_recto_del_contorno()
    {
        var (piece, lines) = Box();
        var inner = Line([new(20, 50), new(80, 50)]);
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceEdits.MakeMirrored(Doc, piece, inner, MirrorNotches.None)));
        Stack.Execute(PieceEdits.MakeMirrored(Doc, piece, lines[3], MirrorNotches.None));
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceEdits.MakeMirrored(Doc, piece, lines[1], MirrorNotches.None)));
    }

    [Fact]
    public void Lo_que_romperia_la_simetria_se_avisa_y_no_se_hace()
    {
        var (piece, lines) = Half();
        var before = string.Join(";", Doc.Points.Select(p => p.Position));
        // La esquina de la derecha, al otro lado del lomo.
        var e = Assert.Throws<ArgumentException>(() => Stack.Execute(new MovePointCommand(Doc.LineOf(lines[1]).EndPointId, new Vec2(-200, 0))));
        Assert.Contains("lomo", e.Message);
        Assert.Equal(before, string.Join(";", Doc.Points.Select(p => p.Position)));
        Assert.True(Doc.IsMirrored(Doc.PieceOf(piece)));
    }

    [Fact]
    public void Al_moverla_copiarla_y_guardarla_sigue_siendo_simetrica()
    {
        var (piece, lines) = Half(10, MirrorNotches.Both);
        var inner = Line([new(20, 50), new(80, 50)]);
        Stack.Execute(new ApplyEditCommand("", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new(inner, false)]));
            return b;
        }));
        Stack.Execute(PieceEdits.OneSide(Doc, piece, inner, true));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.True(read.IsMirrored(read.PieceOf(piece)));
        Assert.Equal(Doc.PieceOf(piece), read.PieceOf(piece));
        Assert.Equal(1, read.Whole.PieceOf(piece).Internals.Count(i => !i.Fold));
        Assert.Equal(lines[3], read.PieceOf(piece).MirrorLineId);
    }

    [Fact]
    public void En_la_marcada_sale_entera_y_se_puede_poner_en_el_doblez()
    {
        var (piece, _) = Half();
        Stack.Execute(new ApplyEditCommand("", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithGrain(new Vec2(30, 20), new Vec2(30, 80)));
            return b;
        }));
        var at = new Placement(new MarkerInstance(piece, Doc.Sizes.BaseIndex, 0), Vec2.Zero, false, false);
        var shape = MarkerGeometry.PlacedShape(Doc, Doc.Marker, at);
        Assert.Equal(340, shape.Max(v => v.Y) - shape.Min(v => v.Y), 6);
        var marker = new GebeCAD.Core.Markers.Marker(1500, [], new Dictionary<int, int>(), [at], MarkerSettings.Default with { Spread = FabricSpread.Folded });
        Assert.True(MarkerGeometry.CanFold(Doc, marker, at.Instance));
        // Lo de dentro también.
        Assert.Contains(MarkerGeometry.PlacedPaths(Doc, Doc.Marker, at), p => p.Kind == PlotKind.Sew && p.Points.Max(v => v.Y) - p.Points.Min(v => v.Y) > 319);
    }

    [Fact]
    public void Al_imprimir_y_en_el_DXF_sale_entera()
    {
        var (piece, _) = Half();
        var sheet = PiecePlotting.Build(Doc, PiecePlot.Default with { Data = PlotData.None, PointNames = true }, new DateTime(2026, 12, 23));
        var cut = sheet.Sheet.Paths.First(p => p.Kind == PlotKind.Cut).Points;
        Assert.Equal(340, Math.Max(cut.Max(v => v.X) - cut.Min(v => v.X), cut.Max(v => v.Y) - cut.Min(v => v.Y)), 3);
        var nested = PiecePlotting.Build(Doc, PiecePlot.Default with { Sizes = PlotSizes.All, Nested = true, JoinGrades = true }, new DateTime(2026, 12, 23));
        Assert.Empty(nested.Warnings);

        var text = AamaDxf.Write(Doc, new DxfOptions(DxfFlavor.Aama, false, ""), new DateTime(2026, 12, 23));
        var back = AamaDxf.Read(text);
        var read = back.Document.Pieces.Single();
        Assert.Equal(340, back.Document.PieceCutLine(read) is var c ? c.Max(v => v.X) - c.Min(v => v.X) : 0, 1);
    }

    [Fact]
    public void Verla_entera_no_se_recalcula_si_no_ha_cambiado()
    {
        var (piece, _) = Half();
        var first = Whole;
        Assert.Same(first, Whole);
        var outline = first.PieceCutLine(first.PieceOf(piece));
        Construct.Rectangle(new Vec2(500, 0), 50, 50);
        Stack.Execute(Construct.Rectangle(new Vec2(500, 0), 50, 50));
        Assert.NotSame(first, Whole);
        Assert.Same(first.PieceOf(piece), Whole.PieceOf(piece));
        Assert.Same(outline, Whole.PieceCutLine(Whole.PieceOf(piece)));
    }

    private static void SameShape(PatternDocument doc, int piece, double left, double right)
    {
        var whole = doc.Whole;
        var sew = whole.PieceSewLine(whole.PieceOf(piece));
        Assert.Equal(left, sew.Min(v => v.X), 4);
        Assert.Equal(right, sew.Max(v => v.X), 4);
    }

    [Fact]
    public void Copiarla_girarla_y_encogerla()
    {
        var (piece, _) = Half();
        var before = Doc.Pieces.Select(p => p.Id).ToHashSet();
        Stack.Execute(PieceClipboard.Paste(Doc, PieceClipboard.Copy(Doc, [piece]), new Vec2(1000, 0)));
        var copy = Doc.Pieces.Single(p => !before.Contains(p.Id)).Id;
        SameShape(Doc, copy, 840, 1160);
        Stack.Execute(PieceMoves.Rotate(Doc, copy, 90, new Vec2(1000, 0)));
        SameShape(Doc, copy, 900, 1000);
        Stack.Execute(Shrinkage.Percent(Doc, [piece], 10, 0));
        Assert.True(Doc.IsMirrored(Doc.PieceOf(piece)));
        var sew = Doc.Whole.PieceSewLine(Doc.Whole.PieceOf(piece));
        Assert.Equal(2 * Math.Abs(Doc.PieceSewLine(Doc.PieceOf(piece)) is var h ? h.Max(v => v.X) - h.Min(v => v.X) : 0), sew.Max(v => v.X) - sew.Min(v => v.X), 4);
    }

    [Fact]
    public void Al_cortarla_a_lo_ancho_las_dos_partes_siguen_siendo_simetricas()
    {
        Half();
        var piece = Doc.Pieces[0].Id;
        var cut = Line([new(-20, 40), new(200, 40)]);
        Stack.Execute(PieceEdits.Cut(Doc, piece, cut, 10));
        Assert.Equal(2, Doc.Pieces.Count);
        Assert.All(Doc.Pieces, p => Assert.True(Doc.IsMirrored(p), p.Name));
        Assert.All(Doc.Pieces.ToArray(), p => SameShape(Doc, p.Id, -160, 160));
        Stack.Undo();
        SameShape(Doc, piece, -160, 160);
    }

    [Fact]
    public void Al_cortarla_a_lo_largo_solo_es_simetrica_la_que_se_queda_el_lomo()
    {
        Half();
        var cut = Line([new(60, -20), new(60, 120)]);
        Stack.Execute(PieceEdits.Cut(Doc, Doc.Pieces[0].Id, cut, 10));
        var center = Assert.Single(Doc.Pieces, Doc.IsMirrored);
        SameShape(Doc, center.Id, -60, 60);
        Assert.Equal(0, Doc.Pieces.First(p => p.Id != center.Id).Style.MirrorLineId);
    }

    [Fact]
    public void Cambiar_costura_y_corte_no_la_rompe()
    {
        var (piece, _) = Half();
        Stack.Execute(SeamEdits.DrawTheCut(Doc, piece));
        SameShape(Doc, piece, -170, 170);
        // La costura queda dibujada por dentro, menos en el lomo.
        Assert.Equal(3, Doc.PieceOf(piece).Internals.Count);
        Stack.Undo();
        Stack.Execute(SeamEdits.DrawnIsCut(Doc, piece, null));
        SameShape(Doc, piece, -150, 150);
    }

    [Fact]
    public void Su_entretela_tambien_es_simetrica()
    {
        var (piece, _) = Half();
        Stack.Execute(SewnParts.Fusible(Doc, piece, 5, null, 0, new PieceNaming(null, false)));
        var made = Doc.Pieces.Single(p => p.Id != piece);
        Assert.True(Doc.IsMirrored(made));
        var whole = Doc.Whole.PieceCutLine(Doc.Whole.PieceOf(made.Id));
        Assert.Equal(330, whole.Max(v => v.X) - whole.Min(v => v.X), 3);
    }

    [Fact]
    public void Al_abrir_un_DXF_con_media_pieza_y_su_linea_de_espejo_sale_simetrica()
    {
        var (piece, _) = Box();
        Assert.NotEqual(0, piece);
        // Media pieza de 160 × 100, con la línea de espejo (capa 6) en su lado izquierdo.
        static string Pair(int code, object value) => $"{code}\n{value}\n";
        static string Vertex(double x, double y) => Pair(0, "VERTEX") + Pair(8, 1) + Pair(10, x) + Pair(20, y);
        var dxf = Pair(0, "SECTION") + Pair(2, "BLOCKS") + Pair(0, "BLOCK") + Pair(8, 0) + Pair(2, "ESPALDA_40") + Pair(70, 0) + Pair(10, 0) + Pair(20, 0)
            + Pair(0, "POLYLINE") + Pair(8, 1) + Pair(66, 1) + Pair(70, 1) + Vertex(0, 0) + Vertex(160, 0) + Vertex(160, 100) + Vertex(0, 100) + Pair(0, "SEQEND")
            + Pair(0, "LINE") + Pair(8, 6) + Pair(10, 0) + Pair(20, 0) + Pair(11, 0) + Pair(21, 100)
            + Pair(0, "TEXT") + Pair(8, 1) + Pair(10, 50) + Pair(20, 50) + Pair(40, 5) + Pair(1, "Piece Name: ESPALDA")
            + Pair(0, "TEXT") + Pair(8, 1) + Pair(10, 50) + Pair(20, 40) + Pair(40, 5) + Pair(1, "Size: 40")
            + Pair(0, "ENDBLK") + Pair(8, 0) + Pair(0, "ENDSEC") + Pair(0, "SECTION") + Pair(2, "ENTITIES")
            + Pair(0, "TEXT") + Pair(8, 1) + Pair(10, 0) + Pair(20, 0) + Pair(40, 5) + Pair(1, "Units: METRIC")
            + Pair(0, "INSERT") + Pair(8, 1) + Pair(2, "ESPALDA_40") + Pair(10, 0) + Pair(20, 0) + Pair(0, "ENDSEC") + Pair(0, "EOF");
        var read = AamaDxf.Read(dxf).Document;
        var half = Assert.Single(read.Pieces);
        Assert.True(read.IsMirrored(half));
        Assert.Empty(half.Internals);
        SameShape(read, half.Id, -160, 160);
    }

    [Fact]
    public void En_los_datos_de_una_linea_de_dentro_se_dice_si_va_en_una_mitad()
    {
        var (piece, lines) = Half();
        var inner = Line([new(20, 50), new(80, 50)]);
        Stack.Execute(new ApplyEditCommand("", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([new(inner, false)]));
            return b;
        }));
        var form = InfoEdits.ReadLine(Doc, inner);
        Assert.False(form.OneSide);
        Assert.Null(form.Fold);
        Stack.Execute(InfoEdits.Line(Doc, inner, form with { OneSide = true })!);
        Assert.True(InfoEdits.ReadLine(Doc, inner).OneSide);
        Assert.Null(InfoEdits.ReadLine(Doc, lines[3]).SeamMm);
        Assert.Null(InfoEdits.ReadLine(Doc, lines[0]).OneSide);
    }

    [Fact]
    public void Con_la_tela_enfrentada_una_simetrica_vale_por_los_dos_lados()
    {
        var (piece, _) = Half();
        Stack.Execute(new SetGrainCommand(piece, new Vec2(30, 20), new Vec2(30, 80)));
        var quantities = new int[Doc.Sizes.Count];
        quantities[Doc.Sizes.BaseIndex] = 2;
        var marker = new GebeCAD.Core.Markers.Marker(1500, quantities, new Dictionary<int, int>(), [], MarkerSettings.Default with { Spread = FabricSpread.FaceToFace });
        Assert.Single(MarkerGeometry.RequiredInstances(Doc, marker));
    }

    [Fact]
    public void Sus_medidas_por_talla_son_de_la_pieza_entera()
    {
        var (piece, _) = Half();
        Assert.All(PieceMeasures.BySize(Doc, piece), r => Assert.Equal(340 * 120 / 100.0, r.AreaMm2 / 100, 3));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void El_escalado_rapido_cuenta_la_pieza_entera(double still)
    {
        var (piece, _) = Half(0);
        var steps = Doc.Sizes.StepCount;
        Stack.Execute(QuickGrade.Make(Doc, [piece], [.. Enumerable.Repeat(40.0, steps)], new double[steps], false, new Vec2(still, 0)));
        var k = Doc.Sizes.BaseIndex + 1;
        Assert.Equal(360, WholeWidth(piece, k), 4);
        var sized = Doc.ForSize(k).Whole;
        Assert.Equal(-160 - 40 * still, sized.PieceSewLine(sized.PieceOf(piece)).Min(v => v.X), 4);
    }
}
