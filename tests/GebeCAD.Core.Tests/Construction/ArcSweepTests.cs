using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.26 nota 10: el arco por centro va hacia donde mueves el ratón (horario o antihorario), no siempre antihorario.</summary>
public class ArcSweepTests
{
    [Fact]
    public void Sigue_al_raton_antihorario()
    {
        var s = new ArcSweep(0);
        s.Follow(45);
        s.Follow(90);
        Assert.Equal(90, s.Sweep, 6);
        s.Follow(180);
        s.Follow(-90); // 270
        Assert.Equal(270, s.Sweep, 6);
    }

    [Fact]
    public void Sigue_al_raton_horario()
    {
        var s = new ArcSweep(10);
        s.Follow(-20);
        Assert.Equal(-30, s.Sweep, 6);
        s.Follow(-100);
        Assert.Equal(-110, s.Sweep, 6);
    }

    [Fact]
    public void Pasar_por_180_no_salta()
    {
        var s = new ArcSweep(170);
        s.Follow(179);
        s.Follow(-171); // 189
        Assert.Equal(19, s.Sweep, 6);
    }

    [Fact]
    public void Nunca_pasa_de_una_vuelta()
    {
        var s = new ArcSweep(0);
        foreach (var a in new double[] { 90, 180, 270, 359, 90, 180 }) s.Follow(a);
        Assert.InRange(s.Sweep, -360, 360);
    }

    [Theory]
    [InlineData(7, 15, 0)]
    [InlineData(8, 15, 15)]
    [InlineData(-52, 15, -45)]
    [InlineData(100, 0, 100)]
    public void Angulos_de_15_en_15_con_Mayus(double angle, double step, double snapped) =>
        Assert.Equal(snapped, ArcSweep.Snap(angle, step), 6);

    [Fact]
    public void Arco_horario_por_centro()
    {
        // De 90° a 0° en sentido horario: el punto medio cae a 45° (antihorario caería a 225°).
        var doc = new GebeCAD.Core.Model.PatternDocument();
        new GebeCAD.Core.Commands.UndoStack(doc).Execute(Construct.ArcSweepFrom(Vec2.Zero, 100, 90, -90));
        var poly = doc.Lines.SelectMany(l => doc.LinePolyline(l)).Distinct().OrderByDescending(p => Math.Atan2(p.Y, p.X)).ToArray();
        var mid = Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point;
        Assert.Equal(45, Math.Atan2(mid.Y, mid.X) * 180 / Math.PI, 1);
        Assert.Equal(Math.PI * 100 / 2, Polyline.Length(poly), 0);
    }
}
