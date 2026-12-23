using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.46: casar el contorno de una pieza con el de la misma pieza en otra talla, esquina con esquina.</summary>
public class NestMatchTests
{
    private static readonly Vec2[] Front = [new(0, 0), new(200, 0), new(210, 250), new(150, 300), new(60, 310), new(0, 260)];

    private static Vec2 Grown(Vec2 p) => new(p.X * 1.08 + 3, p.Y * 1.04 - 2);

    private static Vec2[] Turn(IReadOnlyList<Vec2> pts, int start) => [.. pts.Skip(start), .. pts.Take(start)];

    private static Ring R(IReadOnlyList<Vec2> pts, double degrees = 15) => new(pts, NestMatch.CornersOf(pts, degrees));

    [Fact]
    public void Mismos_puntos_en_el_mismo_orden()
    {
        var other = Front.Select(Grown).ToArray();
        Assert.Equal(other, NestMatch.Closed(R(Front), R(other)));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(0, true)]
    [InlineData(3, true)]
    public void Da_igual_por_donde_empieza_y_hacia_donde_va(int start, bool reversed)
    {
        var other = Turn(Front.Select(Grown).ToArray(), start);
        if (reversed) other = [.. other.Reverse()];
        var found = NestMatch.Closed(R(Front), R(other));
        for (var i = 0; i < Front.Length; i++) Assert.True(found[i].NearlyEquals(Grown(Front[i]), 1e-9), $"{i}: {found[i]}");
    }

    [Fact]
    public void Los_puntos_de_en_medio_van_en_proporcion_si_la_otra_tiene_mas()
    {
        // El bajo de la otra talla tiene un punto de más; el de la base, uno en la mitad.
        Vec2[] a = [new(0, 0), new(100, 0), new(200, 0), new(200, 300), new(0, 300)];
        Vec2[] b = [new(0, 0), new(30, 0), new(90, 0), new(220, 0), new(220, 300), new(0, 300)];
        var found = NestMatch.Closed(R(a), R(b));
        Assert.True(found[1].NearlyEquals(new Vec2(110, 0), 1e-9), found[1].ToString());
        Assert.True(found[2].NearlyEquals(new Vec2(220, 0), 1e-9));
        Assert.True(found[4].NearlyEquals(new Vec2(0, 300), 1e-9));
    }

    [Fact]
    public void Una_esquina_que_no_esta_en_la_otra_talla_no_descoloca_las_demas()
    {
        var b = Front.Select(Grown).ToList();
        b.RemoveAt(4);
        var found = NestMatch.Closed(R(Front), R(b));
        foreach (var i in new[] { 0, 1, 2, 3, 5 }) Assert.True(found[i].NearlyEquals(Grown(Front[i]), 1e-9), $"{i}: {found[i]}");
        Assert.True(Polyline.Closest([Grown(Front[3]), Grown(Front[5])], found[4]).Distance < 1e-9);
    }

    [Fact]
    public void Un_piquete_o_esquina_de_mas_en_la_otra_talla_tampoco()
    {
        var b = Front.Select(Grown).ToList();
        b.Insert(2, new Vec2(260, 120)); // un pico nuevo en el costado
        var found = NestMatch.Closed(R(Front), R(b));
        for (var i = 0; i < Front.Length; i++) Assert.True(found[i].NearlyEquals(Grown(Front[i]), 1e-9), $"{i}: {found[i]}");
    }

    [Fact]
    public void Un_circulo_sin_esquinas()
    {
        static Vec2[] Circle(double r, int n) => [.. Enumerable.Range(0, n).Select(i => new Vec2(r * Math.Cos(i * 2 * Math.PI / n), r * Math.Sin(i * 2 * Math.PI / n)))];
        var a = Circle(50, 40);
        var found = NestMatch.Closed(R(a), R(Turn(Circle(60, 60), 17)));
        for (var i = 0; i < a.Length; i++) Assert.True(found[i].NearlyEquals(a[i] * 1.2, 1), $"{i}: {found[i]}");
    }

    [Fact]
    public void Lineas_abiertas_aunque_vayan_al_reves()
    {
        Vec2[] a = [new(0, 0), new(50, 0), new(50, 40)];
        Vec2[] b = [new(60, 50), new(60, 0), new(0, 0)];
        Assert.Equal([new Vec2(0, 0), new Vec2(60, 0), new Vec2(60, 50)], NestMatch.Open(a, b));
        Vec2[] c = [new(0, 0), new(20, 0), new(60, 0), new(60, 50)];
        Assert.True(NestMatch.Open(a, c)[1].NearlyEquals(new Vec2(60, 0), 1e-9));
    }

    // ── Pocos puntos para una curva ──────────────────────────────────────

    [Fact]
    public void Una_curva_de_muchos_puntos_se_queda_en_pocos_y_vale_en_todas_las_tallas()
    {
        var through = new[] { new Vec2(0, 0), new Vec2(40, 60), new Vec2(120, 90), new Vec2(200, 80) };
        var a = CatmullRom.Sample(through);
        var b = CatmullRom.Sample(through.Select(Grown).ToArray());
        var keep = CurveFit.Vertices([a, b], [0, a.Count - 1], 0.2);
        Assert.InRange(keep.Count, 3, 8);
        foreach (var size in new[] { a, b })
        {
            var curve = CatmullRom.Sample([.. keep.Select(i => size[i])]);
            Assert.True(size.Max(p => Polyline.Closest(curve, p).Distance) <= 0.2);
        }
    }

    [Fact]
    public void Una_sisa_se_queda_en_cinco_o_seis_puntos()
    {
        // La sisa y el escote de una blusa, dibujados con 4 y 3 puntos.
        var armhole = CatmullRom.Sample([new(262, 420), new(214, 470), new(200, 560), new(212, 640)]);
        Assert.InRange(CurveFit.Vertices([armhole, [.. armhole.Select(Grown)]], [0, armhole.Count - 1], 0.3).Count, 3, 6);
        var neck = CatmullRom.Sample([new(84, 668), new(66, 612), new(0, 590)]);
        Assert.InRange(CurveFit.Vertices([neck, [.. neck.Select(Grown)]], [0, neck.Count - 1], 0.3).Count, 3, 6);
    }

    [Fact]
    public void Una_recta_se_queda_en_sus_dos_puntas_salvo_que_se_curve_en_otra_talla()
    {
        Vec2[] a = [new(0, 0), new(50, 0), new(100, 0)];
        Assert.Equal([0, 2], CurveFit.Vertices([a], [0, 2], 0.2));
        Vec2[] bent = [new(0, 0), new(50, 4), new(100, 0)];
        Assert.Equal([0, 1, 2], CurveFit.Vertices([a, bent], [0, 2], 0.2));
    }

    [Fact]
    public void Los_puntos_que_hay_que_guardar_no_se_quitan()
    {
        Vec2[] a = [new(0, 0), new(50, 0), new(100, 0)];
        Assert.Equal([0, 1, 2], CurveFit.Vertices([a], [0, 1, 2], 0.2));
    }
}
