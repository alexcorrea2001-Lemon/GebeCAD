using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>0.33: el menú de arriba, en pestañas con tres filas (de serie) o en menús que se despliegan.</summary>
public class MenuLayoutTests
{
    [Fact]
    public void Las_dos_formas_tienen_todas_las_herramientas_una_sola_vez()
    {
        var all = CommandCatalog.All.Where(c => c.Tab is not ("Archivo" or "Ajustes")).Select(c => c.Id).Order();
        foreach (var style in Enum.GetValues<MenuStyle>())
            Assert.Equal(all, MenuLayout.Of(style).SelectMany(t => t.Groups).SelectMany(g => g.Ids).Order());
    }

    [Fact]
    public void Pestanas_de_serie() =>
        Assert.Equal(["Dibujar", "Modificar", "Pieza", "Confección", "Medir", "Tallas", "Ver"], MenuLayout.Of(MenuStyle.Tabs).Select(t => t.Name));

    [Fact]
    public void Menus_por_temas() =>
        Assert.Equal(["Editar", "Punto", "Línea", "Pieza", "Costura", "Pinza", "Pliegue", "Medir", "Tallas", "Orden", "Ver"],
            MenuLayout.Of(MenuStyle.Menus).Select(t => t.Name));

    [Fact]
    public void Ninguna_pestana_pasa_de_once_columnas_de_tres() =>
        Assert.All(MenuLayout.Of(MenuStyle.Tabs), t => Assert.True(t.Groups.Sum(g => (g.Ids.Count + 2) / 3) <= 11, t.Name));

    [Fact]
    public void Se_sabe_donde_esta_cada_una()
    {
        Assert.Equal("Dibujar › Línea", MenuLayout.PlaceOf(MenuStyle.Tabs, "circle"));
        Assert.Equal("Línea › Crear", MenuLayout.PlaceOf(MenuStyle.Menus, "circle"));
        Assert.Equal("Archivo", MenuLayout.PlaceOf(MenuStyle.Tabs, "open"));
    }

    /// <summary>1.1.0: «Buscar actualizaciones» y «Acerca de» están en Ajustes, no en un menú, pero se siguen encontrando con Ctrl+K.</summary>
    [Fact]
    public void Lo_de_ajustes_no_esta_en_los_menus_pero_se_encuentra()
    {
        foreach (var style in Enum.GetValues<MenuStyle>())
        {
            Assert.Equal(["search", "shortcuts"], MenuLayout.Of(style).SelectMany(t => t.Groups).Single(g => g.Name == "Ayuda").Ids);
            Assert.Equal("Ajustes › Actualizaciones", MenuLayout.PlaceOf(style, "update"));
            Assert.Equal("Ajustes › Acerca de", MenuLayout.PlaceOf(style, "about"));
        }
        Assert.Contains(CommandSearch.Find("actualizaciones"), c => c.Id == "update");
        Assert.Contains(CommandSearch.Find("licencia"), c => c.Id == "about");
    }

    [Fact]
    public void Ultimas_usadas_la_mas_reciente_primero_sin_repetir()
    {
        var list = RecentTools.Normalize(null);
        Assert.Equal(RecentTools.Max, list.Length);
        list = RecentTools.Use(list, "circle");
        Assert.Equal("circle", list[0]);
        Assert.Equal(RecentTools.Max, list.Length);
        Assert.Equal(list, RecentTools.Use(list, "circle"));
        // Las que ya se ven no cambian de sitio: así no se mueven debajo del ratón.
        Assert.Equal(list, RecentTools.Use(list, list[3]));
        // Seleccionar, deshacer y demás no cuentan.
        Assert.Equal(list, RecentTools.Use(list, "select"));
        Assert.Equal(list, RecentTools.Use(list, "undo"));
        Assert.DoesNotContain("nada", RecentTools.Normalize(["nada", "circle", "circle"]));
        Assert.Single(RecentTools.Normalize(["circle", "circle"]), "circle");
    }
}
