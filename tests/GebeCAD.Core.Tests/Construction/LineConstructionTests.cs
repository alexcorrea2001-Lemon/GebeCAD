using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.30: perpendiculares, tangentes, círculos, paralela hasta las vecinas, varias copias y espejo con escalado.</summary>
public class LineConstructionTests : LinesFixture
{
    [Fact]
    public void Perpendicular_entera_sale_hacia_los_dos_lados()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(Perpendiculars.At(Doc, Doc.LineOf(id), new Vec2(40, 0), null, 30, new Vec2(40, 10), whole: true));
        var made = Doc.Lines[^1].Id;
        Near(new(40, -30), Start(made));
        Near(new(40, 30), End(made));
    }

    [Fact]
    public void Perpendicular_desde_un_punto_de_fuera()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(Perpendiculars.From(Doc, Doc.LineOf(id), (null, new Vec2(30, 40)), whole: false));
        var made = Doc.Lines[^1].Id;
        Near(new(30, 40), Start(made));
        Near(new(30, 0), End(made));
        Stack.Undo();
        Stack.Execute(Perpendiculars.From(Doc, Doc.LineOf(id), (null, new Vec2(30, 40)), whole: true));
        Near(new(30, -40), End(Doc.Lines[^1].Id));
        Assert.Throws<ArgumentException>(() => Perpendiculars.From(Doc, Doc.LineOf(id), (null, new Vec2(150, 40)), false));
    }

    [Fact]
    public void Perpendicular_entre_dos_puntos_sale_de_la_mitad()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Near(new(50, 0), Perpendiculars.Middle(Doc, Doc.LineOf(id), new Vec2(20, 3), new Vec2(80, -3)));
    }

    [Fact]
    public void Tangente_en_un_sitio_de_la_curva()
    {
        var circle = Construct.Circle(new Vec2(0, 0), 50);
        Stack.Execute(circle);
        var line = Doc.LineOf(circle.CreatedLineIds[0]);
        var quarter = Doc.LineLength(line) / 2; // arriba del todo
        Stack.Execute(TangentLines.On(Doc, line, quarter, 40, new Vec2(30, 60)));
        var made = Doc.Lines[^1].Id;
        Near(new(0, 50), Start(made), 0.1);
        Near(new(40, 50), End(made), 0.5);
    }

    [Fact]
    public void Tangente_desde_un_punto_de_fuera()
    {
        var circle = Construct.Circle(new Vec2(0, 0), 30);
        Stack.Execute(circle);
        var line = Doc.LineOf(circle.CreatedLineIds[0]); // media de arriba
        Stack.Execute(TangentLines.From(Doc, line, (null, new Vec2(50, 0)), new Vec2(20, 25)));
        var made = Doc.Lines[^1].Id;
        Assert.Equal(40, Length(made), 1);
        Near(new(18, 24), End(made), 0.2);
        var straight = Line([new(200, 0), new(300, 0)]);
        Assert.Throws<ArgumentException>(() => TangentLines.From(Doc, Doc.LineOf(straight), (null, new Vec2(250, 50)), new Vec2(250, 0)));
    }

    [Fact]
    public void Circulo_medido_por_su_circunferencia() => Assert.Equal(50, Circles.RadiusOf(100 * Math.PI), 9);

    [Fact]
    public void Circulo_como_pieza_o_como_linea_interna_con_el_centro_marcado()
    {
        var (piece, _) = Box();
        Stack.Execute(Circles.Create(Doc, new Vec2(80, 50), 20, asPiece: false, CircleCenter.Drill, 3));
        var p = Doc.PieceOf(piece);
        Assert.Equal(2, p.Internals.Count);
        Near(new(80, 50), Assert.Single(p.Drills).Position);
        Stack.Execute(Circles.Create(Doc, new Vec2(400, 50), 20, asPiece: true, CircleCenter.Mark, 3));
        Assert.Equal(2, Doc.Pieces.Count);
        Assert.InRange(Area(Doc.Pieces[1].Id), Math.PI * 400 - 2, Math.PI * 400 + 2);
        Assert.Single(Doc.MarkedPoints);
        Assert.Throws<ArgumentException>(() => Stack.Execute(Circles.Create(Doc, new Vec2(900, 50), 20, false, CircleCenter.Drill, 3)));
    }

    [Fact]
    public void Centros_de_los_circulos()
    {
        Near(new(50, 0), Circles.ThreePoints(new(0, 0), new(50, 50), new(100, 0)));
        // Por dos puntos: el centro va por la mediatriz, hacia donde está el ratón.
        Near(new(50, 20), Circles.TwoPoints(new(0, 0), new(100, 0), null, new Vec2(33, 20)));
        Near(new(30, -40), Circles.TwoPoints(new(0, 0), new(60, 0), 50, new Vec2(33, -5)));
        Assert.Throws<ArgumentException>(() => Circles.TwoPoints(new(0, 0), new(60, 0), 20, new Vec2(33, -5)));
        var a = Line([new(0, 0), new(100, 0)]);
        var b = Line([new(0, 0), new(0, 100)]);
        Near(new(40, 15), Circles.TangentToLine(Doc, Doc.LineOf(a), 40, 15, new Vec2(40, 5)));
        Near(new(20, 20), Circles.TangentToTwo(Doc, Doc.LineOf(a), Doc.LineOf(b), 20, new Vec2(30, 30)));
        Assert.Throws<ArgumentException>(() => Circles.TangentToTwo(Doc, Doc.LineOf(a), Doc.LineOf(b), 150, new Vec2(30, 30)));
    }

    [Fact]
    public void Paralela_hasta_las_lineas_vecinas()
    {
        // Costado derecho inclinado: la paralela del bajo por dentro llega justo a los dos costados.
        var shape = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(new Core.Commands.AddLineCommand(Doc.LineOf(shape).EndPointId, AddPoint(150, 100)));
        Stack.Execute(new Core.Commands.AddLineCommand(Doc.LineOf(shape).StartPointId, AddPoint(0, 100)));
        Stack.Execute(LineEdits.ParallelsToNeighbours(Doc, shape, 20, new Vec2(50, 10), 2));
        var made = Doc.Lines.TakeLast(2).Select(l => l.Id).ToArray();
        Near(new(0, 20), Start(made[0]));
        Near(new(110, 20), End(made[0]));
        Near(new(120, 40), End(made[1]));
    }

    private int AddPoint(double x, double y)
    {
        var c = new Core.Commands.AddPointCommand(new Vec2(x, y));
        Stack.Execute(c);
        return c.CreatedId;
    }

    [Fact]
    public void Varias_copias()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineEdits.CopyMany(Doc, id, new Vec2(0, 10), 3));
        Assert.Equal(4, Doc.Lines.Count);
        Near(new(0, 30), Start(Doc.Lines[^1].Id));
        Assert.Throws<ArgumentException>(() => LineEdits.CopyMany(Doc, id, new Vec2(0, 10), 0));
    }

    [Fact]
    public void Linea_espejo_lleva_el_escalado_reflejado()
    {
        var doc = new PatternDocument(new SizeTable(["38", "40", "42"], 1));
        var stack = new Core.Commands.UndoStack(doc);
        var add = new Core.Commands.AddGeometryCommand([new(0, 0), new(0, 100), new(30, 10), new(40, 60)],
            [(LineKind.Straight, [Core.Commands.VertexRef.New(0), Core.Commands.VertexRef.New(1)]), (LineKind.Straight, [Core.Commands.VertexRef.New(2), Core.Commands.VertexRef.New(3)])], "x")
        { Grades = [null, null, [new Vec2(2, 1), new Vec2(3, 1)], null] };
        stack.Execute(add);
        stack.Execute(LineEdits.Mirror(doc, add.CreatedLineIds[1], add.CreatedLineIds[0]));
        var made = doc.Lines[^1];
        Assert.Equal([new Vec2(-2, 1), new Vec2(-3, 1)], doc.PointOf(made.StartPointId).Grade!);
        Assert.Null(doc.PointOf(made.EndPointId).Grade);
    }
}
