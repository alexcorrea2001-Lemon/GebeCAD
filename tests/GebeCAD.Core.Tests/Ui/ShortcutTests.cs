using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

public class ShortcutTests
{
    [Fact]
    public void Formato_en_orden_fijo()
    {
        Assert.Equal("Ctrl+F9", Shortcut.Format(true, false, false, "F9"));
        Assert.Equal("Mayús+F6", Shortcut.Format(false, true, false, "F6"));
        Assert.Equal("Alt+7", Shortcut.Format(false, false, true, "7"));
        Assert.Equal("Ctrl+Mayús+Alt+A", Shortcut.Format(true, true, true, "A"));
    }

    [Fact]
    public void Cada_AltKey_se_puede_formar()
    {
        foreach (var c in CommandCatalog.All.Where(c => c.AltKey is not null))
        {
            var parts = c.AltKey!.Split('+');
            var key = parts[^1];
            Assert.Equal(c.AltKey, Shortcut.Format(parts.Contains("Ctrl"), parts.Contains("Mayús"), parts.Contains("Alt"), key));
        }
    }
}
