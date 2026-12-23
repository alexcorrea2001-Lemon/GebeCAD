using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.46: escalar una pieza entera de una vez, en proporción, por centímetros o por tanto por ciento.</summary>
public class QuickGradeTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42", "44"], 1));
    private readonly UndoStack stack;
    private readonly int piece;

    public QuickGradeTests()
    {
        stack = new UndoStack(doc);
        var g = new AddGeometryCommand([new(0, 0), new(200, 0), new(200, 100), new(0, 100), new(100, 120)],
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]), (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]),
            (LineKind.Curve, [VertexRef.New(2), VertexRef.New(4), VertexRef.New(3)]), (LineKind.Straight, [VertexRef.New(3), VertexRef.New(0)]),
        ], "C");
        stack.Execute(g);
        var inner = Construct.Line((null, new Vec2(50, 30)), (null, new Vec2(150, 30)));
        stack.Execute(inner);
        stack.Execute(PieceEdits.CreateTrace(doc, g.CreatedLineIds, inner.CreatedLineIds, null, 10, "P"));
        piece = doc.Pieces[0].Id;
        stack.Execute(new AddDrillCommand(piece, new Vec2(100, 60), 3));
        stack.Execute(new AddNotchCommand(piece, g.CreatedLineIds[0], 50));
    }

    private (Vec2 Min, Vec2 Max) Box(int size)
    {
        var d = doc.ForSize(size);
        var sew = d.PieceSewLine(d.PieceOf(piece));
        return (new(sew.Min(p => p.X), sew.Min(p => p.Y)), new(sew.Max(p => p.X), sew.Max(p => p.Y)));
    }

    private double Width(int size) => Box(size).Max.X - Box(size).Min.X;

    private double Height(int size) => Box(size).Max.Y - Box(size).Min.Y;

    [Fact]
    public void Por_centimetros_crece_lo_que_se_dice_en_cada_talla_y_todo_va_en_proporcion()
    {
        stack.Execute(QuickGrade.Make(doc, [piece], [10, 10, 10], [6, 6, 6], percent: false, new Vec2(0.5, 0.5)));
        Assert.Equal([190, 200, 210, 220], Enumerable.Range(0, 4).Select(k => Math.Round(Width(k), 6)));
        Assert.Equal([114, 120, 126, 132], Enumerable.Range(0, 4).Select(k => Math.Round(Height(k), 2)));
        // Desde el centro: medio crecimiento a cada lado.
        Assert.Equal(-5, Box(2).Min.X, 6);
        // La línea de dentro mide la mitad de la pieza en todas las tallas, y el taladro sigue en el centro.
        var line = doc.PieceOf(piece).Internals[0].LineId;
        Assert.Equal(110, doc.ForSize(3).LineLength(doc.LineOf(line)), 6);
        Assert.Equal(100, doc.ForSize(3).PieceOf(piece).Drills[0].Position.X, 6);
        Assert.Equal(60, doc.ForSize(3).PieceOf(piece).Drills[0].Position.Y, 6);
        // El piquete, a un cuarto del bajo.
        Assert.Equal(55, doc.ForSize(3).PieceOf(piece).Notches[0].AlongMm, 6);
    }

    [Fact]
    public void Por_tanto_por_ciento_de_la_talla_base()
    {
        stack.Execute(QuickGrade.Make(doc, [piece], [4, 4, 4], [2, 2, 2], percent: true, new Vec2(0, 0)));
        Assert.Equal([192, 200, 208, 216], Enumerable.Range(0, 4).Select(k => Math.Round(Width(k), 6)));
        Assert.Equal(120 * 1.04, Height(3), 2);
        // Desde abajo a la izquierda: esa esquina no se mueve.
        Assert.True(Box(3).Min.NearlyEquals(new Vec2(0, 0), 1e-9));
    }

    [Fact]
    public void Un_crecimiento_distinto_en_cada_salto()
    {
        stack.Execute(QuickGrade.Make(doc, [piece], [5, 10, 20], [0, 0, 0], percent: false, new Vec2(1, 0)));
        Assert.Equal([195, 200, 210, 230], Enumerable.Range(0, 4).Select(k => Math.Round(Width(k), 6)));
        Assert.Equal(200, Box(3).Max.X, 6);
        Assert.Equal(120, Height(3), 2);
    }

    [Fact]
    public void Sustituye_al_escalado_que_tuviera_y_se_deshace_de_una_vez()
    {
        var id = doc.LineOf(doc.PieceOf(piece).Edges[0].LineId).EndPointId;
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(5, "", [new(1, 1), new(1, 1), new(1, 1)])));
        stack.Execute(new AssignGradeRuleCommand([id], 5));
        var before = doc.PointOf(id).Grade;
        var depth = stack.Depth;
        stack.Execute(QuickGrade.Make(doc, [piece], [10, 10, 10], [0, 0, 0], percent: false, new Vec2(0.5, 0.5)));
        Assert.Null(doc.RuleNumberOf(id));
        Assert.Equal(depth + 1, stack.Depth);
        stack.Undo();
        Assert.Equal(before, doc.PointOf(id).Grade);
        Assert.Equal(5, doc.RuleNumberOf(id));
    }

    [Fact]
    public void Lo_que_no_vale_lo_dice()
    {
        Assert.Contains("pieza", Assert.Throws<ArgumentException>(() => QuickGrade.Make(doc, [], [1, 1, 1], [1, 1, 1], false, default)).Message);
        Assert.Contains("cuánto", Assert.Throws<ArgumentException>(() => QuickGrade.Make(doc, [piece], [0, 0, 0], [0, 0, 0], false, default)).Message);
        Assert.Contains("38", Assert.Throws<ArgumentException>(() => QuickGrade.Make(doc, [piece], [250, 0, 0], [0, 0, 0], false, default)).Message);
    }

    [Fact]
    public void Las_medidas_de_cada_talla_para_ensenarlas()
    {
        var rows = QuickGrade.Sizes(doc, piece, [10, 10, 10], [6, 6, 6], percent: false);
        Assert.Equal([190, 200, 210, 220], rows.Select(r => Math.Round(r.X, 6)));
        Assert.Equal(132, rows[3].Y, 2);
    }
}
