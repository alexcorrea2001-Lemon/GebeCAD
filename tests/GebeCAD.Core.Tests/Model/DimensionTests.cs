using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.17 #19 y #13: cotas que se quedan dibujadas, enlazadas a sus puntos, y se borran.</summary>
public class DimensionTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int a;
    private readonly int b;

    public DimensionTests()
    {
        stack = new UndoStack(doc);
        var pa = new AddPointCommand(new Vec2(0, 0));
        stack.Execute(pa);
        var pb = new AddPointCommand(new Vec2(120, 0));
        stack.Execute(pb);
        (a, b) = (pa.CreatedId, pb.CreatedId);
    }

    private Dimension Linked() => new(new DimensionEnd(a, new Vec2(0, 0)), new DimensionEnd(b, new Vec2(120, 0)));

    [Fact]
    public void Se_queda_y_se_deshace()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        var d = Assert.Single(doc.Dimensions);
        Assert.Equal(120, doc.DimensionLength(d), 9);
        stack.Undo();
        Assert.Empty(doc.Dimensions);
        stack.Redo();
        Assert.Single(doc.Dimensions);
    }

    [Fact]
    public void Sigue_a_sus_puntos_al_moverlos()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        stack.Execute(new MovePointCommand(b, new Vec2(0, 50)));
        Assert.Equal(130, doc.DimensionLength(doc.Dimensions[0]), 9);
    }

    [Fact]
    public void Un_extremo_suelto_no_se_mueve()
    {
        stack.Execute(new AddDimensionCommand(new Dimension(new DimensionEnd(a, new Vec2(0, 0)), new DimensionEnd(null, new Vec2(0, 80)))));
        stack.Execute(new MovePointCommand(a, new Vec2(60, 0)));
        Assert.Equal(100, doc.DimensionLength(doc.Dimensions[0]), 9);
    }

    [Fact]
    public void Si_se_borra_un_punto_la_cota_queda_rota()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        stack.Execute(Deletion.Of(doc, [], [b]));
        Assert.True(doc.DimensionEnds(doc.Dimensions[0]).Broken);
        stack.Undo();
        Assert.False(doc.DimensionEnds(doc.Dimensions[0]).Broken);
    }

    [Fact]
    public void En_cada_talla_mide_lo_de_esa_talla()
    {
        var steps = Enumerable.Repeat(new Vec2(10, 0), doc.Sizes.StepCount).ToArray();
        stack.Execute(new SetGradeCommand(b, steps));
        stack.Execute(new AddDimensionCommand(Linked()));
        var d = doc.Dimensions[0];
        Assert.True(doc.DimensionGraded(d));
        Assert.Equal(120, doc.DimensionLength(d), 9);
        Assert.Equal(130, doc.DimensionLength(d, doc.Sizes.BaseIndex + 1), 9);
    }

    [Fact]
    public void Se_borra_una_o_todas()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        stack.Execute(new AddDimensionCommand(new Dimension(new DimensionEnd(null, new Vec2(0, 100)), new DimensionEnd(null, new Vec2(50, 100)))));
        stack.Execute(new RemoveDimensionCommand(0));
        Assert.Equal(50, doc.DimensionLength(Assert.Single(doc.Dimensions)), 9);
        stack.Undo();
        stack.Execute(new ClearDimensionsCommand());
        Assert.Empty(doc.Dimensions);
        stack.Undo();
        Assert.Equal(2, doc.Dimensions.Count);
    }

    [Fact]
    public void Sin_cotas_borrar_todas_avisa()
    {
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new ClearDimensionsCommand()));
        Assert.Contains("No hay cotas", e.Message);
    }

    [Fact]
    public void Una_cota_sin_largo_no_vale()
    {
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new AddDimensionCommand(
            new Dimension(new DimensionEnd(null, new Vec2(5, 5)), new DimensionEnd(null, new Vec2(5, 5))))));
        Assert.Contains("dos sitios distintos", e.Message);
    }

    [Fact]
    public void Se_encuentra_haciendo_clic_cerca()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        Assert.Equal(0, doc.DimensionAt(new Vec2(60, 2), 3));
        Assert.Null(doc.DimensionAt(new Vec2(60, 10), 3));
    }

    [Fact]
    public void Se_guarda_en_el_archivo()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        stack.Execute(new AddDimensionCommand(new Dimension(new DimensionEnd(a, new Vec2(0, 0)), new DimensionEnd(null, new Vec2(0, 80)))));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.Dimensions, back.Dimensions);
        Assert.Equal(120, back.DimensionLength(back.Dimensions[0]), 9);
    }

    [Fact]
    public void Se_borran_las_elegidas_y_se_eligen_con_un_rectangulo()
    {
        stack.Execute(new AddDimensionCommand(Linked()));
        stack.Execute(new AddDimensionCommand(new Dimension(new DimensionEnd(null, new Vec2(0, 100)), new DimensionEnd(null, new Vec2(50, 100)))));
        stack.Execute(new AddDimensionCommand(new Dimension(new DimensionEnd(null, new Vec2(0, 200)), new DimensionEnd(null, new Vec2(50, 200)))));
        Assert.Equal([1, 2], doc.DimensionsInside(new Vec2(-10, 90), new Vec2(60, 210)));
        stack.Execute(new RemoveDimensionsCommand([0, 2]));
        Assert.Equal(100, doc.DimensionEnds(Assert.Single(doc.Dimensions)).Start.Y, 9);
        stack.Undo();
        Assert.Equal(3, doc.Dimensions.Count);
        Assert.Throws<ArgumentException>(() => stack.Execute(new RemoveDimensionsCommand([])));
    }
}
