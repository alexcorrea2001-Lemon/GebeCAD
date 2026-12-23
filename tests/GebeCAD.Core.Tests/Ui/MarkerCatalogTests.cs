using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>0.42: la marcada tiene su propia barra, con sus teclas y su parte en el buscador.</summary>
public class MarkerCatalogTests
{
    [Fact]
    public void Ni_nombres_ni_teclas_repetidas()
    {
        Assert.Equal(MarkerCatalog.All.Count, MarkerCatalog.All.Select(c => c.Id).Distinct().Count());
        Assert.All(MarkerCatalog.All, c => Assert.Null(CommandCatalog.Find(c.Id)));
        var keys = MarkerCatalog.All.SelectMany(c => new[] { c.Key, c.AltKey }).OfType<string>().ToArray();
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    [Fact]
    public void Se_arrima_con_el_teclado_numerico()
    {
        Assert.Equal(9, MarkerCatalog.Slides.Count);
        foreach (var (id, key, dx, dy) in MarkerCatalog.Slides)
        {
            // Como están las teclas: 7 8 9 arriba, 1 2 3 abajo; 7 4 1 a la izquierda.
            Assert.Equal((key - 1) % 3 - 1, dx);
            Assert.Equal((key - 1) / 3 - 1, dy);
            var command = MarkerCatalog.Find(id)!;
            Assert.Contains("Núm " + key, new[] { command.Key, command.AltKey });
        }
    }

    [Fact]
    public void Sale_en_el_buscador_y_en_los_atajos()
    {
        Assert.Contains(CommandSearch.Find("tara", MarkerCatalog.All), c => c.Id == "mkFlaw");
        Assert.Equal("Marcada › Girar", MenuLayout.PlaceOf(MenuStyle.Tabs, "mkFlip"));
        Assert.Contains(ShortcutList.Rows("voltear"), r => r.Section == "Marcada" && r.Keys == "F");
    }
}
