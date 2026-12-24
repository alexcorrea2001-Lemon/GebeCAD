using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.54: huecos dentro de una pieza, con su margen hacia dentro.</summary>
public class HoleTests : LinesFixture
{
    private int[] Window(double x, double y, double w, double h)
    {
        var rect = Construct.Rectangle(new Vec2(x, y), w, h);
        Stack.Execute(rect);
        return [.. rect.CreatedLineIds];
    }

    private static double Size(IReadOnlyList<Vec2> ring) => Math.Abs(Polygon.SignedArea(ring));

    private Hole Only(int piece) => Assert.Single(Doc.HolesOf(Doc.PieceOf(piece)));

    [Fact]
    public void Un_clic_dentro_de_lineas_cerradas_hace_el_hueco_con_su_margen_hacia_dentro()
    {
        var (piece, _) = Box();
        var lines = Window(40, 30, 60, 40);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 50), 5));
        var hole = Only(piece);
        Assert.Equal(60 * 40, Size(hole.Sew), 6);
        Assert.Equal(50 * 30, Size(hole.Cut), 6);
        Assert.Equal(4, Doc.PieceOf(piece).Internals.Count);
        Assert.All(lines, id => Assert.Equal("H", Doc.LineOf(id).Label));
        Stack.Undo();
        Assert.Empty(Doc.HolesOf(Doc.PieceOf(piece)));
        Assert.All(lines, id => Assert.Null(Doc.LineOf(id).Label));
    }

    [Fact]
    public void Un_circulo_tambien_vale_y_el_margen_se_puede_cambiar_o_quitar()
    {
        var (piece, _) = Box();
        Stack.Execute(Circles.Create(Doc, new Vec2(80, 50), 30, false, CircleCenter.None, 0));
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(80, 50), 10));
        Assert.InRange(Size(Only(piece).Cut), Math.PI * 400 * 0.99, Math.PI * 400 * 1.01);
        Stack.Execute(HoleEdits.SetSeam(Doc, piece, Only(piece).LineIds[0], 0));
        Assert.Equal(Size(Only(piece).Sew), Size(Only(piece).Cut), 6);
        Stack.Execute(HoleEdits.Remove(Doc, piece, new Vec2(80, 50)));
        Assert.Empty(Doc.HolesOf(Doc.PieceOf(piece)));
        Assert.NotEmpty(Doc.PieceOf(piece).Internals);
    }

    [Fact]
    public void Si_el_margen_no_cabe_lo_dice_y_no_toca_nada()
    {
        var (piece, _) = Box();
        Window(40, 30, 60, 16);
        foreach (var seam in new[] { 8.0, 9, 14, 40 })
            Assert.Contains("pequeño", Assert.Throws<ArgumentException>(() => Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 38), seam))).Message);
        Assert.Empty(Doc.PieceOf(piece).Internals);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 38), 7));
        Assert.Equal(46 * 2, Size(Only(piece).Cut), 6);
    }

    [Fact]
    public void Una_linea_abierta_no_es_un_hueco()
    {
        var (piece, _) = Box();
        Line([new(40, 30), new(100, 30), new(100, 70)], 1);
        Assert.Contains("cerrada", Assert.Throws<ArgumentException>(() => HoleEdits.Make(Doc, piece, new Vec2(90, 40), 5)).Message);
    }

    [Fact]
    public void Al_partir_una_de_sus_lineas_sigue_siendo_el_mismo_hueco()
    {
        var (piece, _) = Box();
        var lines = Window(40, 30, 60, 40);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 50), 5));
        Stack.Execute(LineEdits.Split(Doc, lines[1], true, 15));
        Assert.Equal(5, Only(piece).LineIds.Count);
        Assert.Equal(50 * 30, Size(Only(piece).Cut), 6);
    }

    [Fact]
    public void Se_guarda_se_copia_y_se_mueve_con_la_pieza()
    {
        var (piece, _) = Box();
        Window(40, 30, 60, 40);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 50), 5));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(1500, Size(Assert.Single(read.HolesOf(read.PieceOf(piece))).Cut), 6);
        Stack.Execute(PieceEdits.Mirror(Doc, piece, Line([new(300, 0), new(300, 100)])));
        Assert.Equal(1500, Size(Assert.Single(Doc.HolesOf(Doc.Pieces[^1])).Cut), 6);
    }

    [Fact]
    public void En_una_pieza_simetrica_salen_los_dos_y_el_que_parte_el_lomo_sale_entero()
    {
        var (piece, edges) = Box();
        Window(40, 60, 60, 20);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 70), 5));
        // Media ventana que acaba en el lado izquierdo, que va a ser el lomo.
        Line([new(0, 20), new(30, 20), new(30, 40), new(0, 40)], 1, 2);
        Stack.Execute(PieceEdits.MakeMirrored(Doc, piece, edges[3], MirrorNotches.None));
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(10, 30), 4));
        var all = Doc.WholeHolesOf(Doc.PieceOf(piece)).Select(h => Math.Round(Size(h.Cut), 3)).Order().ToArray();
        Assert.Equal([50 * 10, 50 * 10, 52 * 12], all);
    }

    [Fact]
    public void En_el_papel_se_corta_el_hueco_y_la_costura_va_aparte()
    {
        var (piece, _) = Box();
        Window(40, 30, 60, 40);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 50), 5));
        var paths = PlotDrawing.Details(Doc, Doc.PieceOf(piece));
        Assert.Equal(1500, Size(Assert.Single(paths, p => p.Kind == PlotKind.Cut).Points), 6);
        Assert.Equal(2, paths.Count(p => p.Kind == PlotKind.Sew));
        Assert.DoesNotContain(paths, p => p.Kind == PlotKind.Internal);
    }

    [Theory]
    [InlineData(DxfFlavor.Aama)]
    [InlineData(DxfFlavor.Astm)]
    public void El_DXF_lo_lleva_y_lo_trae_con_su_margen(DxfFlavor flavor)
    {
        var (piece, _) = Box();
        Window(40, 30, 60, 40);
        Stack.Execute(HoleEdits.Make(Doc, piece, new Vec2(60, 50), 5));
        var text = AamaDxf.Write(Doc, new DxfOptions(flavor, false, "X"), new DateTime(2026, 1, 1));
        var read = AamaDxf.Read(text).Document;
        var hole = Assert.Single(read.HolesOf(Assert.Single(read.Pieces)));
        Assert.Equal(2400, Size(hole.Sew), 1);
        Assert.Equal(1500, Size(hole.Cut), 1);
    }
}
