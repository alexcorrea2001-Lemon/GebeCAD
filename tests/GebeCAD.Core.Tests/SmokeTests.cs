namespace GebeCAD.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void CoreAssemblyLoads() => Assert.Equal("GebeCAD.Core.Geometry", typeof(GebeCAD.Core.Geometry.Vec2).Namespace);
}
