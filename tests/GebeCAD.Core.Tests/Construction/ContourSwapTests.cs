using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.30: reemplazar e intercambiar el contorno por una línea de dentro, y recortar.</summary>
public class ContourSwapTests : LinesFixture
{
    [Theory]
    [InlineData(0, 160)]    // llega justo al contorno
    [InlineData(30, 120)]   // se queda corta: se alarga
    [InlineData(-25, 190)]  // se pasa: se recorta
    public void Reemplazar_el_contorno_de_arriba(double from, double to)
    {
        var (piece, _) = Box();
        var inner = Line([new(from, 60), new(to, 60)]);
        Stack.Execute(ContourSwap.Replace(Doc, piece, [inner], new Vec2(80, 100), keepOld: false));
        Assert.Equal(160 * 60, Area(piece), 1);
        var p = Doc.PieceOf(piece);
        Assert.True(p.UsesLine(inner));
        Assert.Equal(4, p.Edges.Count);
        Assert.Equal(4, Doc.Lines.Count);
        Assert.Equal(160, Length(inner), 3);
        Assert.All(p.SeamMm, s => Assert.Equal(10, s));
        Stack.Undo();
        Assert.Equal(16000, Area(piece), 1);
        Assert.False(Doc.PieceOf(piece).UsesLine(inner));
    }

    [Fact]
    public void El_clic_dice_que_lado_se_cambia()
    {
        var (piece, _) = Box();
        var inner = Line([new(0, 60), new(160, 60)]);
        Stack.Execute(ContourSwap.Replace(Doc, piece, [inner], new Vec2(80, 0), false));
        Assert.Equal(160 * 40, Area(piece), 1);
    }

    [Fact]
    public void Intercambiar_deja_la_vieja_dentro()
    {
        var (piece, lines) = Box();
        var inner = Line([new(0, 60), new(160, 60)]);
        Stack.Execute(ContourSwap.Replace(Doc, piece, [inner], new Vec2(80, 100), keepOld: true));
        var p = Doc.PieceOf(piece);
        Assert.Equal(160 * 60, Area(piece), 1);
        Assert.Equal(3, p.Internals.Count);
        Assert.True(p.UsesInternal(lines[2]));
        Assert.False(p.UsesInternal(inner));
    }

    [Fact]
    public void Una_curva_corta_se_alarga_recta()
    {
        var (piece, _) = Box();
        var inner = Line([new(20, 60), new(80, 70), new(140, 60)]);
        Stack.Execute(ContourSwap.Replace(Doc, piece, [inner], new Vec2(80, 100), false));
        Assert.Equal(0, Start(inner).X, 2);
        Assert.Equal(160, End(inner).X, 2);
        Assert.InRange(Area(piece), 160 * 55, 160 * 70);
    }

    [Fact]
    public void Varias_lineas_seguidas()
    {
        var (piece, _) = Box();
        var add = new AddGeometryCommand([new(0, 60), new(80, 40), new(160, 60)],
            [(Core.Model.LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]), (Core.Model.LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)])], "x");
        Stack.Execute(add);
        Stack.Execute(ContourSwap.Replace(Doc, piece, add.CreatedLineIds, new Vec2(80, 100), false));
        Assert.Equal(160 * 50, Area(piece), 1);
        Assert.Equal(5, Doc.PieceOf(piece).Edges.Count);
    }

    [Fact]
    public void No_vale_una_linea_del_contorno()
    {
        var (piece, lines) = Box();
        Assert.Throws<ArgumentException>(() => ContourSwap.Replace(Doc, piece, [lines[0]], new Vec2(80, 100), false));
    }

    [Fact]
    public void Recortar_quita_lo_que_sale_de_la_pieza()
    {
        var (piece, _) = Box();
        var id = Line([new(-30, 50), new(200, 50)]);
        Stack.Execute(ContourSwap.Clip(Doc, id, new Vec2(80, 50)));
        Near(new(0, 50), Start(id));
        Near(new(160, 50), End(id));
        Assert.Equal(4, Doc.PieceOf(piece).Edges.Count);
        Assert.Equal(6, Doc.Points.Count);
    }

    [Fact]
    public void Recortar_se_queda_con_el_trozo_del_clic()
    {
        Box();
        var id = Line([new(-30, 50), new(100, 50)]);
        Stack.Execute(ContourSwap.Clip(Doc, id, new Vec2(-20, 50)));
        Assert.Equal(30, Length(id), 3);
        Near(new(-30, 50), Start(id));
    }

    [Fact]
    public void Recortar_una_que_no_sale_avisa()
    {
        var (_, lines) = Box();
        var id = Line([new(20, 50), new(100, 50)]);
        Assert.Throws<ArgumentException>(() => Stack.Execute(ContourSwap.Clip(Doc, id, new Vec2(50, 50))));
        Assert.Throws<ArgumentException>(() => Stack.Execute(ContourSwap.Clip(Doc, lines[0], new Vec2(50, 0))));
    }
}
