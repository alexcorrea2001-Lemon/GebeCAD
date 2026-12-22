using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.35: mover y girar varias piezas, voltear sobre una línea, colocar y girar con ángulo, posiciones guardadas y anclar.</summary>
public class PiecePlacingTests : LinesFixture
{
    private int Other(double x, double y)
    {
        var rect = Construct.Rectangle(new Vec2(x, y), 60, 40);
        Stack.Execute(rect);
        var piece = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(piece);
        return piece.CreatedId;
    }

    private bool Has(int piece, double x, double y) => Doc.PieceSewLine(Doc.PieceOf(piece)).Any(p => p.NearlyEquals(new Vec2(x, y), 0.001));

    [Fact]
    public void Mover_y_girar_varias_a_la_vez()
    {
        var (a, _) = Box();
        var b = Other(300, 0);
        Stack.Execute(PiecePlacing.Move(Doc, [a, b], new Vec2(10, 20)));
        Assert.True(Has(a, 10, 20) && Has(b, 310, 20));
        Stack.Execute(PiecePlacing.Rotate(Doc, [a, b], 90, new Vec2(10, 20)));
        Assert.True(Has(a, 10, 20) && Has(a, -90, 180) && Has(b, 10, 320));
        Stack.Undo();
        Stack.Undo();
        Assert.True(Has(a, 0, 0) && Has(b, 300, 0));
    }

    [Theory]
    [InlineData(10, 1, true, -5.7106)]
    [InlineData(10, 1, false, 84.2894)]
    [InlineData(-10, 1, true, 5.7106)]
    [InlineData(1, -10, false, -5.7106)]
    public void Girar_hasta_alinear_con_un_eje_por_el_camino_corto(double x, double y, bool horizontal, double degrees) =>
        Assert.Equal(degrees, PiecePlacing.AngleToAxis(new Vec2(3, 3), new Vec2(3 + x, 3 + y), horizontal), 3);

    [Theory]
    [InlineData(14.9, -5.1, 10, -10)]
    [InlineData(-0.2, 0.3, 0, 0)]
    public void Cruce_de_la_rejilla_mas_cercano(double x, double y, double gx, double gy) =>
        Assert.Equal(new Vec2(gx, gy), PiecePlacing.GridPoint(new Vec2(x, y)));

    [Fact]
    public void Voltear_sobre_una_linea()
    {
        var (a, l) = Box();
        // Sobre su lado derecho: queda al otro lado, tocándolo.
        Stack.Execute(PiecePlacing.FlipAbout(Doc, a, l[1]));
        Assert.True(Has(a, 160, 0) && Has(a, 320, 0) && !Has(a, 0, 0));
        Assert.Equal(16000, Area(a), 6);
    }

    [Fact]
    public void Colocar_un_sitio_sobre_otro_con_angulo_o_distancia()
    {
        var (a, _) = Box();
        var b = Other(300, 300);
        // El medio del lado de abajo de b sobre el medio del lado de arriba de a, las líneas en la misma dirección.
        Stack.Execute(PiecePlacing.Place(Doc, b, new Vec2(330, 300), new Vec2(1, 0), new Vec2(80, 100), new Vec2(1, 0), 0));
        Assert.True(Has(b, 50, 100) && Has(b, 110, 100));
        Stack.Undo();
        Stack.Execute(PiecePlacing.Place(Doc, b, new Vec2(330, 300), new Vec2(1, 0), new Vec2(80, 100), new Vec2(1, 0), 30));
        Assert.True(Has(b, 80 + 30 * Math.Cos(Math.PI / 6), 115));
        Assert.Equal(30, PiecePlacing.AngleForGap(30, 15), 6);
        Assert.Throws<ArgumentException>(() => PiecePlacing.AngleForGap(30, 31));
    }

    [Fact]
    public void Direccion_de_una_linea_desde_un_sitio_hacia_el_clic()
    {
        var (_, l) = Box();
        Near(new(1, 0), PiecePlacing.DirectionAt(Doc, l[0], new Vec2(50, 0), new Vec2(90, 0)));
        Near(new(-1, 0), PiecePlacing.DirectionAt(Doc, l[0], new Vec2(50, 0), new Vec2(20, 0)));
        // En una punta solo hay un sentido.
        Near(new(-1, 0), PiecePlacing.DirectionAt(Doc, l[0], new Vec2(160, 0), new Vec2(160, 0)));
    }

    [Fact]
    public void Posiciones_guardadas()
    {
        var (a, _) = Box();
        var b = Other(300, 0);
        Stack.Execute(PiecePlacing.SavePosition(Doc, "Montada", [a, b]));
        Stack.Execute(PiecePlacing.Rotate(Doc, [a], 37, new Vec2(20, 20)));
        Stack.Execute(PieceMoves.Flip(Doc, a, true, false));
        Stack.Execute(PiecePlacing.Move(Doc, [b], new Vec2(500, 0)));
        Stack.Execute(PiecePlacing.SavePosition(Doc, null, [a]));
        Assert.Equal(["Montada", "1"], Doc.Positions.Select(p => p.Name));
        // Se guardan en el archivo.
        var again = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(["Montada", "1"], again.Positions.Select(p => p.Name));
        PiecePlacing.UsePosition(again, "Montada", null).Do(again);
        Assert.Contains(again.PieceSewLine(again.FindPiece(a)!), p => p.NearlyEquals(new Vec2(160, 100), 0.001));
        // Solo una de las dos.
        Stack.Execute(PiecePlacing.UsePosition(Doc, "Montada", [a]));
        Assert.True(Has(a, 0, 0) && Has(a, 160, 100) && Has(b, 800, 0));
        Stack.Execute(PiecePlacing.UsePosition(Doc, "Montada", null));
        Assert.True(Has(b, 300, 0));
        Stack.Execute(PiecePlacing.UsePosition(Doc, "1", null));
        Assert.False(Has(a, 0, 0));
        // Guardar con el mismo nombre la cambia; quitar una pieza deja la posición para las demás.
        Stack.Execute(PiecePlacing.RemovePosition(Doc, "Montada", [b]));
        Assert.Equal([a], Doc.Positions[0].Poses.Keys);
        Stack.Execute(PiecePlacing.RemovePosition(Doc, "Montada", null));
        Assert.Equal(["1"], Doc.Positions.Select(p => p.Name));
        Stack.Undo();
        Assert.Equal(2, Doc.Positions.Count);
        Assert.Throws<ArgumentException>(() => PiecePlacing.UsePosition(Doc, "No está", null));
    }

    [Fact]
    public void Volver_a_como_estaba_deshace_giros_y_volteos_sin_moverla_de_sitio()
    {
        var (a, _) = Box();
        Stack.Execute(Shrinkage.Percent(Doc, [a], 10, 0));
        Stack.Execute(PiecePlacing.Rotate(Doc, [a], 37, new Vec2(0, 0)));
        Stack.Execute(PieceMoves.Flip(Doc, a, false, true));
        Stack.Execute(PiecePlacing.Move(Doc, [a], new Vec2(1000, 0)));
        var center = PieceMoves.Center(Doc, a);
        Stack.Execute(PiecePlacing.BackToStart(Doc, a));
        Near(center, PieceMoves.Center(Doc, a));
        var sew = Doc.PieceSewLine(Doc.PieceOf(a));
        Assert.Equal(176, sew.Max(p => p.X) - sew.Min(p => p.X), 4);
        Assert.Equal(100, sew.Max(p => p.Y) - sew.Min(p => p.Y), 4);
        Assert.Throws<ArgumentException>(() => PiecePlacing.BackToStart(Doc, a));
    }

    [Fact]
    public void Una_pieza_anclada_no_se_mueve()
    {
        var (a, _) = Box();
        var b = Other(300, 0);
        Stack.Execute(new AnchorPiecesCommand([a]));
        Assert.True(Doc.IsAnchored(a));
        var e = Assert.Throws<ArgumentException>(() => Stack.Execute(PiecePlacing.Move(Doc, [a], new Vec2(10, 0))));
        Assert.Contains("anclada", e.Message);
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMoves.Rotate(Doc, a, 10, Vec2.Zero)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(PiecePlacing.Move(Doc, [b, a], new Vec2(10, 0))));
        Assert.True(Has(a, 0, 0) && Has(b, 300, 0));
        // Encogerla no es moverla.
        Stack.Execute(Shrinkage.Percent(Doc, [a], 10, 0));
        Assert.True(GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc)).IsAnchored(a));
        Stack.Execute(new AnchorPiecesCommand([a]));
        Assert.False(Doc.IsAnchored(a));
        Stack.Execute(PiecePlacing.Move(Doc, [a], new Vec2(10, 0)));
    }

    [Fact]
    public void Sitio_del_contorno_para_marcar_un_piquete()
    {
        var (a, l) = Box();
        Assert.Equal((l[0], 40.0), PiecePlacing.EdgeAt(Doc, Doc.PieceOf(a), new Vec2(40, 0)));
        Assert.Equal((l[1], 30.0), PiecePlacing.EdgeAt(Doc, Doc.PieceOf(a), new Vec2(160, 30)));
    }
}
