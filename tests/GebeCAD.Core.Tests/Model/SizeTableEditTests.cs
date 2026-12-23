using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.26 nota 8: ventana de tallas con «Añadir talla» (sugiere la siguiente) y tablas para empezar.</summary>
public class SizeTableEditTests
{
    [Theory]
    [InlineData(new[] { "36", "38", "40" }, "42")]
    [InlineData(new[] { "40" }, "42")]
    [InlineData(new[] { "2", "4", "6" }, "8")]
    [InlineData(new[] { "S", "M", "L" }, "XL")]
    [InlineData(new[] { "XS", "S", "M", "L", "XL" }, "XXL")]
    [InlineData(new[] { "m", "l" }, "XL")]
    [InlineData(new[] { "XXL" }, "3XL")]
    [InlineData(new[] { "Talla A" }, "")]
    [InlineData(new string[0], "")]
    public void Sugiere_la_siguiente(string[] names, string next) => Assert.Equal(next, SizeTable.SuggestNext(names));

    [Fact]
    public void La_sugerencia_no_se_repite()
    {
        // 36, 40, 38 (desordenadas): la sugerencia no puede ser una que ya está.
        var next = SizeTable.SuggestNext(["36", "40", "38"]);
        Assert.DoesNotContain(next, new[] { "36", "38", "40" });
    }

    [Fact]
    public void Tablas_para_empezar_validas()
    {
        Assert.NotEmpty(SizeTable.Presets);
        // Las tres tablas del patronista (0.46).
        foreach (var (first, last, count, start) in new[] { ("36", "46", 6, "40"), ("46", "58", 7, "50"), ("3", "12", 10, "8") })
            Assert.Contains(SizeTable.Presets, p => p.Table.Names[0] == first && p.Table.Names[^1] == last && p.Table.Count == count && p.Table.BaseName == start);
        Assert.Equal(SizeTable.Default.Names, SizeTable.Presets[0].Table.Names);
        Assert.All(SizeTable.Presets, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
            Assert.Null(SizeTable.Validate(p.Table.Names, p.Table.BaseIndex));
        });
        Assert.Contains(SizeTable.Presets, p => p.Table.Names.SequenceEqual(["XS", "S", "M", "L", "XL", "XXL"]) && p.Table.BaseName == "M");
    }
}
