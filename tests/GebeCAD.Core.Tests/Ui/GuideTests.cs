using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class GuideTests
{
    [Theory]
    [InlineData("Paralela: haz clic en la línea o curva", "Haz clic en la línea o curva")]
    [InlineData("Copiar escalado: haz clic en el punto que ya tiene la regla", "Haz clic en el punto que ya tiene la regla")]
    [InlineData("Suelta para dejar el punto. Mayús: solo horizontal o vertical", "Suelta para dejar el punto. Mayús: solo horizontal o vertical")]
    [InlineData("Crear pieza: 2 línea(s) elegidas. Sigue", "2 línea(s) elegidas. Sigue")]
    [InlineData("", "")]
    public void StepOf_DropsTheToolNamePrefix(string hint, string step) => Assert.Equal(step, Guide.StepOf(hint));

    [Fact]
    public void Legend_ListsOnlyWhatApplies()
    {
        Assert.Equal("Intro: terminar · Clic derecho: menú · Izq.+Der. o Tab: valores exactos · Esc: cancelar o salir", Guide.Legend(finish: true, popup: true));
        Assert.Equal("Clic derecho: menú · Esc: cancelar o salir", Guide.Legend(finish: false, popup: false));
        Assert.Equal("Clic derecho: menú · Izq.+Der. o Tab: valores exactos · Esc: cancelar o salir", Guide.Legend(finish: false, popup: true));
    }

    /// <summary>0.52.1: con «Seleccionar» no hay herramienta de la que salir.</summary>
    [Fact]
    public void Legend_ConSeleccionar_EscQuitaLoElegido() =>
        Assert.Equal("Clic derecho: menú · Esc: no elegir nada", Guide.Legend(finish: false, popup: false, tool: false));
}
