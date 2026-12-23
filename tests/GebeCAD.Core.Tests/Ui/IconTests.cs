using System.Text.RegularExpressions;
using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>0.26 nota 11: cada comando tiene su icono y existe en el tema de la aplicación.</summary>
public class IconTests
{
    private static string ThemeXaml()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GebeCAD.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "GebeCAD.App", "Theme", "Theme.xaml"));
    }

    [Fact]
    public void Cada_icono_existe_en_el_tema()
    {
        var keys = Regex.Matches(ThemeXaml(), "<Geometry x:Key=\"(Icon\\w+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        foreach (var c in CommandCatalog.All.Concat(MarkerCatalog.All).Where(c => c.Icon.StartsWith("Icon", StringComparison.Ordinal)))
            Assert.True(keys.Contains(c.Icon), $"{c.Id}: falta {c.Icon} en Theme.xaml");
    }

    [Fact]
    public void Punto_y_cruce_no_se_parecen()
    {
        // Antes, Punto era una X y Cruce una X con un círculo: se confundían en la barra.
        var xaml = ThemeXaml();
        string Path(string key) => Regex.Match(xaml, $"<Geometry x:Key=\"{key}\">([^<]*)</Geometry>").Groups[1].Value;
        Assert.NotEqual("M7,7 L17,17 M17,7 L7,17", Path("IconPoint"));
        Assert.All(new[] { "IconPoint", "IconPointOnLine", "IconMove", "IconIntersection" }, k => Assert.False(string.IsNullOrEmpty(Path(k)), k));
        Assert.Equal(4, new[] { "IconPoint", "IconPointOnLine", "IconMove", "IconIntersection" }.Select(Path).Distinct().Count());
    }

    [Theory]
    [InlineData("importDxf")]
    [InlineData("digitize")]
    [InlineData("exportDxf")]
    [InlineData("printScale")]
    [InlineData("exportPlt")]
    public void Archivo_tiene_iconos(string id) => Assert.StartsWith("Icon", CommandCatalog.Find(id)!.Icon);
}
