using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.46: un taladro puede moverse en las otras tallas (como los puntos), y su regla gira y se refleja con la pieza.</summary>
public class DrillGradeTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42"], 1));
    private readonly UndoStack stack;
    private readonly int piece;

    public DrillGradeTests()
    {
        stack = new UndoStack(doc);
        var made = PieceEdits.CreateTrace(doc, Rect(), [], null, 10, "P");
        stack.Execute(made);
        piece = doc.Pieces[0].Id;
        stack.Execute(new AddDrillCommand(piece, new Vec2(50, 20), 3));
    }

    private IReadOnlyList<int> Rect()
    {
        var g = new AddGeometryCommand([new(0, 0), new(200, 0), new(200, 100), new(0, 100)],
            [.. Enumerable.Range(0, 4).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 4)]))], "C");
        stack.Execute(g);
        return g.CreatedLineIds;
    }

    private Drill At(int size) => doc.ForSize(size).PieceOf(piece).Drills[0];

    [Fact]
    public void Sin_regla_se_queda_donde_esta() => Assert.Equal(new Vec2(50, 20), At(2).Position);

    [Fact]
    public void Con_regla_se_mueve_en_cada_talla_y_se_deshace()
    {
        stack.Execute(new GradeDrillCommand(piece, 0, [new Vec2(2, 1), new Vec2(4, 0)]));
        Assert.Equal(new Vec2(48, 19), At(0).Position);
        Assert.Equal(new Vec2(50, 20), At(1).Position);
        Assert.Equal(new Vec2(54, 20), At(2).Position);
        stack.Undo();
        Assert.Equal(new Vec2(50, 20), At(2).Position);
    }

    [Fact]
    public void La_regla_tiene_un_salto_por_talla() =>
        Assert.Throws<ArgumentException>(() => new GradeDrillCommand(piece, 0, [new Vec2(2, 1)]).Do(doc));

    [Fact]
    public void Se_guarda_en_el_archivo()
    {
        stack.Execute(new GradeDrillCommand(piece, 0, [new Vec2(2, 1), new Vec2(4, 0)]));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.PieceOf(piece).Drills, back.PieceOf(piece).Drills);
        Assert.Equal(new Vec2(54, 20), back.ForSize(2).PieceOf(piece).Drills[0].Position);
    }

    [Fact]
    public void Al_girar_la_pieza_la_regla_gira_con_ella()
    {
        stack.Execute(new GradeDrillCommand(piece, 0, [new Vec2(2, 0), new Vec2(4, 0)]));
        stack.Execute(PieceMoves.Rotate(doc, piece, 90, new Vec2(0, 0)));
        Assert.True(doc.PieceOf(piece).Drills[0].Grade![1].NearlyEquals(new Vec2(0, 4), 1e-9));
    }

    [Fact]
    public void Al_quitar_una_talla_de_en_medio_o_cambiar_la_base_el_taladro_no_cambia_de_sitio()
    {
        stack.Execute(new GradeDrillCommand(piece, 0, [new Vec2(2, 0), new Vec2(4, 0)]));
        stack.Execute(new SetSizeTableCommand(["38", "40", "42"], 2, keepShapes: true));
        Assert.Equal(new Vec2(54, 20), doc.PieceOf(piece).Drills[0].Position);
        Assert.Equal(new Vec2(48, 20), At(0).Position);
        stack.Execute(new SetSizeTableCommand(["38", "42"], 1, keepShapes: true));
        Assert.Equal(new Vec2(48, 20), At(0).Position);
        stack.Undo();
        stack.Undo();
        Assert.Equal(new Vec2(50, 20), doc.PieceOf(piece).Drills[0].Position);
        Assert.Equal(new Vec2(54, 20), At(2).Position);
    }
}
