using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Geometry;

public class LineGeometryTests
{
    [Fact]
    public void Una_linea_con_esquina_es_dos_rectas()
    {
        var s = LineGeometry.Sample([new(0, 0), new(10, 0), new(10, 10)], new HashSet<int> { 1 });
        Assert.Equal(3, s.Count);
        Assert.True(s[1].NearlyEquals(new(10, 0)));
    }

    [Fact]
    public void Una_curva_sin_esquinas_es_igual_que_antes()
    {
        Vec2[] v = [new(0, 0), new(50, 30), new(100, 0), new(150, 40)];
        var a = LineGeometry.Sample(v, new HashSet<int>());
        var b = CatmullRom.Sample(v);
        Assert.Equal(b.Count, a.Count);
        for (var i = 0; i < a.Count; i++) Assert.True(a[i].NearlyEquals(b[i]));
    }

    [Fact]
    public void Esquina_en_medio_de_curva_parte_en_dos_curvas()
    {
        Vec2[] v = [new(0, 0), new(20, 15), new(40, 0), new(60, 15), new(80, 0)];
        var s = LineGeometry.Sample(v, new HashSet<int> { 2 });
        var left = CatmullRom.Sample(v[..3]);
        var right = CatmullRom.Sample(v[2..]);
        Assert.Equal(left.Count + right.Count - 1, s.Count);
        Assert.True(s[left.Count - 1].NearlyEquals(v[2]));
        for (var i = 0; i < left.Count; i++) Assert.True(s[i].NearlyEquals(left[i]));
    }

    [Fact]
    public void Dos_puntos_es_recta()
    {
        var s = LineGeometry.Sample([new(0, 0), new(10, 0)], new HashSet<int>());
        Assert.Equal(2, s.Count);
    }

    [Fact]
    public void VertexAlongs_de_recta_en_L() =>
        Assert.Equal([0.0, 10.0, 20.0], LineGeometry.VertexAlongs([new(0, 0), new(10, 0), new(10, 10)], new HashSet<int> { 1 }));

    [Fact]
    public void VertexAlongs_de_curva_acaba_en_el_largo()
    {
        Vec2[] v = [new(0, 0), new(50, 30), new(100, 0)];
        var a = LineGeometry.VertexAlongs(v, new HashSet<int>());
        Assert.Equal(0, a[0]);
        Assert.Equal(Polyline.Length(CatmullRom.Sample(v)), a[2], 6);
        Assert.InRange(a[1], 40, a[2] - 40);
    }

    [Fact]
    public void Offset_de_esquina_es_inglete()
    {
        var o = LineGeometry.OffsetVertices([new(0, 0), new(10, 0), new(10, 10)], new HashSet<int> { 1 }, 1);
        Assert.True(o[0].NearlyEquals(new(0, 1)));
        Assert.True(o[1].NearlyEquals(new(9, 1)));
        Assert.True(o[2].NearlyEquals(new(9, 10)));
    }

    [Fact]
    public void Offset_de_recta_simple()
    {
        var o = LineGeometry.OffsetVertices([new(0, 0), new(10, 0)], new HashSet<int>(), -2);
        Assert.True(o[0].NearlyEquals(new(0, -2)));
        Assert.True(o[1].NearlyEquals(new(10, -2)));
    }
}
