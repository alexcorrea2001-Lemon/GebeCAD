using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.30: esquina redondeada por radio.</summary>
public class CornerRoundTests : LinesFixture
{
    [Fact]
    public void Redondea_la_esquina_de_una_pieza()
    {
        var (piece, lines) = Box();
        var corner = Doc.LineOf(lines[0]).EndPointId;
        Stack.Execute(LineEdits.RoundCorner(Doc, corner, 20));
        Assert.Equal(140, Length(lines[0]), 3);
        Assert.Equal(80, Length(lines[1]), 3);
        var p = Doc.PieceOf(piece);
        Assert.Equal(5, p.Edges.Count);
        Assert.Equal(16000 - (400 - Math.PI * 100), Area(piece), 0);
        Assert.All(p.SeamMm, s => Assert.Equal(10, s));
        Assert.Null(Doc.FindPoint(corner));
        Stack.Undo();
        Assert.Equal(4, Doc.PieceOf(piece).Edges.Count);
    }

    [Fact]
    public void Los_piquetes_siguen_en_su_sitio()
    {
        var (piece, lines) = Box();
        Stack.Execute(new Core.Commands.AddNotchCommand(piece, lines[1], 50));
        Stack.Execute(LineEdits.RoundCorner(Doc, Doc.LineOf(lines[1]).StartPointId, 20));
        var n = Assert.Single(Doc.PieceOf(piece).Notches);
        Assert.Equal(30, n.AlongMm, 3);
    }

    [Fact]
    public void Redondea_la_esquina_entre_dos_lineas_sueltas_en_angulo()
    {
        var a = Line([new(0, 0), new(100, 0), new(150, 80)], 1);
        Stack.Execute(LineEdits.RoundCorner(Doc, Doc.LineOf(a).PointIds[1], 15));
        Assert.Equal(3, Doc.Lines.Count);
        var arc = Doc.Lines[^1];
        var pts = Doc.LinePolyline(arc);
        // Todos los puntos del arco, a 15 mm de un mismo centro.
        var center = new Vec2(pts[0].X, 15);
        Assert.All(pts, p => Assert.Equal(15, p.DistanceTo(center), 1));
    }

    [Fact]
    public void Un_radio_que_no_cabe_avisa()
    {
        var (_, lines) = Box();
        var corner = Doc.LineOf(lines[0]).EndPointId;
        Assert.Throws<ArgumentException>(() => Stack.Execute(LineEdits.RoundCorner(Doc, corner, 120)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(LineEdits.RoundCorner(Doc, corner, 0)));
        Assert.Equal(4, Doc.Lines.Count);
    }

    [Fact]
    public void Dos_lineas_seguidas_no_tienen_esquina()
    {
        var a = Line([new(0, 0), new(100, 0), new(200, 0)], 1);
        Assert.Throws<ArgumentException>(() => Stack.Execute(LineEdits.RoundCorner(Doc, Doc.LineOf(a).PointIds[1], 5)));
        Assert.Single(Doc.Lines);
    }
}
