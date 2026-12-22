using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.36: copiar solo X o Y, de pieza a pieza, girar la regla, punto escalado, tablas de reglas y tallas.</summary>
public class GradeEditsTests : LinesFixture
{
    private Vec2[] Same(double x, double y) => [.. Enumerable.Repeat(new Vec2(x, y), Doc.Sizes.StepCount)];

    private int At(double x, double y) => Doc.Points.First(p => p.Position.NearlyEquals(new Vec2(x, y), 0.01)).Id;

    private Vec2 First(int point) => Doc.PointOf(point).Grade![0];

    [Fact]
    public void Copiar_solo_lo_horizontal_o_solo_lo_vertical()
    {
        Box();
        var (a, b) = (At(0, 0), At(160, 0));
        Stack.Execute(new SetGradeCommand(a, Same(3, 4)));
        Stack.Execute(new SetGradeCommand(b, Same(10, 20)));
        Stack.Execute(GradeEdits.Copy(Doc, a, [b], GradePart.X, false, false));
        Near(new Vec2(3, 20), First(b));
        Stack.Execute(GradeEdits.Copy(Doc, a, [b, At(0, 100)], GradePart.Y, false, true));
        Near(new Vec2(3, -4), First(b));
        Near(new Vec2(0, -4), First(At(0, 100)));
        Stack.Execute(GradeEdits.Copy(Doc, a, [b], GradePart.Both, true, false));
        Near(new Vec2(-3, 4), First(b));
        Assert.Throws<ArgumentException>(() => GradeEdits.Copy(Doc, At(160, 100), [b], GradePart.X, false, false));
    }

    [Fact]
    public void Cambiar_de_signo_y_girar_90_en_el_sentido_del_reloj()
    {
        Box();
        var p = At(0, 0);
        Stack.Execute(new SetGradeCommand(p, Same(3, 4)));
        Stack.Execute(GradeEdits.Flip(Doc, [p], x: true, y: false));
        Near(new Vec2(-3, 4), First(p));
        Stack.Execute(GradeEdits.Flip(Doc, [p], x: false, y: true));
        Near(new Vec2(-3, -4), First(p));
        Stack.Undo();
        Stack.Undo();
        Stack.Execute(GradeEdits.Rotate90(Doc, [p]));
        Near(new Vec2(4, -3), First(p));
        Assert.Throws<ArgumentException>(() => GradeEdits.Rotate90(Doc, [At(160, 0)]));
    }

    [Fact]
    public void Copiar_las_reglas_de_una_pieza_a_otra()
    {
        var (a, _) = Box();
        var rect = Construct.Rectangle(new Vec2(300, 0), 120, 90);
        Stack.Execute(rect);
        var other = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(other);
        Stack.Execute(new SetGradeCommand(At(160, 0), Same(5, 0)));
        Stack.Execute(new SetGradeCommand(At(160, 100), Same(5, 7)));
        Stack.Execute(GradeEdits.CopyPiece(Doc, a, At(0, 0), other.CreatedId, At(300, 0), false, false));
        Near(new Vec2(5, 0), First(At(420, 0)));
        Near(new Vec2(5, 7), First(At(420, 90)));
        Assert.Null(Doc.PointOf(At(300, 0)).Grade);
        Stack.Undo();
        Assert.Null(Doc.PointOf(At(420, 0)).Grade);
    }

    [Fact]
    public void Hacer_escalado_un_punto_de_la_curva_sin_cambiar_la_forma()
    {
        var line = Line([new(0, 0), new(50, 0), new(100, 0)]);
        var middle = At(50, 0);
        Stack.Execute(new SetGradeCommand(At(100, 0), Same(10, 0)));
        Stack.Execute(GradeEdits.AddGradePoint(Doc, line, middle));
        Near(new Vec2(5, 0), First(middle));
    }

    [Fact]
    public void Guardar_como_reglas_las_de_los_puntos()
    {
        Box();
        Stack.Execute(new SetGradeCommand(At(160, 0), Same(5, 0)));
        Stack.Execute(new SetGradeCommand(At(160, 100), Same(5, 0)));
        Stack.Execute(new SetGradeCommand(At(0, 100), Same(0, 7)));
        Stack.Execute(GradeEdits.SaveRules(Doc, [At(0, 0), At(160, 0), At(160, 100), At(0, 100)]));
        // Dos reglas distintas para tres puntos, y los puntos enlazados.
        Assert.Equal(2, Doc.GradeRules.Count);
        Assert.Equal(Doc.RuleNumberOf(At(160, 0)), Doc.RuleNumberOf(At(160, 100)));
        Assert.NotNull(Doc.RuleNumberOf(At(0, 100)));
        Assert.Null(Doc.RuleNumberOf(At(0, 0)));
        Stack.Undo();
        Assert.Empty(Doc.GradeRules);
        Assert.Null(Doc.RuleNumberOf(At(160, 0)));
    }

    [Fact]
    public void Asignar_una_tabla_de_reglas_guardada()
    {
        Box();
        Stack.Execute(new SaveGradeRuleCommand(new GradeRule(1, "Costado; largo", Same(5, -2.5))));
        var csv = GradeRules.ToCsv(Doc);
        Stack.Execute(new SaveGradeRuleCommand(new GradeRule(1, "Cambiada", Same(9, 9))));
        Stack.Execute(new SaveGradeRuleCommand(new GradeRule(2, "Solo aquí", Same(1, 1))));
        Stack.Execute(GradeRules.Assign(Doc, [At(0, 0)], 1));
        Stack.Execute(GradeRules.Assign(Doc, [At(160, 0)], 2));
        Stack.Execute(GradeRules.FromCsv(Doc, csv));
        Assert.Equal([1], Doc.GradeRules.Select(r => r.Number));
        Near(new Vec2(5, -2.5), First(At(0, 0)));
        // La que no está en la tabla nueva se queda sin crecimiento, como en AccuMark.
        Near(Vec2.Zero, First(At(160, 0)));
        Stack.Undo();
        Near(new Vec2(1, 1), First(At(160, 0)));
        Assert.Throws<ArgumentException>(() => GradeRules.FromCsv(Doc, "hola"));
        Assert.Throws<ArgumentException>(() => GradeRules.FromCsv(Doc, csv.Replace("36 → 38", "S → M", StringComparison.Ordinal)));
    }

    [Fact]
    public void Una_talla_intermedia_parte_el_salto_y_las_demas_no_cambian()
    {
        Box();
        var p = At(160, 0);
        Stack.Execute(new SetGradeCommand(p, [new(1, 0), new(2, 0), new(4, 0), new(8, 0)]));
        Stack.Execute(new SetSizeTableCommand(["34", "36", "38", "39", "40", "42", "44"], 4));
        Assert.Equal([1, 1, 1, 1, 4, 8], Doc.PointOf(p).Grade!.Select(s => s.X));
        // Quitar una intermedia suma sus dos saltos.
        Stack.Execute(new SetSizeTableCommand(["36", "38", "42", "44"], 1));
        Assert.Equal([1, 6, 8], Doc.PointOf(p).Grade!.Select(s => s.X));
    }

    [Fact]
    public void Hacer_base_otra_talla_conserva_todas_las_tallas()
    {
        Box();
        var p = At(160, 0);
        Stack.Execute(new SetGradeCommand(p, Same(10, 0)));
        Stack.Execute(new SetSizeTableCommand(Doc.Sizes.Names, 3, keepShapes: true));
        Near(new Vec2(170, 0), Doc.PointOf(p).Position);
        Near(new Vec2(160, 0), Doc.GradedPosition(Doc.PointOf(p), 2));
        Near(new Vec2(180, 0), Doc.GradedPosition(Doc.PointOf(p), 4));
        Stack.Undo();
        Near(new Vec2(160, 0), Doc.PointOf(p).Position);
        Assert.Equal(2, Doc.Sizes.BaseIndex);
    }

    [Fact]
    public void Que_tallas_se_ven()
    {
        Box();
        Assert.Equal([0, 1, 2, 3, 4], SizeView.All.Visible(Doc));
        Assert.Equal([0, 2, 4], SizeView.Breaks.Visible(Doc));
        Stack.Execute(new SetGradeCommand(At(160, 0), [new(5, 0), new(5, 0), new(5, 0), new(8, 0)]));
        Assert.Equal([0, 2, 3, 4], SizeView.Breaks.Visible(Doc));
        Assert.Equal([1, 2], SizeView.Range(1, 2).Visible(Doc));
        Assert.Equal([1, 2], SizeView.Range(2, 1).Visible(Doc));
        Assert.Equal([4], SizeView.Range(4, 9).Visible(Doc));
    }

    [Fact]
    public void Apilar_las_tallas_en_un_punto()
    {
        Box();
        var p = At(160, 0);
        Stack.Execute(new SetGradeCommand(p, Same(10, 3)));
        Near(new Vec2(-20, -6), SizeView.StackOffset(Doc, p, 4));
        Near(Vec2.Zero, SizeView.StackOffset(Doc, p, 2));
    }
}
