using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GradeMath = GebeCAD.Core.Model.Grading;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.18 #5 y #11: ver el escalado acumulado desde la base, repartir, regla enlazada y tallas alteradas.</summary>
public class GradeViewsTests
{
    private static readonly SizeTable Sizes = new(["36", "38", "40", "42", "44"], 2);

    [Fact]
    public void De_salto_a_acumulado_y_vuelta()
    {
        Vec2[] steps = [new(-1, 0), new(-2, 0), new(3, 1), new(4, 1)];
        var totals = GradeMath.ToTotals(steps, Sizes);
        // 36: −3 · 38: −2 · 40: 0 (base) · 42: +3 · 44: +7.
        Assert.Equal([new(-3, 0), new(-2, 0), Vec2.Zero, new(3, 1), new(7, 2)], totals);
        Assert.Equal(steps, GradeMath.FromTotals(totals, Sizes));
    }

    [Fact]
    public void Repartir_por_igual_entre_los_extremos()
    {
        // La 36 lleva −4 y la 44 +6 en total: cada salto lo mismo a cada lado de la base.
        var steps = GradeMath.Distribute(new Vec2(-4, -2), new Vec2(6, 2), Sizes);
        Assert.Equal([new(-4, -2), new(-2, -1), Vec2.Zero, new(3, 1), new(6, 2)], GradeMath.ToTotals(steps, Sizes));
    }

    private (PatternDocument Doc, UndoStack Stack, int A, int B) Setup()
    {
        var doc = new PatternDocument(Sizes);
        var stack = new UndoStack(doc);
        var pa = new AddPointCommand(new Vec2(0, 0));
        stack.Execute(pa);
        var pb = new AddPointCommand(new Vec2(100, 0));
        stack.Execute(pb);
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Enumerable.Repeat(new Vec2(10, 0), 4).ToArray())));
        stack.Execute(GradeRules.Assign(doc, [pa.CreatedId, pb.CreatedId], 3));
        return (doc, stack, pa.CreatedId, pb.CreatedId);
    }

    [Fact]
    public void El_punto_queda_enlazado_a_su_numero_de_regla()
    {
        var (doc, _, a, _) = Setup();
        Assert.Equal(3, doc.RuleNumberOf(a));
        Assert.Empty(doc.AlteredSizes(a));
    }

    [Fact]
    public void Retocar_una_talla_la_deja_alterada_y_la_regla_la_respeta()
    {
        var (doc, stack, a, b) = Setup();
        // La 44 de «a» se retoca: +5 más (salto 42→44 de 10 a 15).
        stack.Execute(new SetGradeCommand(a, [new(10, 0), new(10, 0), new(10, 0), new(15, 0)]));
        Assert.Equal(3, doc.RuleNumberOf(a));
        Assert.Equal(["44"], doc.AlteredSizes(a));
        // Al cambiar la regla 3, «a» sigue la regla nueva y conserva su retoque en la 44; «b» la sigue tal cual.
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Enumerable.Repeat(new Vec2(12, 0), 4).ToArray())));
        Assert.Equal([new(12, 0), new(12, 0), new(12, 0), new(17, 0)], doc.PointOf(a).Grade);
        Assert.Equal(Enumerable.Repeat(new Vec2(12, 0), 4), doc.PointOf(b).Grade);
        stack.Undo();
        Assert.Equal([new(10, 0), new(10, 0), new(10, 0), new(15, 0)], doc.PointOf(a).Grade);
    }

    [Fact]
    public void Quitar_la_regla_o_borrarla_suelta_el_enlace()
    {
        var (doc, stack, a, b) = Setup();
        stack.Execute(new SetGradesCommand([a], null));
        Assert.Null(doc.RuleNumberOf(a));
        stack.Execute(new DeleteGradeRuleCommand(3));
        Assert.Null(doc.RuleNumberOf(b));
        Assert.NotNull(doc.PointOf(b).Grade);
        stack.Undo();
        Assert.Equal(3, doc.RuleNumberOf(b));
    }

    [Fact]
    public void El_enlace_se_guarda_en_el_archivo()
    {
        var (doc, stack, a, _) = Setup();
        stack.Execute(new SetGradeCommand(a, [new(10, 0), new(10, 0), new(10, 0), new(15, 0)]));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(3, back.RuleNumberOf(a));
        Assert.Equal(["44"], back.AlteredSizes(a));
    }
}
