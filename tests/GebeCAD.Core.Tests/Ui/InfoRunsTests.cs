using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>0.26 nota 6: en la ficha técnica, el valor de cada dato va en negrita (el nombre del dato, normal).</summary>
public class InfoRunsTests
{
    private static string Bold(IReadOnlyList<InfoRuns.Run> runs) => string.Concat(runs.Where(r => r.Bold).Select(r => "[" + r.Text + "]"));

    private static string All(IReadOnlyList<InfoRuns.Run> runs) => string.Concat(runs.Select(r => r.Text));

    [Theory]
    [InlineData("Perímetro de corte: 172,25 cm", "[172,25 cm]")]
    [InlineData("Área (con margen): 1851,7 cm²", "[1851,7 cm²]")]
    [InlineData("Tramos: 7 · Piquetes: 2", "[7][2]")]
    [InlineData("Perímetro de costura: 194,34 cm (con las patas de las pinzas)", "[194,34 cm]")]
    [InlineData("Hilo: 90° respecto a la horizontal · Internas: 2", "[90° respecto a la horizontal][2]")]
    [InlineData("38: 120,50 · 140,20 cm · 1900,0 cm²", "[120,50][140,20 cm][1900,0 cm²]")]
    [InlineData("⚠ La pinza no es válida: las patas se cruzan", "")]
    [InlineData("Cortar 2 (par) · Principal", "")]
    [InlineData("Por talla (costura · corte · área):", "")]
    [InlineData("", "")]
    public void Negrita_en_el_valor(string line, string bold)
    {
        var runs = InfoRuns.Parse(line);
        Assert.Equal(line, All(runs));
        Assert.Equal(bold, Bold(runs));
    }
}
