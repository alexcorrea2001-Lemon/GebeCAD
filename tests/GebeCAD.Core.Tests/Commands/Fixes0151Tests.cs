using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Commands;

/// <summary>Arreglos de la 0.15.1: línea que arranca sobre otra línea, pieza repetida y piquete repetido en una esquina.</summary>
public class Fixes0151Tests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public Fixes0151Tests() => stack = new UndoStack(doc);

    private int AddLine(Vec2 a, Vec2 b)
    {
        var c = Construct.Line((null, a), (null, b));
        stack.Execute(c);
        return c.CreatedLineIds[0];
    }

    private int Rectangle()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        return create.CreatedId;
    }

    [Fact]
    public void Linea_que_empieza_en_mitad_de_otra_la_parte_y_comparte_el_punto()
    {
        var a = AddLine(new Vec2(0, 0), new Vec2(100, 0));
        stack.Execute(Construct.LineTouching((null, new Vec2(40, 0), a), (null, new Vec2(40, 80), null)));

        Assert.Equal(3, doc.Lines.Count);
        var cut = doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(40, 0)));
        Assert.Equal(3, doc.Lines.Count(l => l.PointIds.Contains(cut.Id)));
        Assert.Equal(4, doc.Points.Count);

        stack.Undo();
        Assert.Single(doc.Lines);
        Assert.Equal(2, doc.Points.Count);
        stack.Redo();
        Assert.Equal(3, doc.Lines.Count);
    }

    [Fact]
    public void Linea_entre_dos_lineas_parte_las_dos()
    {
        var a = AddLine(new Vec2(0, 0), new Vec2(100, 0));
        var b = AddLine(new Vec2(0, 100), new Vec2(100, 100));
        stack.Execute(Construct.LineTouching((null, new Vec2(30, 0), a), (null, new Vec2(70, 100), b)));

        Assert.Equal(5, doc.Lines.Count);
        Assert.Equal(6, doc.Points.Count);
        stack.Undo();
        Assert.Equal(2, doc.Lines.Count);
        Assert.Equal(4, doc.Points.Count);
    }

    [Fact]
    public void El_clic_cerca_de_la_linea_se_lleva_a_la_linea()
    {
        var a = AddLine(new Vec2(0, 0), new Vec2(100, 0));
        stack.Execute(Construct.LineTouching((null, new Vec2(40, 0.3), a), (null, new Vec2(40, 80), null)));
        Assert.Contains(doc.Points, p => p.Position.NearlyEquals(new Vec2(40, 0)));
    }

    [Fact]
    public void Linea_desde_el_contorno_de_una_pieza_mantiene_la_pieza()
    {
        var pieceId = Rectangle();
        var bottom = doc.Lines.First(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y) < 1e-9));
        var areaBefore = Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.PieceOf(pieceId))));

        stack.Execute(Construct.LineTouching((null, new Vec2(50, 0), bottom.Id), (null, new Vec2(50, -60), null)));

        var piece = doc.PieceOf(pieceId);
        Assert.Equal(5, piece.Edges.Count);
        Assert.Equal(areaBefore, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(piece))), 6);
        stack.Undo();
        Assert.Equal(4, doc.PieceOf(pieceId).Edges.Count);
    }

    [Fact]
    public void Sin_linea_debajo_funciona_como_siempre()
    {
        stack.Execute(Construct.LineTouching((null, new Vec2(0, 0), null), (null, new Vec2(50, 0), null)));
        Assert.Single(doc.Lines);
    }

    [Fact]
    public void No_se_crea_dos_veces_la_misma_pieza()
    {
        Rectangle();
        var lines = doc.Lines.Select(l => l.Id).ToArray();
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new CreatePieceCommand(lines)));
        Assert.Contains("Ya hay una pieza", e.Message);
        Assert.Single(doc.Pieces);
    }

    [Fact]
    public void No_se_pone_dos_veces_el_piquete_en_la_misma_esquina()
    {
        var pieceId = Rectangle();
        var piece = doc.PieceOf(pieceId);
        var first = doc.LineOf(piece.Edges[0].LineId);
        var next = doc.LineOf(piece.Edges[1].LineId);
        var corner = new[] { first.StartPointId, first.EndPointId }.Single(id => id == next.StartPointId || id == next.EndPointId);
        double At(LineEntity l) => corner == l.EndPointId ? doc.LineLength(l) : 0;
        stack.Execute(new AddNotchCommand(pieceId, first.Id, At(first)));
        // La misma esquina, ahora desde la otra línea que llega a ella.
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new AddNotchCommand(pieceId, next.Id, At(next))));
        Assert.Contains("Ya hay un piquete", e.Message);
        Assert.Single(doc.PieceOf(pieceId).Notches);
    }
}
