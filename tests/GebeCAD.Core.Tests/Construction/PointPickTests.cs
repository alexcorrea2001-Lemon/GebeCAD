using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.28: formas de situar el siguiente punto (menú del botón derecho).</summary>
public class PointPickTests
{
    private readonly PatternDocument doc = new();
    private readonly LineEntity flat;

    public PointPickTests()
    {
        var stack = new UndoStack(doc);
        var add = new AddGeometryCommand(
            [new Vec2(0, 0), new Vec2(200, 0), new Vec2(50, -50), new Vec2(50, 50)],
            [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]), (LineKind.Straight, [VertexRef.New(2), VertexRef.New(3)])], "x");
        stack.Execute(add);
        flat = doc.LineOf(add.CreatedLineIds[0]);
    }

    private static void Same(Vec2 expected, Vec2 actual) => Assert.True(actual.NearlyEquals(expected, 1e-6), $"{actual} ≠ {expected}");

    [Fact]
    public void Punto_medio() => Same(new Vec2(100, 0), PointPick.Midpoint(doc, flat));

    [Theory]
    [InlineData(10, 50)]
    [InlineData(90, 100)]
    [InlineData(195, 150)]
    public void Multiple_proporcional_va_a_la_marca_mas_cercana(double mouse, double expected) =>
        Same(new Vec2(expected, 0), PointPick.NearestDivision(doc, flat, new Vec2(mouse, 3), 4));

    [Fact]
    public void Multiple_a_distancia_cuenta_desde_el_inicio() => Same(new Vec2(90, 0), PointPick.NearestStep(doc, flat, new Vec2(100, 2), 30));

    [Fact]
    public void Multiple_a_distancia_mayor_que_la_linea_da_error() =>
        Assert.Throws<ArgumentException>(() => PointPick.NearestStep(doc, flat, new Vec2(100, 2), 300));

    [Fact]
    public void Interseccion_mas_cercana()
    {
        Same(new Vec2(50, 0), PointPick.NearestIntersection(doc, new Vec2(55, 5), 20)!.Value);
        Assert.Null(PointPick.NearestIntersection(doc, new Vec2(150, 5), 20));
    }

    [Fact]
    public void Por_la_perpendicular() => Same(new Vec2(80, 60), PointPick.OnPerpendicular(doc, flat, new Vec2(80, 0), new Vec2(130, 60)));

    [Fact]
    public void Por_la_tangente() => Same(new Vec2(130, 0), PointPick.OnTangent(doc, flat, new Vec2(80, 0), new Vec2(130, 60)));

    [Fact]
    public void A_una_distancia_de_un_punto_hacia_el_lado_del_raton()
    {
        Same(new Vec2(80, 0), PointPick.AtDistance(doc, flat, new Vec2(50, 0), 30, new Vec2(180, 5)));
        Same(new Vec2(20, 0), PointPick.AtDistance(doc, flat, new Vec2(50, 0), 30, new Vec2(5, 5)));
        Assert.Throws<ArgumentException>(() => PointPick.AtDistance(doc, flat, new Vec2(50, 0), 60, new Vec2(5, 5)));
    }

    [Fact]
    public void La_referencia_se_engancha_a_un_punto_cercano_de_la_linea() =>
        Same(new Vec2(200, 0), PointPick.Reference(doc, flat, new Vec2(197, 1), 5));

    [Fact]
    public void La_referencia_se_engancha_a_un_piquete()
    {
        var stack = new UndoStack(doc);
        var rect = Construct.Rectangle(new Vec2(1000, 0), 200, 100);
        stack.Execute(rect);
        var piece = new CreatePieceCommand(rect.CreatedLineIds, seamMm: 0);
        stack.Execute(piece);
        var line = rect.CreatedLineIds[0];
        doc.ReplacePiece(doc.PieceOf(piece.CreatedId).WithNotches([new Notch(line, 70)]));
        var at = Polyline.AtDistance(doc.LinePolyline(doc.LineOf(line)), 70).Point;
        var near = Polyline.AtDistance(doc.LinePolyline(doc.LineOf(line)), 73).Point;
        Same(at, PointPick.Reference(doc, doc.LineOf(line), near, 5));
    }
}
