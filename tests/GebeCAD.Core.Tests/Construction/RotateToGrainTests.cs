using GebeCAD.Core.Construction;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.20 #1/#2: girar la pieza hasta que su hilo quede a un ángulo dado de la horizontal.</summary>
public class RotateToGrainTests
{
    [Theory]
    [InlineData(90, 30, -60)]
    [InlineData(90, 0, -90)]
    [InlineData(-90, 90, 180)]
    [InlineData(170, -170, 20)]
    [InlineData(45, 45, 0)]
    [InlineData(10, 370, 0)]
    public void Giro_hasta_el_angulo_del_hilo(double grain, double target, double expected) =>
        Assert.Equal(expected, PieceMoves.TurnToGrain(grain, target), 9);

    [Theory]
    [InlineData(15, "15° en sentido antihorario")]
    [InlineData(-30.5, "30,5° en sentido horario")]
    [InlineData(0, "0°")]
    public void Sentido_del_giro_en_palabras(double degrees, string expected) =>
        Assert.Equal(expected, PieceMoves.DescribeTurn(degrees));
}
