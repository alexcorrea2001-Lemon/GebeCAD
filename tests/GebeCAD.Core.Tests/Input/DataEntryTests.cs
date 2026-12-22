using GebeCAD.Core.Input;

namespace GebeCAD.Core.Tests.Input;

/// <summary>0.28: la caja de datos común (Ini, Fin, Dist, X, Y, Ang).</summary>
public class DataEntryTests
{
    [Fact]
    public void Son_siempre_los_mismos_seis_campos_y_en_el_mismo_orden() =>
        Assert.Equal(["Ini", "Fin", "Dist", "X", "Y", "Ang"], DataEntry.Fields.Select(DataEntry.Name));

    [Theory]
    [InlineData(54.1, 103.5, 49.4)]
    [InlineData(0, 100, 100)]
    [InlineData(100, 100, 0)]
    public void Fin_es_lo_que_falta_hasta_el_largo(double ini, double length, double fin) =>
        Assert.Equal(fin, DataEntry.Other(ini, length)!.Value, 6);

    [Fact]
    public void Fuera_de_la_linea_no_hay_otro_lado()
    {
        Assert.Null(DataEntry.Other(120, 100));
        Assert.Null(DataEntry.Other(-1, 100));
    }

    [Theory]
    [InlineData(30.0, 40.0, null, 30, 40)]
    [InlineData(30.0, null, 50.0, 30, 40)]
    [InlineData(null, 40.0, 50.0, 30, 40)]
    [InlineData(-30.0, null, 50.0, -30, 40)]
    public void Rectangulo_con_dos_de_tres_medidas(double? w, double? h, double? diagonal, double ew, double eh)
    {
        var size = DataEntry.RectangleSize(w, h, diagonal)!.Value;
        Assert.Equal(ew, size.Width, 6);
        Assert.Equal(eh, size.Height, 6);
    }

    [Fact]
    public void Rectangulo_con_una_sola_medida_lo_decide_el_raton() => Assert.Null(DataEntry.RectangleSize(30, null, null));

    [Fact]
    public void Rectangulo_con_diagonal_corta_da_error() =>
        Assert.Throws<ArgumentException>(() => DataEntry.RectangleSize(30, null, 20));

    [Fact]
    public void Rectangulo_con_las_tres_que_no_cuadran_da_error()
    {
        Assert.NotNull(DataEntry.RectangleSize(30, 40, 50));
        Assert.Throws<ArgumentException>(() => DataEntry.RectangleSize(30, 40, 70));
    }
}
