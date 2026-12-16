using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.20 «Crear pinza» (salida de pinza): dos piquetes en el borde y un taladro en el ápice hacen la pinza; las patas
/// se igualan al lado largo o al corto.
/// </summary>
public class DartFromMarksTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;
    private readonly int top;

    public DartFromMarksTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 300, 400);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = create.CreatedId;
        top = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y - 400) < 1e-9)).Id;
    }

    /// <summary>Piquetes en el borde de arriba en x = a y x = b, y taladro en el ápice.</summary>
    private void Marks(double a, double b, Vec2 apex)
    {
        var line = doc.FindLine(top)!;
        var start = doc.FindPoint(line.StartPointId)!.Position;
        double Along(double x) => Math.Abs(x - start.X);
        stack.Execute(new AddNotchCommand(piece, top, Along(a)));
        stack.Execute(new AddNotchCommand(piece, top, Along(b)));
        stack.Execute(new AddDrillCommand(piece, apex, 3));
    }

    private (double A, double B) Legs()
    {
        var p = doc.PieceOf(piece);
        var s = DartGeometry.Shape(doc, p, Assert.Single(p.Darts));
        return (s.Apex.DistanceTo(s.MouthA), s.Apex.DistanceTo(s.MouthB));
    }

    [Fact]
    public void Piquetes_y_taladro_hacen_la_pinza_y_se_gastan()
    {
        Marks(120, 180, new Vec2(150, 300));
        stack.Execute(Darts.FromMarks(doc, piece, new Vec2(151, 301), DartEqualize.None, DartPress.TowardA));
        var p = doc.PieceOf(piece);
        var dart = Assert.Single(p.Darts);
        Assert.Null(DartGeometry.Problem(doc, p, dart));
        var s = DartGeometry.Shape(doc, p, dart);
        Assert.True(s.Apex.NearlyEquals(new Vec2(150, 300), 1e-6));
        Assert.Equal(60, s.MouthMm, 6);
        // Las marcas de partida se han usado: quedan las de la pinza (2 piquetes en la boca y 1 taladro junto al ápice).
        Assert.Equal(2, p.Notches.Count);
        var drill = Assert.Single(p.Drills);
        Assert.True(drill.Position.DistanceTo(s.Apex) < 20);
        stack.Undo();
        Assert.Empty(doc.PieceOf(piece).Darts);
        Assert.Single(doc.PieceOf(piece).Drills);
    }

    [Theory]
    [InlineData(DartEqualize.Longer)]
    [InlineData(DartEqualize.Shorter)]
    public void Igualar_las_patas(DartEqualize mode)
    {
        Marks(120, 180, new Vec2(140, 300)); // patas de 101,98 y 107,70 mm
        stack.Execute(Darts.FromMarks(doc, piece, new Vec2(140, 300), mode, DartPress.TowardA));
        var (a, b) = Legs();
        var expected = mode == DartEqualize.Longer ? Math.Sqrt(40 * 40 + 100 * 100) : Math.Sqrt(20 * 20 + 100 * 100);
        Assert.Equal(expected, a, 6);
        Assert.Equal(expected, b, 6);
        Assert.Null(DartGeometry.Problem(doc, doc.PieceOf(piece), doc.PieceOf(piece).Darts[0]));
    }

    [Fact]
    public void Igualar_una_pinza_que_ya_existe()
    {
        Marks(120, 180, new Vec2(140, 300));
        stack.Execute(Darts.FromMarks(doc, piece, new Vec2(140, 300), DartEqualize.None, DartPress.TowardA));
        stack.Execute(Darts.Equalize(doc, piece, 0, DartEqualize.Shorter));
        var (a, b) = Legs();
        Assert.Equal(a, b, 6);
    }

    [Fact]
    public void Sin_taladro_o_sin_piquetes_lo_explica()
    {
        Assert.Contains("taladro", Assert.Throws<ArgumentException>(() => Darts.FromMarks(doc, piece, new Vec2(150, 300), DartEqualize.None, DartPress.TowardA)).Message);
        stack.Execute(new AddDrillCommand(piece, new Vec2(150, 300), 3));
        Assert.Contains("piquetes", Assert.Throws<ArgumentException>(() => Darts.FromMarks(doc, piece, new Vec2(150, 300), DartEqualize.None, DartPress.TowardA)).Message);
    }
}
