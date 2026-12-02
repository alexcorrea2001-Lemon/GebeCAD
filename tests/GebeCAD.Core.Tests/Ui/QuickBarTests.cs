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
}
