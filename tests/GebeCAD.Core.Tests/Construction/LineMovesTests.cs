using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.30: mover y girar líneas: topar, ancla, dos a la vez, cualquier eje, por distancia, fijar y girar, ejes X/Y.</summary>
public class LineMovesTests : LinesFixture
{
    [Fact]
    public void Topar_moviendo()
    {
        var id = Line([new(0, 0), new(10, 0)]);
        var wall = Line([new(-50, 30), new(50, 30)]);
        Assert.Equal(30, LineBump.Distance(Doc, id, new Vec2(0, 1), wall)!.Value, 6);
        Assert.Null(LineBump.Distance(Doc, id, new Vec2(0, -1), wall));
    }

    [Fact]
    public void Topar_moviendo_con_la_punta_de_la_otra()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        var peak = Line([new(20, 60), new(50, 40), new(80, 60)], 1);
        Assert.Equal(40, LineBump.Distance(Doc, id, new Vec2(0, 1), peak)!.Value, 6);
    }

    [Fact]
    public void Topar_girando()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        var other = Line([new(0, 50), new(50, 50)]);
        Assert.Equal(45, LineBump.Angle(Doc, id, Vec2.Zero, other, counterClockwise: true)!.Value, 4);
        Assert.Equal(-270, LineBump.Angle(Doc, id, Vec2.Zero, other, counterClockwise: false)!.Value, 4);
        var far = Line([new(300, 0), new(300, 50)]);
        Assert.Null(LineBump.Angle(Doc, id, Vec2.Zero, far, true));
    }

    [Fact]
    public void Con_ancla_la_linea_conserva_su_largo_y_las_vecinas_se_adaptan()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.InsertPoint(Doc, lines[1], 50));
        Stack.Execute(LineEdits.MoveAnchored(Doc, lines[0], new Vec2(20, -10), null));
        Assert.Equal(160, Length(lines[0]), 6);
        Near(new(20, -10), Start(lines[0]));
        // El punto de en medio de la vecina acompaña la mitad.
        Near(new(170, 45), Doc.LineVertices(Doc.LineOf(lines[1]))[1]);
        Assert.Equal(4, Doc.PieceOf(piece).Edges.Count);
    }

    [Fact]
    public void Con_ancla_solo_cambia_el_tramo_elegido_de_las_vecinas()
    {
        var (_, lines) = Box();
        Stack.Execute(LineEdits.MoveAnchored(Doc, lines[0], new Vec2(20, 0), 30));
        var right = Doc.LineVertices(Doc.LineOf(lines[1]));
        Assert.Equal(3, right.Count);
        Near(new(180, 0), right[0]);
        Near(new(160, 30), right[1]);
        Near(new(160, 100), right[2]);
    }

    [Fact]
    public void Dos_lineas_a_la_vez()
    {
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 50), new(100, 50)]);
        Stack.Execute(LineEdits.TranslateMany(Doc, [a, b], new Vec2(5, 7)));
        Near(new(5, 7), Start(a));
        Near(new(5, 57), Start(b));
        Stack.Undo();
        Stack.Execute(LineEdits.MoveParallelMany(Doc, [a, b], 10, new Vec2(50, 20)));
        Assert.Equal(10, Start(a).Y, 6);
        Assert.Equal(60, Start(b).Y, 6);
    }

    [Fact]
    public void Girar_sobre_cualquier_sitio()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineEdits.RotateAbout(Doc, id, new Vec2(50, 0), 90));
        Near(new(50, -50), Start(id));
        Near(new(50, 50), End(id));
    }

    [Fact]
    public void Girar_por_distancia()
    {
        Assert.Equal(60, LineEdits.AngleForDistance(Vec2.Zero, new Vec2(100, 0), 100), 6);
        Assert.Equal(-60, LineEdits.AngleForDistance(Vec2.Zero, new Vec2(100, 0), -100), 6);
        Assert.Throws<ArgumentException>(() => LineEdits.AngleForDistance(Vec2.Zero, new Vec2(100, 0), 201));
    }

    [Fact]
    public void Fijar_y_girar()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineEdits.SetAndRotate(Doc, id, new Vec2(20, 0), new Vec2(200, 200), 90));
        Near(new(200, 180), Start(id));
        Near(new(200, 280), End(id));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void Paralela_a_un_eje(bool horizontal, int zero)
    {
        var id = Line([new(0, 0), new(80, 60)]);
        Stack.Execute(LineEdits.MakeParallelToAxis(Doc, id, horizontal, pivotAtStart: true, 0));
        Near(new(0, 0), Start(id));
        Near(zero == 0 ? new(100, 0) : new(0, 100), End(id));
    }

    [Fact]
    public void Paralela_a_un_eje_y_desplazada_hacia_fuera()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.MakeParallelToAxis(Doc, lines[0], true, true, 15));
        Assert.Equal(160 * 115, Area(piece), 1);
    }
}
