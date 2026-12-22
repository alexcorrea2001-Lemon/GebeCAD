using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.31: margen en cuña, tabla de costuras y cambiar costura por corte.</summary>
public class SeamEditsTests : LinesFixture
{
    private IReadOnlyList<Vec2> Cut(int piece) => Doc.PieceCutLine(Doc.PieceOf(piece));
    private void Has(int piece, double x, double y) => Assert.Contains(Cut(piece), p => p.NearlyEquals(new Vec2(x, y), 0.02));

    [Fact]
    public void Margen_en_cuna()
    {
        var (piece, lines) = Box();
        Stack.Execute(new SetSeamTaperCommand(piece, lines[0], 10, 30));
        Has(piece, -10, -8.75);
        Has(piece, 170, -31.25);
        Assert.Equal(30, Doc.PieceOf(piece).SeamMm[0]);
        // Un piquete a la mitad sale en su corte: a 2 cm.
        Stack.Execute(new AddNotchCommand(piece, lines[0], 80));
        Near(new(80, -20), Doc.NotchGeometry(Doc.PieceOf(piece), Doc.PieceOf(piece).Notches[0]).Outer);
        Stack.Execute(new SetSeamCommand(piece, 0, 15));
        Assert.Empty(Doc.PieceOf(piece).Style.Tapers);
        Has(piece, 170, -15);
    }

    [Fact]
    public void Cuna_desde_cero_y_valores_malos()
    {
        var (piece, lines) = Box();
        Stack.Execute(new SetSeamTaperCommand(piece, lines[0], 0, 20));
        Assert.InRange(Math.Abs(Polygon.SignedArea(Cut(piece))), 160 * 100, 180 * 130);
        Assert.Throws<ArgumentException>(() => Stack.Execute(new SetSeamTaperCommand(piece, lines[0], -1, 20)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(new SetSeamTaperCommand(piece, 9999, 1, 20)));
    }

    [Fact]
    public void La_cuna_se_reparte_al_cortar_la_linea_y_se_guarda()
    {
        var (piece, lines) = Box();
        Stack.Execute(new SetSeamTaperCommand(piece, lines[0], 10, 30));
        Stack.Execute(LineEdits.Split(Doc, lines[0], true, 40));
        var tapers = Doc.PieceOf(piece).Style.Tapers;
        Assert.Equal(2, tapers.Count);
        Assert.Equal((10, 15), (tapers[0].StartMm, tapers[0].EndMm));
        Assert.Equal((15, 30), (tapers[1].StartMm, tapers[1].EndMm));
        Has(piece, 170, -31.25);
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(tapers, opened.Pieces[0].Style.Tapers);
    }

    [Fact]
    public void Tabla_de_costuras_por_nombre_de_linea()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineNames.Set(Doc, lines[0], "BAJO"));
        Stack.Execute(LineNames.Set(Doc, lines[1], "COSTADO"));
        Stack.Execute(new SetSeamTableCommand([new("bajo", 40), new("COSTADO", 15)]));
        Assert.Equal(2, SeamTable.Matches(Doc, [piece]));
        Stack.Execute(SeamTable.Apply(Doc, [piece]));
        Assert.Equal([40, 15, 10, 10], Doc.PieceOf(piece).SeamMm);
        var opened = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(Doc.SeamTable, opened.SeamTable);
        Stack.Undo();
        Stack.Undo();
        Assert.Empty(Doc.SeamTable);
        Assert.Throws<ArgumentException>(() => SeamTable.Apply(Doc, [piece]));
        Assert.Throws<ArgumentException>(() => Stack.Execute(new SetSeamTableCommand([new("A", 10), new("a", 20)])));
    }

    [Fact]
    public void Lo_dibujado_era_el_corte()
    {
        var (piece, lines) = Box();
        Stack.Execute(new SetSeamCommand(piece, 0, 30));
        Stack.Execute(SeamEdits.DrawnIsCut(Doc, piece, null));
        // El corte queda donde estaba el dibujo y la costura pasa a ir por dentro.
        Assert.Equal(16000, Math.Abs(Polygon.SignedArea(Cut(piece))), 3);
        Assert.Equal(140 * 60, Area(piece), 3);
        Near(new(10, 30), Start(lines[0]));
        Assert.Equal(lines, Doc.PieceOf(piece).Edges.Select(e => e.LineId));
    }

    [Fact]
    public void Lo_dibujado_era_el_corte_sin_margen_puesto()
    {
        var (piece, _) = Box(0);
        Assert.Throws<ArgumentException>(() => Stack.Execute(SeamEdits.DrawnIsCut(Doc, piece, null)));
        Stack.Execute(SeamEdits.DrawnIsCut(Doc, piece, 10));
        Assert.Equal(16000, Math.Abs(Polygon.SignedArea(Cut(piece))), 3);
        Assert.Equal(140 * 80, Area(piece), 3);
    }

    [Fact]
    public void Un_margen_que_no_cabe_por_dentro_avisa()
    {
        var (piece, _) = Box(60);
        Assert.Throws<ArgumentException>(() => Stack.Execute(SeamEdits.DrawnIsCut(Doc, piece, null)));
        Assert.Equal(16000, Area(piece), 6);
    }

    [Fact]
    public void Dibujar_el_corte_deja_la_costura_dentro()
    {
        var (piece, _) = Box();
        Stack.Execute(SeamEdits.DrawTheCut(Doc, piece));
        var p = Doc.PieceOf(piece);
        Assert.Equal(180 * 120, Area(piece), 3);
        Assert.All(p.SeamMm, s => Assert.Equal(0, s));
        Assert.Equal(4, p.Internals.Count);
        Assert.Equal(520, p.Internals.Sum(i => Length(i.LineId)), 3);
    }
}
