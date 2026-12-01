using GebeCAD.Core.Input;

namespace GebeCAD.Core.Tests.Input;

public class InputParserTests
{
    [Theory]
    [InlineData("12,5", 125.0)]
    [InlineData("12.5", 125.0)]
    [InlineData(" -3 ", -30.0)]
    [InlineData("+0,05", 0.5)]
    [InlineData("0", 0.0)]
    public void TryParseCm_Valid(string text, double mm)
    {
        Assert.True(InputParser.TryParseCm(text, out var v));
        Assert.Equal(mm, v, 9);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e400")]
    [InlineData("1.000,5")]
    [InlineData("1,2,3")]
    public void TryParseCm_Invalid(string text) => Assert.False(InputParser.TryParseCm(text, out _));

    [Fact] public void FormatCm_UsesComma() => Assert.Equal("12,50", InputParser.FormatCm(125));
    [Fact] public void FormatCm_Negative() => Assert.Equal("-0,05", InputParser.FormatCm(-0.5));
    [Fact] public void FormatCm_NoNegativeZero() => Assert.Equal("0,00", InputParser.FormatCm(-0.0001));
}
