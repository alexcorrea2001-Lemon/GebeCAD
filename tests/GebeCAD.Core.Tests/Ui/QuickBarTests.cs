using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class QuickBarTests
{
    [Fact]
    public void Normalize_Null_GivesDefault() => Assert.Equal(CommandCatalog.DefaultQuickBar, QuickBar.Normalize(null));

    [Fact]
    public void Normalize_DropsUnknownAndRepeated() => Assert.Equal(["select"], QuickBar.Normalize(["select", "noExiste", "select"]));

    [Fact]
    public void Normalize_KeepsAnExplicitEmptyBar() => Assert.Empty(QuickBar.Normalize([]));

    [Fact]
    public void Add_GoesAtTheEnd_WithoutRepeating()
    {
        Assert.Equal(["select", "seam"], QuickBar.Add(["select"], "seam"));
        Assert.Equal(["select", "seam"], QuickBar.Add(["select", "seam"], "seam"));
    }

    [Fact]
    public void Add_IgnoresUnknown() => Assert.Equal(["select"], QuickBar.Add(["select"], "noExiste"));

    [Fact]
    public void Remove_TakesItOut() => Assert.Equal(["select"], QuickBar.Remove(["select", "measure"], "measure"));

    [Fact]
    public void Move_StaysInsideTheBar()
    {
        string[] bar = ["a", "b", "c"];
        Assert.Equal(["b", "a", "c"], QuickBar.Move(bar, "b", -1));
        Assert.Equal(["a", "b", "c"], QuickBar.Move(bar, "a", -1));
        Assert.Equal(["a", "b", "c"], QuickBar.Move(bar, "c", 1));
        Assert.Equal(["a", "c", "b"], QuickBar.Move(bar, "b", 1));
        Assert.Equal(["a", "b", "c"], QuickBar.Move(bar, "z", 1));
    }

    /// <summary>0.26 nota 1: el buscador de «Personalizar» ignora tildes y mayúsculas y busca también por palabras clave.</summary>
    [Fact]
    public void Filtrar_sin_tildes_y_por_palabra_clave()
    {
        Assert.Contains(QuickBar.Filter("linea"), c => c.Id == "line");
        Assert.Contains(QuickBar.Filter("LÍNEA"), c => c.Id == "line");
        Assert.Contains(QuickBar.Filter("costura"), c => c.Id == "seam");
        Assert.All(new[] { "dart", "adjustDart", "dartFromMarks", "dartCap" }, id => Assert.Contains(QuickBar.Filter("pinza"), c => c.Id == id));
        Assert.Equal(CommandCatalog.All.Count, QuickBar.Filter("  ").Count);
        Assert.Empty(QuickBar.Filter("zzzz"));
    }

    [Fact]
    public void Lo_que_se_puede_anadir_no_esta_ya_en_la_barra()
    {
        var available = QuickBar.Available(["select", "line"], "");
        Assert.DoesNotContain(available, c => c.Id is "select" or "line");
        Assert.Equal(CommandCatalog.All.Count - 2, available.Count);
        Assert.Equal(["curve"], QuickBar.Available(["select"], "curva sisa").Select(c => c.Id).Take(1));
    }
}
