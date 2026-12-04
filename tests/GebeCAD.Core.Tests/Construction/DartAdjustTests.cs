using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: ajustar boca y largo de una pinza, y su lado de planchado.</summary>
public class DartAdjustTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;

    public DartAdjustTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 200, 100);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = create.CreatedId;
        var top = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y - 100) < 1e-9)).Id;
        stack.Execute(Darts.Create(doc, piece, top, new Vec2(100, 100), new Vec2(100, 20), 20, null, 0, DartPress.TowardA, false));
    }

    private DartShape Shape => DartGeometry.Shape(doc, doc.PieceOf(piece), doc.PieceOf(piece).Darts[0]);

    [Fact]
    public void Cambiar_la_boca_conserva_el_largo_y_el_centro()
    {
        stack.Execute(Darts.Adjust(doc, piece, 0, 30, null));
        Assert.Equal(30, Shape.MouthMm, 9);
        Assert.Equal(80, Shape.LengthMm, 9);
        Assert.True(Shape.MouthCenter.NearlyEquals(new Vec2(100, 100)));
        Assert.Null(DartGeometry.Problem(doc, doc.PieceOf(piece), doc.PieceOf(piece).Darts[0]));
    }

    [Fact]
    public void Cambiar_el_largo_conserva_la_boca()
    {
        stack.Execute(Darts.Adjust(doc, piece, 0, null, 60));
        Assert.Equal(60, Shape.LengthMm, 9);
        Assert.Equal(20, Shape.MouthMm, 9);
        Assert.True(Shape.Apex.NearlyEquals(new Vec2(100, 40)));
        stack.Undo();
        Assert.Equal(80, Shape.LengthMm, 9);
    }

    [Fact]
    public void Cambiar_el_planchado()
    {
        stack.Execute(new SetDartPressCommand(piece, 0, DartPress.TowardB));
        Assert.Equal(DartPress.TowardB, doc.PieceOf(piece).Darts[0].Press);
        stack.Undo();
        Assert.Equal(DartPress.TowardA, doc.PieceOf(piece).Darts[0].Press);
    }

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(null, 5.0)]
    [InlineData(null, null)]
    public void Valores_no_validos(double? mouth, double? length)
    {
        Assert.Throws<ArgumentException>(() => stack.Execute(Darts.Adjust(doc, piece, 0, mouth, length)));
        Assert.Equal(20, Shape.MouthMm, 9);
    }
}
