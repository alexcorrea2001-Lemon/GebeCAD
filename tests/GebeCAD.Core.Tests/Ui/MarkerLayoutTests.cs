using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>La barra de la marcada repartida en pestañas (0.51): cada orden en su sitio y sin apretar.</summary>
public class MarkerLayoutTests
{
    private static IEnumerable<MarkerItem> Items => MarkerLayout.Tabs.SelectMany(t => t.Groups).SelectMany(g => g.Items);

    [Fact]
    public void Todas_las_ordenes_estan_y_una_sola_vez()
    {
        var ids = Items.SelectMany(i => i.Ids).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Empty(MarkerCatalog.All.Select(c => c.Id).Except(ids));
        Assert.All(ids, id => Assert.NotNull(MarkerCatalog.Find(id) ?? CommandCatalog.Find(id)));
    }

    [Fact]
    public void Cada_pestana_lleva_pocas_cosas()
    {
        Assert.InRange(MarkerLayout.Tabs.Count, 2, 4);
        Assert.All(MarkerLayout.Tabs, t =>
        {
            Assert.InRange(t.Groups.Count, 2, 5);
            Assert.InRange(t.Groups.Sum(g => g.Items.Count), 5, 18);
        });
        // Arrimar lleva las teclas, las casillas y compactar, todo junto.
        Assert.Contains(MarkerLayout.Tabs[0].Groups, g => g.Items.Any(i => i.Kind == MarkerItemKind.Slides) && g.Items.Any(i => i.Kind == MarkerItemKind.Leave));
    }

    [Fact]
    public void Los_desplegables_dicen_que_son()
    {
        Assert.All(Items.Where(i => i.Kind == MarkerItemKind.Menu), i =>
        {
            Assert.True(i.Ids.Count > 1 && i.Name.Length > 0 && i.Icon.StartsWith("Icon", StringComparison.Ordinal) && i.Tip.Length > 10);
        });
    }

    [Fact]
    public void Cada_orden_sabe_en_que_pestana_esta() =>
        Assert.Equal(("Colocar", "Toda la marcada", null), (MarkerLayout.TabOf("mkAuto"), MarkerLayout.TabOf("mkGuideFree"), MarkerLayout.TabOf("nada")));
}
