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

    /// <summary>0.26 nota 7: cada tecla en su propia caja («Ctrl» «Mayús» «S»), y las alternativas aparte.</summary>
    [Fact]
    public void Teclas_en_cajas()
    {
        Assert.Equal([["Ctrl", "Mayús", "S"]], Shortcut.Keycaps("Ctrl+Mayús+S"));
        Assert.Equal([["L"], ["Alt", "7"]], Shortcut.Keycaps("L · Alt+7"));
        Assert.Equal([["+"]], Shortcut.Keycaps("+"));
        Assert.Equal([["Ctrl", ","]], Shortcut.Keycaps("Ctrl+,"));
        Assert.Equal([["Supr"]], Shortcut.Keycaps("Supr"));
    }

    [Fact]
    public void Lista_de_atajos_con_todas_las_teclas_y_el_raton()
    {
        var all = ShortcutList.Rows("");
        foreach (var c in CommandCatalog.All.Where(c => c.Key is not null || c.AltKey is not null))
            Assert.Contains(all, r => r.Name == c.Name);
        Assert.Contains(all, r => r.Section == "Ratón" && r.Keys.Contains("Esc"));
        Assert.Equal(MenuLayout.Names.Where(t => all.Any(r => r.Section == t)).Append("Marcada").Append("Ratón"), all.Select(r => r.Section).Distinct());
    }

    [Fact]
    public void Buscar_atajos_por_nombre_o_por_tecla()
    {
        Assert.Contains(ShortcutList.Rows("curva"), r => r.Name == "Curva");
        Assert.Contains(ShortcutList.Rows("ctrl+f9"), r => r.Name == "Unir líneas");
        Assert.Contains(ShortcutList.Rows("zoom"), r => r.Section == "Ratón");
        Assert.Empty(ShortcutList.Rows("zzzz"));
    }
}
