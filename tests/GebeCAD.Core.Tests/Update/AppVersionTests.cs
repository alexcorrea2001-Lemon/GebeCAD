using GebeCAD.Core.Update;

namespace GebeCAD.Core.Tests.Update;

public class AppVersionTests
{
    private static AppVersion V(string s) => AppVersion.TryParse(s, out var v) ? v : throw new Exception(s);

    [Fact] public void Version_Compare() => Assert.True(V("0.10.0") > V("0.9.9"));
    [Fact] public void Version_Equal() => Assert.True(V("v1.2.3") == V("1.2.3"));
    [Fact] public void Version_ToString() => Assert.Equal("1.2.3", V("v1.2.3").ToString());

    [Theory]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("a.b.c")]
    [InlineData("-1.0.0")]
    [InlineData("1.2.3-beta")]
    [InlineData("")]
    [InlineData("99999999999.0.0")]
    public void Version_TryParse_RejectsGarbage(string s) => Assert.False(AppVersion.TryParse(s, out _));
}
