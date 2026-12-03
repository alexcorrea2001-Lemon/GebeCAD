using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

public class MixedLineTests
{
    [Fact]
    public void Esquina_en_un_extremo_no_vale()
    {
        Assert.Throws<ArgumentException>(() => new LineEntity(1, [1, 2, 3], LineKind.Curve, [0]));
        Assert.Throws<ArgumentException>(() => new LineEntity(1, [1, 2, 3], LineKind.Curve, [2]));
    }

    [Fact]
    public void Nombre_del_tipo()
    {
        Assert.Equal("Recta", new LineEntity(1, [1, 2], LineKind.Straight).KindLabel);
        Assert.Equal("Curva", new LineEntity(1, [1, 2, 3, 4], LineKind.Curve, [2]).KindLabel);
        Assert.Equal("Línea con esquinas", new LineEntity(1, [1, 2, 3, 4], LineKind.Curve, [1, 2]).KindLabel);
    }

    [Fact]
    public void Las_esquinas_cuentan_para_la_igualdad()
    {
        var a = new LineEntity(1, [1, 2, 3], LineKind.Curve);
        var b = new LineEntity(1, [1, 2, 3], LineKind.Curve, [1]);
        Assert.False(a.Equals(b));
        Assert.True(b.Equals(new LineEntity(1, [1, 2, 3], LineKind.Curve, [1])));
        Assert.True(b.IsCorner(1));
        Assert.True(a.IsCorner(0));
        Assert.False(a.IsCorner(1));
    }

    [Fact]
    public void WithPoints_ajusta_el_tipo()
    {
        var a = new LineEntity(7, [1, 2, 3], LineKind.Curve, [1]);
        var b = a.WithPoints([1, 3], []);
        Assert.Equal(7, b.Id);
        Assert.Equal(LineKind.Straight, b.Kind);
        Assert.Equal(LineKind.Curve, b.WithPoints([1, 2, 3], [1]).Kind);
    }

    [Fact]
    public void AddGeometry_con_esquinas_pasa_por_la_esquina()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        var cmd = AddGeometryCommand.WithCorners(
            [new(0, 0), new(100, 0), new(100, 100)],
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2)], [1])], "L");
        stack.Execute(cmd);
        var line = Assert.Single(doc.Lines);
        Assert.True(line.IsCorner(1));
        var poly = doc.LinePolyline(line);
        Assert.Equal(3, poly.Count);
        Assert.Equal(200, doc.LineLength(line), 9);
    }

    [Fact]
    public void Paralela_de_una_L_conserva_la_esquina()
    {
        var doc = new PatternDocument();
        var stack = new UndoStack(doc);
        stack.Execute(AddGeometryCommand.WithCorners(
            [new(0, 0), new(100, 0), new(100, 100)],
            [(LineKind.Curve, [VertexRef.New(0), VertexRef.New(1), VertexRef.New(2)], [1])], "L"));
        var cmd = Construct.Parallel(doc, doc.Lines[0], 10, new Vec2(50, 50));
        stack.Execute(cmd);
        var copy = doc.Lines[1];
        Assert.True(copy.IsCorner(1));
        Assert.True(doc.LineVertices(copy)[1].NearlyEquals(new(90, 10)));
    }
}
