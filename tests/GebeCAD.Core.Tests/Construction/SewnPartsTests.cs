using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.47: tira o vivo a la medida de unas costuras, volantes y entretela.</summary>
public class SewnPartsTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42"], 1));
    private readonly UndoStack stack;
    private readonly int front, back;
    private readonly int neckFront, neckBack;

    public SewnPartsTests()
    {
        stack = new UndoStack(doc);
        (front, neckFront) = Bodice("Delantero", 0, 60);
        (back, neckBack) = Bodice("Espalda", 600, 20);
        stack.Execute(new AddNotchCommand(front, neckFront, 40));
        stack.Execute(QuickGrade.Make(doc, [front, back], [10, 10], [5, 5], false, default));
    }

    /// <summary>250 × 400 con un escote curvo arriba a la izquierda y margen de 1 cm (el bajo, 3).</summary>
    private (int Piece, int Neck) Bodice(string name, double x, double depth)
    {
        var g = new AddGeometryCommand([new(x, 0), new(x + 250, 0), new(x + 250, 400), new(x + 80, 400), new(x + 50, 400 - depth * 0.8), new(x, 400 - depth)],
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]), (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]), (LineKind.Straight, [VertexRef.New(2), VertexRef.New(3)]),
            (LineKind.Curve, [VertexRef.New(3), VertexRef.New(4), VertexRef.New(5)]), (LineKind.Straight, [VertexRef.New(5), VertexRef.New(0)]),
        ], "C");
        stack.Execute(g);
        var create = new CreatePieceCommand(g.CreatedLineIds, name, 10);
        stack.Execute(create);
        stack.Execute(new SetSeamCommand(create.CreatedId, 0, 30));
        return (create.CreatedId, g.CreatedLineIds[3]);
    }

    private double Len(int line, int size) => doc.ForSize(size).LineLength(doc.LineOf(line));

    private PieceEntity Made(ICommand command)
    {
        stack.Execute(command);
        return doc.Pieces[^1];
    }

    private (double W, double H) Sew(int piece, int size)
    {
        var d = doc.ForSize(size);
        var sew = d.PieceSewLine(d.PieceOf(piece));
        return (sew.Max(p => p.X) - sew.Min(p => p.X), sew.Max(p => p.Y) - sew.Min(p => p.Y));
    }

    private static StripOptions Strip(double width = 30) => new(StripKind.Binding, width) { NotchType = 1, SeamMm = 5 };

    [Fact]
    public void Una_tira_mide_lo_mismo_que_las_costuras_en_todas_las_tallas()
    {
        var piece = Made(SewnParts.Strip(doc, [neckFront, neckBack], new Vec2(0, -200), Strip(), new PieceNaming(null, true)));
        Assert.Equal("Tira", piece.Name);
        for (var k = 0; k < 3; k++)
        {
            Assert.Equal(Len(neckFront, k) + Len(neckBack, k), Sew(piece.Id, k).W, 4);
            Assert.Equal(30, Sew(piece.Id, k).H, 6);
        }
        Assert.Equal(5, piece.SeamMm.Average());
        Assert.Equal(new Vec2(0, -200), new Vec2(doc.PieceSewLine(piece).Min(p => p.X), doc.PieceSewLine(piece).Min(p => p.Y)));
        Assert.Equal("Vivo", doc.Model.CutOf(piece.Id)!.Fabric);
    }

    [Fact]
    public void Lleva_un_piquete_en_cada_costura_y_en_cada_piquete_tambien_en_las_otras_tallas()
    {
        var piece = Made(SewnParts.Strip(doc, [neckBack, neckFront], new Vec2(0, -200), Strip(), new PieceNaming("Vivo escote", false)));
        Assert.Equal(2, piece.Notches.Count);
        for (var k = 0; k < 3; k++)
        {
            var sized = doc.ForSize(k);
            var alongs = sized.PieceOf(piece.Id).Notches.Select(n => n.AlongMm).Order().ToArray();
            var inFront = sized.PieceOf(front).Notches[0].AlongMm;
            // La unión está donde acaba la primera; el del delantero, a su distancia desde esa unión (la línea puede recorrerse al revés).
            Assert.Equal(Len(neckBack, k), alongs[0], 3);
            Assert.True(Math.Abs(alongs[1] - Len(neckBack, k) - inFront) < 1e-3 || Math.Abs(alongs[1] - Len(neckBack, k) - (Len(neckFront, k) - inFront)) < 1e-3, $"{k}: {alongs[1]}");
        }
        Assert.Null(doc.Model.CutOf(piece.Id));
    }

    [Fact]
    public void Una_tira_de_punto_mas_corta_y_al_bies()
    {
        var piece = Made(SewnParts.Strip(doc, [neckFront], default, Strip() with { Percent = 90, Bias = true, NotchType = null }, new PieceNaming(null, false)));
        Assert.Equal(Len(neckFront, 2) * 0.9, Sew(piece.Id, 2).W, 6);
        Assert.Empty(piece.Notches);
        var grain = piece.GrainEnd - piece.GrainStart;
        Assert.Equal(Math.Abs(grain.X), Math.Abs(grain.Y), 6);
    }

    [Fact]
    public void Un_volante_fruncido_mide_las_veces_que_se_dicen()
    {
        var hem = doc.PieceOf(front).Edges[0].LineId;
        var piece = Made(SewnParts.Strip(doc, [hem], default, Strip(120) with { Kind = StripKind.GatheredRuffle, Percent = 180 }, new PieceNaming(null, true)));
        Assert.Equal("Volante", piece.Name);
        Assert.Equal(Len(hem, 2) * 1.8, Sew(piece.Id, 2).W, 6);
        Assert.Equal("Principal", doc.Model.CutOf(piece.Id)!.Fabric);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(300)]
    public void Un_volante_de_capa_tiene_la_costura_justa_por_dentro(double degrees)
    {
        var piece = Made(SewnParts.Strip(doc, [neckFront, neckBack], new Vec2(0, -900), Strip(80) with { Kind = StripKind.CircularRuffle, Degrees = degrees }, new PieceNaming(null, false)));
        Assert.Equal(4, piece.Edges.Count);
        for (var k = 0; k < 3; k++)
        {
            var goal = Len(neckFront, k) + Len(neckBack, k);
            Assert.Equal(goal, Len(piece.Edges[0].LineId, k), 0.2);
            Assert.Equal(goal + 80 * degrees * Math.PI / 180, Len(piece.Edges[2].LineId, k), 0.4);
            Assert.Equal(80, Len(piece.Edges[1].LineId, k), 6);
        }
        Assert.Equal(2, piece.Notches.Count);
        Assert.All(piece.Edges, e => Assert.InRange(doc.LineOf(e.LineId).PointIds.Count, 2, 14));
    }

    [Fact]
    public void Lo_que_no_vale_de_una_tira_lo_dice()
    {
        Assert.Throws<ArgumentException>(() => SewnParts.Strip(doc, [], default, Strip(), new PieceNaming(null, false)));
        Assert.Contains("ancho", Assert.Throws<ArgumentException>(() => SewnParts.Strip(doc, [neckFront], default, Strip(0), new PieceNaming(null, false))).Message);
        Assert.Throws<ArgumentException>(() => SewnParts.Strip(doc, [neckFront], default, Strip() with { Kind = StripKind.CircularRuffle, Degrees = 400 }, new PieceNaming(null, false)));
    }

    // ── Entretela ────────────────────────────────────────────────────────

    private double Gap(int fusible, int of, int size)
    {
        // Lo que hay de la entretela al corte de su pieza, con las dos puestas una sobre otra.
        var d = doc.ForSize(size);
        var (a, b) = (d.PieceSewLine(d.PieceOf(fusible)), d.PieceCutLine(d.PieceOf(of)));
        var (da, db) = (new Vec2(a.Min(p => p.X), a.Min(p => p.Y)), new Vec2(b.Min(p => p.X), b.Min(p => p.Y)));
        Vec2[] closed = [.. b, b[0]];
        return a.Select(p => p - da + db + new Vec2(3, 3)).Select(p => Polyline.Closest(closed, p).Distance).Max(d => Math.Abs(d - 3));
    }

    [Fact]
    public void La_entretela_entera_es_un_poco_mas_pequena_que_el_corte_en_todas_las_tallas()
    {
        var piece = Made(SewnParts.Fusible(doc, front, 3, null, 0, new PieceNaming(null, true)));
        Assert.Equal("Entretela Delantero", piece.Name);
        Assert.All(piece.SeamMm, s => Assert.Equal(0, s));
        Assert.Equal(5, piece.Edges.Count);
        for (var k = 0; k < 3; k++) Assert.InRange(Gap(piece.Id, front, k), 0, 0.6);
        Assert.InRange(piece.Edges.Sum(e => doc.LineOf(e.LineId).PointIds.Count - 1), 5, 9);
        Assert.Equal("Entretela", doc.Model.CutOf(piece.Id)!.Fabric);
        // Al lado de lo que había, no encima.
        Assert.True(doc.PieceSewLine(piece).Min(p => p.X) > 860);
    }

    [Fact]
    public void Solo_una_franja_a_lo_largo_del_bajo()
    {
        var hem = doc.PieceOf(front).Edges[0].LineId;
        var piece = Made(SewnParts.Fusible(doc, front, 3, [hem], 40, new PieceNaming(null, false)));
        for (var k = 0; k < 3; k++)
        {
            var width = Len(hem, k) + 20 - 6;
            Assert.Equal(width, Sew(piece.Id, k).W, 1);
            Assert.Equal(40, Sew(piece.Id, k).H, 1);
        }
        Assert.Equal(4, piece.Edges.Count);
    }

    [Fact]
    public void Una_franja_por_una_costura_curva_y_la_de_al_lado()
    {
        var edges = doc.PieceOf(front).Edges;
        var piece = Made(SewnParts.Fusible(doc, front, 3, [edges[3].LineId, edges[4].LineId], 50, new PieceNaming("Vista", false)));
        for (var k = 0; k < 3; k++)
        {
            var d = doc.ForSize(k);
            Assert.InRange(Math.Abs(Polygon.SignedArea(d.PieceSewLine(d.PieceOf(piece.Id)))), 15_000, 30_000);
        }
    }

    [Fact]
    public void Lo_que_no_vale_de_la_entretela_lo_dice()
    {
        Assert.Contains("ancha", Assert.Throws<ArgumentException>(() => SewnParts.Fusible(doc, front, 3, [doc.PieceOf(front).Edges[0].LineId], 900, new PieceNaming(null, false))).Message);
        Assert.Contains("seguid", Assert.Throws<ArgumentException>(() => SewnParts.Fusible(doc, front, 3, [doc.PieceOf(front).Edges[0].LineId, doc.PieceOf(front).Edges[2].LineId], 30, new PieceNaming(null, false))).Message);
        Assert.Throws<ArgumentException>(() => SewnParts.Fusible(doc, front, -1, null, 0, new PieceNaming(null, false)));
        Assert.Throws<ArgumentException>(() => SewnParts.Fusible(doc, front, 200, null, 0, new PieceNaming(null, false)));
    }
}
