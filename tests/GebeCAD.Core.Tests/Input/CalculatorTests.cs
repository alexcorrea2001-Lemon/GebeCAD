using GebeCAD.Core.Input;

namespace GebeCAD.Core.Tests.Input;

public class CalculatorTests
{
    [Theory]
    [InlineData("12,5+3", 15.5)]
    [InlineData("(40-2)/4", 9.5)]
    [InlineData("3*2,5", 7.5)]
    [InlineData("3×2", 6.0)]
    [InlineData("9÷3", 3.0)]
    [InlineData("-1,5", -1.5)]
    [InlineData("2*-3", -6.0)]
    [InlineData("1+2*3", 7.0)]
    [InlineData(" 12.5 ", 12.5)]
    [InlineData("10 - 2 - 3", 5.0)]
    [InlineData("-(2+3)", -5.0)]
    public void Evaluates(string text, double expected)
    {
        Assert.True(Calculator.TryEvaluate(text, out var value, out var percent));
        Assert.Equal(expected, value, 9);
        Assert.False(percent);
    }

    [Fact]
    public void PercentSuffix_IsReported()
    {
        Assert.True(Calculator.TryEvaluate("50%", out var value, out var percent));
        Assert.Equal(50, value, 9);
        Assert.True(percent);
    }

    [Theory]
    [InlineData("1/0")]
    [InlineData("(1+2")]
    [InlineData("1+")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    [InlineData("1.000,5")]
    [InlineData("1e5")]
    [InlineData("NaN")]
    [InlineData("5%+1")]
    [InlineData("")]
    [InlineData("()")]
    [InlineData("2 3")]
    public void Rejects(string? text) => Assert.False(Calculator.TryEvaluate(text, out _, out _));

    [Fact]
    public void Rejects_TooLong() =>
        Assert.False(Calculator.TryEvaluate(string.Join("+", Enumerable.Repeat("1", 101)), out _, out _));

    [Fact]
    public void Rejects_TooDeep() =>
        Assert.False(Calculator.TryEvaluate(new string('(', 30) + "1" + new string(')', 30), out _, out _));

    [Fact]
    public void LengthFields_AcceptOperations()
    {
        Assert.True(InputParser.TryParseCm("10+2,5", out var mm));
        Assert.Equal(125, mm, 9);
        Assert.False(InputParser.TryParseCm("50%", out _));
    }
}
