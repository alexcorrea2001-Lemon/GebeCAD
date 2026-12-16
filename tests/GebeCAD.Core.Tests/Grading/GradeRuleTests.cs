using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.18 #7: biblioteca de reglas con número. Se guarda una vez y se pone en muchos puntos.</summary>
public class GradeRuleTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int a;
    private readonly int b;

    public GradeRuleTests()
    {
        stack = new UndoStack(doc);
        var pa = new AddPointCommand(new Vec2(0, 0));
        stack.Execute(pa);
        var pb = new AddPointCommand(new Vec2(100, 0));
        stack.Execute(pb);
        (a, b) = (pa.CreatedId, pb.CreatedId);
    }

    private Vec2[] Steps(double x, double y) => Enumerable.Repeat(new Vec2(x, y), doc.Sizes.StepCount).ToArray();

    [Fact]
    public void Se_guarda_con_numero_y_se_pone_en_varios_puntos()
    {
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Steps(5, 0))));
        Assert.Equal(3, Assert.Single(doc.GradeRules).Number);
        stack.Execute(GradeRules.Assign(doc, [a, b], 3));
        Assert.Equal(Steps(5, 0), doc.PointOf(a).Grade);
        Assert.Equal(3, doc.RuleOf(doc.PointOf(b))!.Number);
    }

    [Fact]
    public void Al_cambiar_la_regla_cambian_los_puntos_que_la_llevan()
    {
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Steps(5, 0))));
        stack.Execute(GradeRules.Assign(doc, [a, b], 3));
        stack.Execute(new SetGradeCommand(b, Steps(1, 1)));
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Steps(7, 2))));
        Assert.Equal(Steps(7, 2), doc.PointOf(a).Grade);
        // b se retocó a mano: sigue enlazado a la regla 3 y conserva su retoque (1,1 en vez de 5,0: −4, +1).
        Assert.Equal(Steps(3, 3), doc.PointOf(b).Grade);
        Assert.Equal(3, doc.RuleOf(doc.PointOf(b))!.Number);
        stack.Undo();
        Assert.Equal(Steps(5, 0), doc.PointOf(a).Grade);
    }

    [Fact]
    public void Se_borra_y_los_puntos_se_quedan_con_su_escalado()
    {
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Steps(5, 0))));
        stack.Execute(GradeRules.Assign(doc, [a], 3));
        stack.Execute(new DeleteGradeRuleCommand(3));
        Assert.Empty(doc.GradeRules);
        Assert.Equal(Steps(5, 0), doc.PointOf(a).Grade);
        stack.Undo();
        Assert.Single(doc.GradeRules);
    }

    [Theory]
    [InlineData(0, "Número de regla entre 1 y 9999")]
    [InlineData(10000, "Número de regla entre 1 y 9999")]
    public void Numero_fuera_de_rango(int number, string message)
    {
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(new SaveGradeRuleCommand(new GradeRule(number, "", Steps(1, 0)))));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void Regla_que_no_existe()
    {
        var e = Assert.Throws<ArgumentException>(() => GradeRules.Assign(doc, [a], 8));
        Assert.Contains("No hay ninguna regla con el número 8", e.Message);
    }

    [Fact]
    public void Se_guardan_en_el_archivo_y_se_exportan()
    {
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Steps(5, 0))));
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(1, "Hombro", Steps(2.5, -1))));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        Assert.Equal(doc.GradeRules, back.GradeRules);
        Assert.Equal([1, 3], back.GradeRules.Select(r => r.Number));
        var csv = GradeRules.ToCsv(doc);
        Assert.StartsWith("Regla;Nombre;Salto;ΔX (cm);ΔY (cm)", csv);
        Assert.Contains($"1;Hombro;{doc.Sizes.Names[0]} → {doc.Sizes.Names[1]};0,25;-0,1", csv);
    }

    [Fact]
    public void Al_cambiar_las_tallas_las_reglas_se_ajustan()
    {
        stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Steps(5, 0))));
        stack.Execute(new SetSizeTableCommand([.. doc.Sizes.Names, "XXL"], doc.Sizes.BaseIndex));
        Assert.Equal(doc.Sizes.StepCount, doc.GradeRules[0].Steps.Count);
        Assert.Equal(new Vec2(5, 0), doc.GradeRules[0].Steps[^1]);
    }

    [Fact]
    public void Salto_igual_en_todas_las_tallas_o_null_si_varia()
    {
        Assert.Equal(new Vec2(5, -2), GradeRules.UniformStep(new GradeRule(1, "", [new Vec2(5, -2), new Vec2(5, -2)])));
        Assert.Null(GradeRules.UniformStep(new GradeRule(2, "", [new Vec2(5, 0), new Vec2(6, 0)])));
        Assert.Null(GradeRules.UniformStep(new GradeRule(3, "", [])));
    }
}
