using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class ConstructTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public ConstructTests() => stack = new UndoStack(doc);

    private LineEntity Straight(Vec2 a, Vec2 b)
    {
        var c = new AddGeometryCommand([a, b], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], "x");
        stack.Execute(c);
        return doc.FindLine(c.CreatedLineIds[0])!;
    }

    private LineEntity Curve(params Vec2[] pts)
    {
        var c = new AddGeometryCommand(pts, [(LineKind.Curve, pts.Select((_, i) => VertexRef.New(i)).ToArray())], "x");
        stack.Execute(c);
        return doc.FindLine(c.CreatedLineIds[0])!;
    }

    private Vec2 NewPoint(AddGeometryCommand c, int i = 0) => doc.FindPoint(c.CreatedPointIds[i])!.Position;

    [Fact]
    public void Rectangle_100x200()
    {
        var c = Construct.Rectangle(new Vec2(10, 20), 100, 200);
        stack.Execute(c);
        Assert.Equal(4, doc.Lines.Count);
        Assert.Contains(doc.Points, p => p.Position.NearlyEquals(new Vec2(110, 220)));
        Assert.Equal(600, doc.Lines.Sum(doc.LineLength), 9);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(double.NaN, 100)]
    public void Rectangle_InvalidSize_Throws(double w, double h) =>
        Assert.Throws<ArgumentException>(() => Construct.Rectangle(Vec2.Zero, w, h));

    [Fact]
    public void PointOnLine_30mmFromStart()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.PointOnLine(doc, l, fromStart: true, 30);
        stack.Execute(c);
        Assert.True(NewPoint(c).NearlyEquals(new Vec2(30, 0)));
    }

    [Fact]
    public void PointOnLine_FromEnd()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.PointOnLine(doc, l, fromStart: false, 30);
        stack.Execute(c);
        Assert.True(NewPoint(c).NearlyEquals(new Vec2(70, 0)));
    }

    [Fact]
    public void PointOnLinePercent_25()
    {
        var l = Straight(new(0, 0), new(0, 100));
        var c = Construct.PointOnLinePercent(doc, l, fromStart: true, 25);
        stack.Execute(c);
        Assert.True(NewPoint(c).NearlyEquals(new Vec2(0, 25)));
    }

    [Fact]
    public void PointOnCurve_IsOnCurve()
    {
        var l = Curve(new(0, 0), new(50, 30), new(100, 0));
        var c = Construct.PointOnLinePercent(doc, l, fromStart: true, 50);
        stack.Execute(c);
        Assert.True(Polyline.Closest(doc.LinePolyline(l), NewPoint(c)).Distance < 1e-6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100)]
    [InlineData(150)]
    public void PointOnLine_OutOfRange_Throws(double d)
    {
        var l = Straight(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => Construct.PointOnLine(doc, l, true, d));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(120)]
    public void PointOnLinePercent_OutOfRange_Throws(double p)
    {
        var l = Straight(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => Construct.PointOnLinePercent(doc, l, true, p));
    }

    [Fact]
    public void Intersection_At50_50()
    {
        var a = Straight(new(0, 0), new(100, 100));
        var b = Straight(new(0, 100), new(100, 0));
        var c = Construct.Intersection(doc, a, b, new Vec2(40, 40));
        stack.Execute(c);
        Assert.True(NewPoint(c).NearlyEquals(new Vec2(50, 50)));
    }

    [Fact]
    public void Intersection_ParallelLines_Throws()
    {
        var a = Straight(new(0, 0), new(100, 0));
        var b = Straight(new(0, 10), new(100, 10));
        var ex = Assert.Throws<ArgumentException>(() => Construct.Intersection(doc, a, b, Vec2.Zero));
        Assert.Contains("no se cruzan", ex.Message);
    }

    [Fact]
    public void Intersection_AtExistingEndpoint_Throws()
    {
        var a = Straight(new(0, 0), new(100, 0));
        var b = Straight(new(100, 0), new(100, 100));
        Assert.Throws<ArgumentException>(() => Construct.Intersection(doc, a, b, new Vec2(100, 0)));
    }

    [Fact]
    public void Parallel_10mm_OnMouseSide()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var up = Construct.Parallel(doc, l, 10, sideHint: new Vec2(50, 5));
        var down = Construct.Parallel(doc, l, 10, sideHint: new Vec2(50, -5));
        stack.Execute(up);
        Assert.True(NewPoint(up, 0).NearlyEquals(new Vec2(0, 10)));
        Assert.True(NewPoint(up, 1).NearlyEquals(new Vec2(100, 10)));
        stack.Execute(down);
        Assert.True(NewPoint(down, 0).NearlyEquals(new Vec2(0, -10)));
    }

    [Fact]
    public void Parallel_Curve_KeepsKindAndDistance()
    {
        var l = Curve(new(0, 0), new(50, 30), new(100, 0));
        var c = Construct.Parallel(doc, l, 10, sideHint: new Vec2(50, 100));
        stack.Execute(c);
        var newLine = doc.FindLine(c.CreatedLineIds[0])!;
        Assert.Equal(LineKind.Curve, newLine.Kind);
        foreach (var p in doc.LineVertices(newLine))
            Assert.InRange(Polyline.Closest(doc.LinePolyline(l), p).Distance, 9.9, 10.1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Parallel_InvalidDistance_Throws(double d)
    {
        var l = Straight(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => Construct.Parallel(doc, l, d, new Vec2(0, 1)));
    }

    [Fact]
    public void Perpendicular_40mm_FromClickedPosition()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.Perpendicular(doc, l, at: new Vec2(30, 2), existingPointId: null, 40, sideHint: new Vec2(30, -50));
        stack.Execute(c);
        Assert.Equal(2, c.CreatedPointIds.Count);
        Assert.True(NewPoint(c, 0).NearlyEquals(new Vec2(30, 0)));
        Assert.True(NewPoint(c, 1).NearlyEquals(new Vec2(30, -40)));
    }

    [Fact]
    public void Perpendicular_FromExistingPoint_ReusesIt()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.Perpendicular(doc, l, at: new Vec2(0, 0), existingPointId: l.StartPointId, 40, sideHint: new Vec2(0, 10));
        stack.Execute(c);
        Assert.Single(c.CreatedPointIds);
        Assert.True(NewPoint(c).NearlyEquals(new Vec2(0, 40)));
        Assert.Equal(l.StartPointId, doc.FindLine(c.CreatedLineIds[0])!.StartPointId);
    }

    [Fact]
    public void Curve_MixesExistingAndNewPoints()
    {
        var first = Straight(new(0, 0), new(10, 0)).StartPointId;
        var c = Construct.Curve([(first, Vec2.Zero), (null, new Vec2(50, 30)), (null, new Vec2(100, 0))]);
        stack.Execute(c);
        Assert.Equal(2, c.CreatedPointIds.Count);
        Assert.Equal(first, doc.FindLine(c.CreatedLineIds[0])!.StartPointId);
    }

    [Fact]
    public void Curve_TwoClicks_BecomesStraight()
    {
        var c = Construct.Curve([(null, Vec2.Zero), (null, new Vec2(50, 0))]);
        stack.Execute(c);
        Assert.Equal(LineKind.Straight, doc.FindLine(c.CreatedLineIds[0])!.Kind);
    }

    [Fact]
    public void Rectangle_FromExistingCorner_ReusesIt()
    {
        var p = new AddPointCommand(new Vec2(10, 10));
        stack.Execute(p);
        var c = Construct.Rectangle(new Vec2(10, 10), 50, 60, cornerPointId: p.CreatedId);
        stack.Execute(c);
        Assert.Equal(3, c.CreatedPointIds.Count);
        Assert.Equal(4, doc.Points.Count);
        Assert.Contains(doc.Lines, l => l.Uses(p.CreatedId));
    }

    [Fact]
    public void Line_BetweenExistingPoints_CreatesNoPoints()
    {
        var a = Straight(new(0, 0), new(10, 0));
        var c = Construct.Line((a.StartPointId, Vec2.Zero), (null, new Vec2(0, 50)));
        stack.Execute(c);
        Assert.Single(c.CreatedPointIds);
        Assert.Equal(a.StartPointId, doc.FindLine(c.CreatedLineIds[0])!.StartPointId);
    }

    [Fact]
    public void Line_SamePlace_Throws() =>
        Assert.Throws<ArgumentException>(() => stack.Execute(Construct.Line((null, new Vec2(5, 5)), (null, new Vec2(5, 5)))));

    [Fact]
    public void Measure_3_4_5()
    {
        var m = Construct.Measure(new Vec2(0, 0), new Vec2(30, -40));
        Assert.Equal(50, m.Distance, 12);
        Assert.Equal(30, m.Dx, 12);
        Assert.Equal(-40, m.Dy, 12);
    }

    [Fact]
    public void Paralelas_varias_copias_a_distancia_creciente()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.Parallels(doc, l, 10, new Vec2(50, 5), 3);
        stack.Execute(c);
        Assert.Equal(3, c.CreatedLineIds.Count);
        var ys = c.CreatedLineIds.Select(id => doc.LineVertices(doc.FindLine(id)!)[0].Y).ToArray();
        Assert.Equal([10.0, 20.0, 30.0], ys.Select(y => Math.Round(y, 6)));
    }

    [Fact]
    public void Paralelas_cero_copias_da_error()
    {
        var l = Straight(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => Construct.Parallels(doc, l, 10, new Vec2(50, 5), 0));
    }

    [Fact]
    public void Puntos_en_linea_sin_distancia_reparten_en_partes_iguales()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.PointsOnLine(doc, l, fromStart: true, distanceMm: null, count: 3);
        Assert.Equal([25.0, 50.0, 75.0], c.NewPoints.Select(p => Math.Round(p.X, 6)));
    }

    [Fact]
    public void Puntos_en_linea_con_distancia_van_cada_tantos_cm_desde_el_extremo()
    {
        var l = Straight(new(0, 0), new(100, 0));
        var c = Construct.PointsOnLine(doc, l, fromStart: false, distanceMm: 20, count: 2);
        Assert.Equal([80.0, 60.0], c.NewPoints.Select(p => Math.Round(p.X, 6)));
    }

    [Fact]
    public void Puntos_en_linea_que_se_salen_dan_error()
    {
        var l = Straight(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => Construct.PointsOnLine(doc, l, true, 40, 3));
    }

    [Fact]
    public void Linea_con_angulo_y_longitud()
    {
        var end = Construct.EndAtAngle(new Vec2(10, 10), 90, 50);
        Assert.True(end.NearlyEquals(new Vec2(10, 60)));
    }
}
