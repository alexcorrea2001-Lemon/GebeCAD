using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.30: suavizar, aplanar, desplazamiento desigual y empalme.</summary>
public class LineShapeTests : LinesFixture
{
    [Fact]
    public void Suavizar_quita_picos_y_no_mueve_los_extremos()
    {
        var id = Line([new(0, 0), new(20, 8), new(40, -8), new(60, 8), new(80, -8), new(100, 0)], 2, 3);
        double Rough() => Doc.LineVertices(Doc.LineOf(id)).Sum(v => Math.Abs(v.Y));
        var before = Rough();
        Stack.Execute(LineEdits.Smooth(Doc, id, null, null));
        Assert.True(Rough() < before * 0.7, $"{before} → {Rough()}");
        Near(new(0, 0), Start(id));
        Near(new(100, 0), End(id));
        Assert.Empty(Doc.LineOf(id).Corners);
        Assert.Equal(6, Doc.LineOf(id).PointIds.Count);
        Stack.Undo();
        Assert.Equal(before, Rough(), 9);
    }

    [Fact]
    public void Suavizar_solo_un_tramo()
    {
        var id = Line([new(0, 0), new(20, 8), new(40, -8), new(60, 8), new(80, -8), new(100, 0)]);
        var half = Doc.LineLength(Doc.LineOf(id)) / 2;
        Stack.Execute(LineEdits.Smooth(Doc, id, 0, half));
        var v = Doc.LineVertices(Doc.LineOf(id));
        Assert.True(Math.Abs(v[1].Y) < 7);
        Near(new(60, 8), v[3]);
        Near(new(80, -8), v[4]);
    }

    [Fact]
    public void Suavizar_una_recta_no_tiene_sentido()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Assert.Throws<ArgumentException>(() => Stack.Execute(LineEdits.Smooth(Doc, id, null, null)));
    }

    [Fact]
    public void Aplanar_la_linea_entera_la_deja_recta()
    {
        var id = Line([new(0, 0), new(50, 30), new(100, 0)]);
        Stack.Execute(LineEdits.Flatten(Doc, id, null, null, deleteNotches: false));
        Assert.Equal(2, Doc.LineOf(id).PointIds.Count);
        Assert.Equal(100, Length(id), 6);
        Assert.Equal(2, Doc.Points.Count);
    }

    [Fact]
    public void Aplanar_un_tramo_conserva_el_resto()
    {
        var id = Line([new(0, 0), new(50, 0), new(100, 40), new(150, 0), new(200, 0)], 1, 2, 3);
        Stack.Execute(LineEdits.Flatten(Doc, id, 50, 50 + 2 * new Vec2(50, 40).Length, false));
        var poly = Doc.LinePolyline(Doc.LineOf(id));
        Assert.Equal(200, Polyline.Length(poly), 3);
        Assert.All(poly, p => Assert.True(Math.Abs(p.Y) < 0.01));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void Aplanar_y_los_piquetes(bool delete, int left)
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.InsertPoint(Doc, lines[0], 80));
        var middle = Doc.LineOf(lines[0]).PointIds[1];
        Stack.Execute(new MovePointCommand(middle, new Vec2(0, -20)));
        Stack.Execute(new AddNotchCommand(piece, lines[0], Length(lines[0]) / 2));
        Stack.Execute(LineEdits.Flatten(Doc, lines[0], null, null, delete));
        var notches = Doc.PieceOf(piece).Notches;
        Assert.Equal(left, notches.Count);
        if (left == 1) Assert.Equal(80, notches[0].AlongMm, 1);
        Assert.Equal(16000, Area(piece), 1);
    }

    [Fact]
    public void Desplazar_desigual_reparte_entre_los_puntos_elegidos()
    {
        var id = Line([new(0, 0), new(50, 0), new(100, 0)], 1);
        var p = Doc.LineOf(id).PointIds;
        Stack.Execute(LineEdits.OffsetUneven(Doc, id, [(p[0], 10), (p[2], 20)], replace: false, extend: false));
        var made = Doc.Lines[^1].Id;
        Assert.NotEqual(id, made);
        Near(new(0, 10), Start(made));
        Near(new(50, 15), Doc.LineVertices(Doc.LineOf(made))[1]);
        Near(new(100, 20), End(made));
        Near(new(0, 0), Start(id));
    }

    [Fact]
    public void Desplazar_desigual_en_una_pieza_positivo_es_hacia_fuera()
    {
        var (piece, lines) = Box();
        var p = Doc.LineOf(lines[0]).PointIds;
        Stack.Execute(LineEdits.OffsetUneven(Doc, lines[0], [(p[0], 10), (p[1], 10)], false, false));
        Assert.Equal(-10, Start(Doc.Lines[^1].Id).Y, 6);
        Stack.Undo();
        Stack.Execute(LineEdits.OffsetUneven(Doc, lines[0], [(p[0], -10), (p[1], -20)], replace: true, extend: false));
        Assert.Equal(16000 - 160 * 15, Area(piece), 1);
        Assert.Equal(4, Doc.Lines.Count);
    }

    [Fact]
    public void Desplazar_desigual_necesita_dos_puntos()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Assert.Throws<ArgumentException>(() => LineEdits.OffsetUneven(Doc, id, [(Doc.LineOf(id).StartPointId, 5)], false, false));
    }

    [Fact]
    public void Empalme_copia_el_final_y_lo_abre_por_el_otro_extremo()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineEdits.Blend(Doc, id, 40, 10, new Vec2(100, 30)));
        var made = Doc.Lines[^1].Id;
        Assert.NotEqual(id, made);
        Near(new(40, 0), Start(made));
        Assert.Equal(60, Length(made), 3);
        Assert.Equal(10, End(made).DistanceTo(new Vec2(100, 0)), 3);
        Assert.True(End(made).Y > 0);
        Near(new(100, 0), End(id));
    }

    [Fact]
    public void Empalme_cerca_del_inicio_abre_el_inicio()
    {
        var id = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineEdits.Blend(Doc, id, 30, 5, new Vec2(0, -20)));
        var made = Doc.Lines[^1].Id;
        Near(new(30, 0), End(made));
        Assert.True(Start(made).Y < 0);
        Assert.Equal(30, Length(made), 3);
    }
}
