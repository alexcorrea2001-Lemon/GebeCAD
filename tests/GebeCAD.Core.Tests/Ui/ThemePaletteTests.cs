using GebeCAD.Core.Ui;

namespace GebeCAD.Core.Tests.Ui;

/// <summary>0.25: colores del modo claro y del oscuro (un solo sitio para los dos), legibles en los dos.</summary>
public class ThemePaletteTests
{
    [Theory]
    [InlineData(AppTheme.Light, false, false)]
    [InlineData(AppTheme.Light, true, false)]
    [InlineData(AppTheme.Dark, false, true)]
    [InlineData(AppTheme.Dark, true, true)]
    [InlineData(AppTheme.System, false, false)]
    [InlineData(AppTheme.System, true, true)]
    public void Como_Windows_sigue_al_sistema(AppTheme theme, bool systemDark, bool dark) =>
        Assert.Equal(dark, ThemePalette.IsDark(theme, systemDark));

    [Fact]
    public void Los_dos_modos_tienen_los_mismos_colores()
    {
        var light = ThemePalette.Ui(false);
        var dark = ThemePalette.Ui(true);
        Assert.Equal(light.Keys.OrderBy(k => k), dark.Keys.OrderBy(k => k));
        Assert.All(new[] { "CardBrush", "TextBrush", "MutedTextBrush", "AccentBrush", "OnAccentBrush", "RailBackBrush", "ChromeBackBrush" },
            k => Assert.Contains(k, light.Keys));
        // El oscuro es de verdad oscuro: el fondo de las tarjetas y de la cinta.
        Assert.True(ThemePalette.Luminance(dark["CardBrush"]) < 0.05);
        Assert.True(ThemePalette.Luminance(dark["ChromeBackBrush"]) < 0.05);
        Assert.True(ThemePalette.Luminance(light["CardBrush"]) > 0.9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Textos_legibles(bool dark)
    {
        var c = ThemePalette.Ui(dark);
        void Readable(string text, string back, double min = 4.5) =>
            Assert.True(ThemePalette.Contrast(c[text], c[back]) >= min, $"{text} sobre {back}: {ThemePalette.Contrast(c[text], c[back]):0.00}");
        foreach (var back in new[] { "CardBrush", "InspectorBackBrush", "ChromeBackBrush", "StatusBackBrush", "PopupBackBrush", "GuideBackBrush" })
        {
            Readable("TextBrush", back);
            Readable("MutedTextBrush", back);
            Readable("NavyBrush", back);
        }
        Readable("RailTextBrush", "RailBackBrush");
        Readable("RailSectionBrush", "RailBackBrush", 3);
        Readable("OnAccentBrush", "AccentBrush");
        Readable("ModeOnTextBrush", "ModeOnBackBrush");
        Readable("AccentTextBrush", "ChromeBackBrush");
        Readable("ErrorBrush", "CardBrush");
        Readable("ErrorBrush", "ErrorBackBrush");
        Readable("OkTextBrush", "OkBackBrush");
        Readable("ResultBrush", "CardBrush");
        Readable("TealBrush", "CardBrush", 3);
        Readable("IconBrush", "ChromeBackBrush");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lienzo_legible(bool dark)
    {
        var c = ThemePalette.Canvas(dark);
        void Visible(uint color, string what, double min = 3) =>
            Assert.True(ThemePalette.Contrast(color, c.Background) >= min, $"{what}: {ThemePalette.Contrast(color, c.Background):0.00}");
        Visible(c.Cut, "contorno");
        Visible(c.Line, "líneas");
        Visible(c.Point, "puntos");
        Visible(c.Sew, "costura", 2);
        Visible(c.Label, "nombres", 4.5);
        Visible(c.PieceLabel, "texto de pieza", 4.5);
        Visible(c.Dimension, "cotas", 4.5);
        Visible(c.Grain, "hilo");
        Visible(c.Hover, "bajo el ratón");
        Visible(c.Selected, "elegido");
        // La cuadrícula se ve, pero suave.
        Assert.InRange(ThemePalette.Contrast(c.GridMajor, c.Background), 1.1, 2.5);
        Assert.Equal(dark, ThemePalette.Luminance(c.Background) < 0.05);
    }

    [Fact]
    public void Contraste_de_blanco_y_negro_es_21() =>
        Assert.Equal(21, ThemePalette.Contrast(0xFFFFFFFF, 0xFF000000), 6);

    [Theory]
    [InlineData("select", "Básico")]
    [InlineData("move", "Básico")]
    [InlineData("point", "Básico")]
    [InlineData("pointOnLine", "Básico")]
    [InlineData("intersection", "Geometría")]
    [InlineData("line", "Geometría")]
    [InlineData("curve", "Geometría")]
    [InlineData("rectangle", "Geometría")]
    [InlineData("parallel", "Geometría")]
    [InlineData("perpendicular", "Geometría")]
    [InlineData("moveParallel", "Geometría")]
    [InlineData("piece", "Patronaje")]
    [InlineData("seam", "Patronaje")]
    [InlineData("notch", "Patronaje")]
    [InlineData("grain", "Patronaje")]
    [InlineData("measure", "Patronaje")]
    [InlineData("copyGrade", "Patronaje")]
    [InlineData("dart", "Patronaje")]
    public void Secciones_de_la_barra_izquierda(string id, string section) =>
        Assert.Equal(section, QuickBar.SectionOf(id));

    [Fact]
    public void Secciones_en_orden_y_con_la_barra_de_serie()
    {
        Assert.Equal(["Básico", "Geometría", "Patronaje"], QuickBar.Sections);
        var grouped = QuickBar.Grouped(CommandCatalog.DefaultQuickBar);
        Assert.Equal(["select", "move", "point", "pointOnLine"], grouped[0].Ids);
        Assert.Equal(CommandCatalog.DefaultQuickBar.Count, grouped.Sum(g => g.Ids.Count));
    }
}
