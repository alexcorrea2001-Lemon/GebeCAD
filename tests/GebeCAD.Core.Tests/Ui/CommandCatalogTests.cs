using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class CommandCatalogTests
{
    private static readonly string[] ToolIds =
    [
        "select", "move", "point", "pointOnLine", "intersection", "line", "curve", "rectangle",
        "parallel", "perpendicular", "piece", "seam", "notch", "grain", "measure", "copyGrade",
    ];

    [Fact]
    public void Ids_AreUnique() =>
        Assert.Equal(CommandCatalog.All.Count, CommandCatalog.All.Select(c => c.Id).Distinct().Count());

    [Fact]
    public void Keys_AreUnique()
    {
        var keys = CommandCatalog.All.Where(c => c.Key is not null).Select(c => c.Key!.ToUpperInvariant()).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void EveryCommand_HasKnownTabAndGroup()
    {
        foreach (var c in CommandCatalog.All)
        {
            Assert.Contains(c.Tab, CommandCatalog.Tabs);
            Assert.False(string.IsNullOrWhiteSpace(c.Name), c.Id);
            if (c.Tab == "Archivo") Assert.Equal("", c.Group);
            else Assert.False(string.IsNullOrWhiteSpace(c.Group), c.Id);
        }
    }

    [Fact]
    public void Tabs_AreTheAgreedOnes() =>
        Assert.Equal(["Archivo", "Crear", "Editar", "Modificar", "Avanzado", "Verificar", "Escalado", "Ver"], CommandCatalog.Tabs);

    [Fact]
    public void Rectangle_IsM_And_Move_IsX()
    {
        Assert.Equal("M", CommandCatalog.Find("rectangle")!.Key);
        Assert.Equal("X", CommandCatalog.Find("move")!.Key);
    }

    [Fact]
    public void NoCommand_UsesF2OrF10OrR() =>
        Assert.DoesNotContain(CommandCatalog.All, c => c.Key is "F2" or "F10" or "R");

    [Fact]
    public void ToolIds_MatchTheToolsOfTheWindow()
    {
        Assert.Equal(ToolIds.OrderBy(x => x), CommandCatalog.All.Where(c => c.Kind == UiCommandKind.Tool).Select(c => c.Id).OrderBy(x => x));
    }

    [Fact]
    public void GroupsOf_KeepCatalogOrder() =>
        Assert.Equal(["Punto", "Línea", "Pieza", "Piquete"], CommandCatalog.GroupsOf("Crear"));

    [Fact]
    public void Search_IgnoresCaseAndAccents() => Assert.Equal("line", CommandSearch.Find("linea")[0].Id);

    [Fact]
    public void Search_PrefersNameStart() => Assert.Equal("parallel", CommandSearch.Find("pa")[0].Id);

    [Fact]
    public void Search_FindsByKeyword() => Assert.Contains(CommandSearch.Find("costura"), c => c.Id == "seam");

    [Fact]
    public void Search_Empty_ReturnsFirstN() => Assert.Equal(10, CommandSearch.Find("").Count);

    [Fact]
    public void Search_Nothing_ReturnsEmpty() => Assert.Empty(CommandSearch.Find("zzzz"));

    [Fact]
    public void DefaultQuickBar_OnlyKnownTools()
    {
        Assert.Equal(ToolIds, CommandCatalog.DefaultQuickBar);
        Assert.All(CommandCatalog.DefaultQuickBar, id => Assert.Equal(UiCommandKind.Tool, CommandCatalog.Find(id)!.Kind));
    }

    [Fact]
    public void ShortNames_FitTheQuickBar()
    {
        Assert.All(CommandCatalog.All, c => Assert.InRange(CommandCatalog.ShortName(c.Id).Length, 1, 13));
        Assert.Equal("Margen", CommandCatalog.ShortName("seam"));
        Assert.Equal("Seleccionar", CommandCatalog.ShortName("select"));
    }
}
