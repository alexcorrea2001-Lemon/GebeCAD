using GebeCAD.Core.Geometry;
using GebeCAD.Core.Output;

namespace GebeCAD.Core.Tests.Output;

/// <summary>0.46: la tabla de reglas (.rul) que acompaña a un DXF: un crecimiento por talla, contado desde la talla base.</summary>
public class GradeRuleFileTests
{
    private const string Text = """
        ASTM/D13Proposal 1 Version: D 6673-04
        AUTHOR: Otro programa
        CREATION DATE: 12-10-2026
        CREATION TIME: 10:30
        UNITS: ENGLISH
        GRADE RULE TABLE: MUJER
        NUMBER OF SIZES: 3
        SIZE LIST: 38 40 42
        SAMPLE SIZE: 40

        RULE: DELTA 1
              0.000,      -0.000
              0.000, 0.000
              0.000, 0.000
        RULE: DELTA 12
             -1.000,      0.5
              0.000, 0.000
              2.000, -0.25
        END
        """;

    [Fact]
    public void Se_lee_en_pulgadas()
    {
        var file = GradeRuleFile.Read(Text);
        Assert.Equal("MUJER", file.Name);
        Assert.Equal(["38", "40", "42"], file.Sizes);
        Assert.Equal("40", file.Sample);
        Assert.Equal([1, 12], file.Totals.Keys.Order());
        Assert.True(file.Totals[12][0].NearlyEquals(new Vec2(-25.4, 12.7), 1e-9));
        Assert.True(file.Totals[12][2].NearlyEquals(new Vec2(50.8, -6.35), 1e-9));
    }

    [Theory]
    [InlineData("SIZE LIST: S,M,L")]
    [InlineData("SIZE LIST:\nS\nM\nL")]
    [InlineData("size list : S\tM\tL")]
    public void Las_tallas_van_separadas_por_comas_espacios_o_renglones(string sizes)
    {
        var file = GradeRuleFile.Read($"UNITS: METRIC\n{sizes}\nNUMBER OF SIZES: 3\nSAMPLE SIZE: M\nRULE: DELTA 3 -1,0 0,0 1,0\n");
        Assert.Equal(["S", "M", "L"], file.Sizes);
        Assert.Equal(new Vec2(1, 0), file.Totals[3][2]);
    }

    [Fact]
    public void Las_tallas_con_espacios_en_el_nombre()
    {
        var file = GradeRuleFile.Read("UNITS: METRIC\nNUMBER OF SIZES: 2\nSIZE LIST: 40 L, 42 L\nSAMPLE SIZE: 40 L\nRULE: DELTA 1\n0,0\n3,1");
        Assert.Equal(["40 L", "42 L"], file.Sizes);
        Assert.Equal(new Vec2(3, 1), file.Totals[1][1]);
    }

    [Fact]
    public void Lo_que_no_es_una_tabla_de_reglas_lo_dice()
    {
        Assert.Contains("tabla de reglas", Assert.Throws<ArgumentException>(() => GradeRuleFile.Read("hola")).Message);
        Assert.Contains("regla 1", Assert.Throws<ArgumentException>(() => GradeRuleFile.Read("SIZE LIST: 38 40\nSAMPLE SIZE: 40\nRULE: DELTA 1\n0,0\n")).Message);
    }

    [Fact]
    public void Ida_y_vuelta()
    {
        var file = new GradeRuleFile("CH-12", ["38", "40", "42"], "40", new Dictionary<int, Vec2[]> { [1] = [new(-5, 2.5), new(0, 0), new(5.1234, -2)], [2] = [new(0, 0), new(0, 0), new(0, 0)] });
        var back = GradeRuleFile.Read(file.Write(new DateTime(2026, 12, 23, 9, 5, 0)));
        Assert.Equal(file.Sizes, back.Sizes);
        Assert.Equal((file.Name, file.Sample), (back.Name, back.Sample));
        Assert.True(back.Totals[1][2].NearlyEquals(new Vec2(5.1234, -2), 1e-9));
        Assert.Equal(2, back.Totals.Count);
    }
}
