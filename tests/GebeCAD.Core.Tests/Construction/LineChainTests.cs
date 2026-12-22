using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.28: línea por tramos, rectos y curvos mezclados.</summary>
public class LineChainTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public LineChainTests() => stack = new UndoStack(doc);

    private static (int?, Vec2, int?) At(double x, double y) => (null, new Vec2(x, y), null);

    [Fact]
    public void Dos_puntos_son_una_recta()
    {
        var chain = new LineChain();
        chain.Add(At(0, 0));
        chain.Add(At(100, 0));
        stack.Execute(chain.Build(false));
        Assert.Equal(100, doc.LineLength(Assert.Single(doc.Lines)), 6);
    }

    [Fact]
    public void Tramos_rectos_y_curvos_comparten_los_puntos()
    {
        var chain = new LineChain();
        chain.Add(At(0, 0));
        chain.Add(At(100, 0));
        chain.Curve = true;
        chain.Add(At(150, 30));
        chain.Add(At(200, 100));
        chain.Curve = false;
        chain.Add(At(200, 200));
        stack.Execute(chain.Build(false));
        Assert.Equal(5, doc.Points.Count);
        Assert.Equal([LineKind.Straight, LineKind.Curve, LineKind.Straight], doc.Lines.Select(l => l.Kind));
        Assert.Equal(3, doc.Lines[1].PointIds.Count);
        Assert.Equal(doc.Lines[0].EndPointId, doc.Lines[1].StartPointId);
        Assert.Equal(doc.Lines[1].EndPointId, doc.Lines[2].StartPointId);
        stack.Undo();
        Assert.Empty(doc.Lines);
        Assert.Empty(doc.Points);
    }

    [Fact]
    public void Cerrar_vuelve_al_primer_punto()
    {
        var chain = new LineChain();
        chain.Add(At(0, 0));
        chain.Add(At(100, 0));
        chain.Add(At(100, 80));
        stack.Execute(chain.Build(true));
        Assert.Equal(3, doc.Points.Count);
        Assert.Equal(3, doc.Lines.Count);
        Assert.Equal(doc.Lines[0].StartPointId, doc.Lines[2].EndPointId);
    }

    [Theory]
    [InlineData(SegmentLock.Horizontal, 150, 10)]
    [InlineData(SegmentLock.Vertical, 100, 90)]
    [InlineData(SegmentLock.Follow, 150, 10)]
    [InlineData(SegmentLock.Perpendicular, 100, 90)]
    public void El_bloqueo_vale_para_un_tramo(SegmentLock hold, double x, double y)
    {
        var chain = new LineChain();
        chain.Add(At(0, 10));
        chain.Add(At(100, 10));
        chain.Lock = hold;
        Assert.True(chain.Constrain(new Vec2(150, 90)).NearlyEquals(new Vec2(x, y)));
        chain.Add(At(150, 90));
        Assert.True(chain.Last!.Value.Position.NearlyEquals(new Vec2(x, y)));
        Assert.Equal(SegmentLock.None, chain.Lock);
    }

    [Fact]
    public void Borrar_el_ultimo_punto()
    {
        var chain = new LineChain();
        chain.Add(At(0, 0));
        chain.Add(At(100, 0));
        chain.Add(At(100, 50));
        chain.RemoveLast();
        Assert.Equal(2, chain.Count);
        stack.Execute(chain.Build(false));
        Assert.Single(doc.Lines);
    }

    [Fact]
    public void El_mismo_sitio_dos_veces_no_cuenta()
    {
        var chain = new LineChain();
        chain.Add(At(5, 5));
        Assert.False(chain.Add(At(5, 5)));
        Assert.Equal(1, chain.Count);
        Assert.Throws<ArgumentException>(() => chain.Build(false));
    }

    [Fact]
    public void Empieza_en_una_linea_y_la_parte()
    {
        var baseLine = Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 0)));
        stack.Execute(baseLine);
        var chain = new LineChain();
        chain.Add((null, new Vec2(40, 0), baseLine.CreatedLineIds[0]));
        chain.Add(At(40, 50));
        chain.Add(At(90, 50));
        stack.Execute(chain.Build(false));
        Assert.Equal(4, doc.Lines.Count);
        Assert.Equal(5, doc.Points.Count);
    }
}
