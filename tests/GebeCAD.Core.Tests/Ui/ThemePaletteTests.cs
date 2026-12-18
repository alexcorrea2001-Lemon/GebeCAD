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

    /// <summary>0.26 nota 2: el modo oscuro es gris carbón neutro, no azul marino.</summary>
    [Fact]
    public void Modo_oscuro_sin_azul_marino()
    {
        var c = ThemePalette.Ui(true);
        static int Tint(uint argb)
        {
            var (r, g, b) = ((int)(argb >> 16) & 0xFF, (int)(argb >> 8) & 0xFF, (int)argb & 0xFF);
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        }
        foreach (var key in new[] { "ChromeBackBrush", "StatusBackBrush", "RailBackBrush", "InspectorBackBrush", "CardBrush", "CardBorderBrush",
                     "PopupBackBrush", "PopupBorderBrush", "GuideBackBrush", "SegmentBackBrush", "HoverBrush", "PressedBrush", "TextBrush", "MutedTextBrush" })
            Assert.True(Tint(c[key]) <= 6, $"{key} tiene tono ({c[key]:X8})");
        var canvas = ThemePalette.Canvas(true);
        foreach (var (name, color) in new[] { ("fondo", canvas.Background), ("rejilla", canvas.GridMinor), ("rejilla gruesa", canvas.GridMajor), ("metro", canvas.GridMetre) })
            Assert.True(Tint(color) <= 6, $"Lienzo {name} tiene tono ({color:X8})");
    }

    public static TheoryData<string, bool> Acentos()
    {
        var data = new TheoryData<string, bool>();
        foreach (var name in ThemePalette.AccentNames)
            foreach (var dark in new[] { false, true })
                data.Add(name, dark);
        return data;
    }

    /// <summary>0.26 nota 9: color de acento a elegir. Con cualquiera, el texto sobre el acento y el acento como texto se leen.</summary>
    [Theory]
    [MemberData(nameof(Acentos))]
    public void Acento_legible(string accent, bool dark)
    {
        var c = ThemePalette.Ui(dark, accent);
        void Readable(string text, string back) =>
            Assert.True(ThemePalette.Contrast(c[text], c[back]) >= 4.5, $"{accent}: {text} sobre {back}: {ThemePalette.Contrast(c[text], c[back]):0.00}");
        Readable("OnAccentBrush", "AccentBrush");
        Readable("OnAccentBrush", "AccentHoverBrush");
        Readable("ModeOnTextBrush", "ModeOnBackBrush");
        Readable("AccentTextBrush", "ChromeBackBrush");
        Readable("AccentTextBrush", "CardBrush");
        Readable("TextBrush", "AccentSoftBrush");
    }

    [Fact]
    public void Seis_acentos_y_como_Windows()
    {
        Assert.Equal(["Como Windows", "Azul", "Verde azulado", "Verde", "Morado", "Naranja", "Grafito"], ThemePalette.AccentNames);
        // Cada uno es distinto, y un nombre desconocido se queda en azul.
        var colors = ThemePalette.AccentNames.Skip(1).Select(n => ThemePalette.Ui(false, n)["AccentBrush"]).ToArray();
        Assert.Equal(colors.Length, colors.Distinct().Count());
        Assert.Equal(ThemePalette.Ui(false, "Azul")["AccentBrush"], ThemePalette.Ui(false, "Rosa fucsia")["AccentBrush"]);
        Assert.Equal(ThemePalette.Ui(false)["AccentBrush"], ThemePalette.Ui(false, "Azul")["AccentBrush"]);
    }

    [Theory]
    [InlineData(0xFFFFD700u)] // amarillo
    [InlineData(0xFFF5F5F5u)] // casi blanco
    [InlineData(0xFF050505u)] // casi negro
    [InlineData(0xFF0078D4u)] // azul de Windows
    [InlineData(0xFF00CC6Au)] // verde claro
    public void Como_Windows_con_cualquier_color_se_lee(uint system)
    {
        foreach (var dark in new[] { false, true })
        {
            var c = ThemePalette.Ui(dark, "Como Windows", system);
            Assert.True(ThemePalette.Contrast(c["OnAccentBrush"], c["AccentBrush"]) >= 4.5, $"{system:X8} {dark}: texto sobre el acento");
            Assert.True(ThemePalette.Contrast(c["OnAccentBrush"], c["AccentHoverBrush"]) >= 4.5, $"{system:X8} {dark}: al pasar el ratón");
            Assert.True(ThemePalette.Contrast(c["AccentTextBrush"], c["CardBrush"]) >= 4.5, $"{system:X8} {dark}: acento como texto");
            Assert.True(ThemePalette.Contrast(c["ModeOnTextBrush"], c["ModeOnBackBrush"]) >= 4.5, $"{system:X8} {dark}: Patrón | Marcada");
        }
        // Sin color de Windows (no se pudo leer): azul.
        Assert.Equal(ThemePalette.Ui(false, "Azul")["AccentBrush"], ThemePalette.Ui(false, "Como Windows", null)["AccentBrush"]);
    }
}
