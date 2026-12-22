using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.29: mover un punto por la línea, en horizontal, en vertical, suave y sin arrastrar la otra línea.</summary>
public class PointMovesTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int[] p;
    private readonly int flat;  // (0,0) → (100,0)
    private readonly int curve; // (100,0) → (130,40) → (140,90) → (140,150)

    public PointMovesTests()
    {
        stack = new UndoStack(doc);
        var add = new AddGeometryCommand(
            [new(0, 0), new(100, 0), new(130, 40), new(140, 90), new(140, 150)],
            [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]), (LineKind.Curve, [VertexRef.New(1), VertexRef.New(2), VertexRef.New(3), VertexRef.New(4)])], "x");
        stack.Execute(add);
        p = [.. add.CreatedPointIds];
        (flat, curve) = (add.CreatedLineIds[0], add.CreatedLineIds[1]);
    }

    private Vec2 At(int i) => doc.PointOf(p[i]).Position;

    [Fact]
    public void Horizontal_y_vertical()
    {
        Assert.Equal(new Vec2(30, 5), PointMoves.Constrain(MoveDirection.Horizontal, new Vec2(0, 5), new Vec2(30, 40)));
        Assert.Equal(new Vec2(0, 40), PointMoves.Constrain(MoveDirection.Vertical, new Vec2(0, 5), new Vec2(30, 40)));
        Assert.Equal(new Vec2(30, 40), PointMoves.Constrain(MoveDirection.Free, new Vec2(0, 5), new Vec2(30, 40)));
    }

    [Fact]
    public void Por_la_linea_elige_la_mas_cercana_al_raton()
    {
        Assert.Equal(flat, PointMoves.SlideTarget(doc, p[1], new Vec2(60, 5))!.Value.LineId);
        Assert.Equal(curve, PointMoves.SlideTarget(doc, p[1], new Vec2(128, 45))!.Value.LineId);
    }

    [Fact]
    public void Por_la_linea_un_extremo_la_acorta_y_arrastra_a_la_otra()
    {
        var target = PointMoves.SlideTarget(doc, p[1], new Vec2(60, 5))!.Value;
        Assert.Equal(60, target.Along, 6);
        stack.Execute(PointMoves.Slide(doc, p[1], target.LineId, target.Along));
        Assert.True(At(1).NearlyEquals(new Vec2(60, 0), 1e-6));
        Assert.Equal(p[1], doc.LineOf(curve).StartPointId);
    }

    [Fact]
    public void Por_la_linea_un_extremo_tambien_la_alarga()
    {
        stack.Execute(PointMoves.Slide(doc, p[0], flat, -20));
        Assert.True(At(0).NearlyEquals(new Vec2(-20, 0), 1e-6));
        Assert.Equal(120, doc.LineLength(doc.LineOf(flat)), 6);
    }

    [Fact]
    public void Por_la_linea_un_punto_intermedio_se_queda_en_la_curva_y_entre_sus_vecinos()
    {
        var shape = doc.LinePolyline(doc.LineOf(curve));
        var target = PointMoves.SlideTarget(doc, p[2], new Vec2(140, 145))!.Value;
        stack.Execute(PointMoves.Slide(doc, p[2], target.LineId, target.Along));
        Assert.True(Polyline.Closest(shape, At(2)).Distance < 0.01);
        Assert.True(Polyline.Closest(shape, At(2)).Along < Polyline.Closest(shape, At(3)).Along);
    }

    [Fact]
    public void Suave_los_de_al_lado_acompañan_y_los_extremos_no()
    {
        var (before3, before4) = (At(3), At(4));
        stack.Execute(PointMoves.Smooth(doc, p[2], new Vec2(10, 0), null, null));
        Assert.True(At(2).NearlyEquals(new Vec2(140, 40), 1e-6));
        Assert.InRange(At(3).X - before3.X, 0.5, 9.5);
        Assert.Equal(before4, At(4));
        Assert.True(At(1).NearlyEquals(new Vec2(100, 0), 1e-6));
        stack.Undo();
        Assert.Equal(before3, At(3));
    }

    [Fact]
    public void Suave_en_un_extremo_estira_toda_la_curva_y_conserva_la_forma()
    {
        stack.Execute(PointMoves.Smooth(doc, p[4], new Vec2(20, 0), null, null));
        Assert.InRange(At(3).X, 140.5, 159.5);
        Assert.InRange(At(2).X, 130.5, At(3).X);
        Assert.True(At(1).NearlyEquals(new Vec2(100, 0), 1e-6));
    }

    [Fact]
    public void Suave_solo_en_el_tramo_elegido()
    {
        var length = doc.LineLength(doc.LineOf(curve));
        var alongOf3 = Polyline.Closest(doc.LinePolyline(doc.LineOf(curve)), At(3)).Along;
        var before = At(3);
        stack.Execute(PointMoves.Smooth(doc, p[2], new Vec2(10, 0), null, length - alongOf3 + 1));
        Assert.Equal(before, At(3));
    }

    [Fact]
    public void Separar_el_extremo_deja_la_otra_linea_donde_estaba()
    {
        stack.Execute(PointMoves.Detach(doc, p[1], flat, new Vec2(0, -30)));
        Assert.True(At(1).NearlyEquals(new Vec2(100, 0), 1e-6));
        Assert.Equal(p[1], doc.LineOf(curve).StartPointId);
        Assert.True(doc.PointOf(doc.LineOf(flat).EndPointId).Position.NearlyEquals(new Vec2(100, -30), 1e-6));
    }

    [Fact]
    public void En_el_contorno_de_una_pieza_no_se_separa()
    {
        var close = Construct.Line((p[4], new Vec2(140, 150)), (p[0], new Vec2(0, 0)));
        stack.Execute(close);
        stack.Execute(new CreatePieceCommand([flat, curve, close.CreatedLineIds[0]]));
        Assert.Throws<ArgumentException>(() => stack.Execute(PointMoves.Detach(doc, p[1], flat, new Vec2(0, -30))));
    }
}
