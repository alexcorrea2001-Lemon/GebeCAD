using GebeCAD.Core.Geometry;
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

    // ---------- Rectángulo desde la primera esquina (0.53) ----------

    [Theory]
    [InlineData(null, null, 70, -20, 70, -20)]   // nada escrito: el ratón
    [InlineData(30.0, 40.0, 70, 20, 30, 40)]     // las dos: no importa hasta dónde llegue el ratón
    [InlineData(30.0, 40.0, -70, -20, -30, -40)] // hacia el lado del ratón
    [InlineData(30.0, 40.0, -70, 20, -30, 40)]
    [InlineData(30.0, null, 70, -20, 30, -20)]   // solo el ancho: el alto, con el ratón
    [InlineData(null, 40.0, -70, 20, -70, 40)]
    [InlineData(-30.0, 40.0, 70, 20, -30, 40)]   // con un menos, siempre a la izquierda
    [InlineData(-30.0, -40.0, -70, 20, -30, -40)]
    [InlineData(30.0, 40.0, 0, 0, 30, 40)]       // sin mover el ratón: a la derecha y arriba
    public void Rectangulo_desde_la_primera_esquina(double? w, double? h, double mx, double my, double ex, double ey) =>
        Assert.Equal(new Vec2(ex, ey), DataEntry.RectangleSides(w, h, new Vec2(mx, my)));

    // ---------- Solo X o solo Y (0.53) ----------

    [Theory]
    [InlineData(null, null, 7, 9)]
    [InlineData(30.0, null, 30, 0)]
    [InlineData(null, -40.0, 0, -40)]
    [InlineData(30.0, 40.0, 30, 40)]
    public void Con_solo_X_o_solo_Y_la_otra_es_cero(double? x, double? y, double ex, double ey) =>
        Assert.Equal(new Vec2(ex, ey), DataEntry.Offset(x, y, new Vec2(7, 9)));
}
