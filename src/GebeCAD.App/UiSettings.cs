using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using GebeCAD.Core.IO;
using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Categoría de tendido de antes de la 0.52: capas y largo máximos para un tipo de tejido. Ahora son telas guardadas, con todo lo suyo.</summary>
internal sealed class MarkerCategory
{
    public string Name { get; set; } = "";
    public int? MaxPlies { get; set; }
    public double? MaxSpreadMm { get; set; }
}

/// <summary>Ajustes de GEBECAD que se recuerdan entre sesiones (solo en este ordenador).</summary>
internal sealed class UiSettings
{
    // Interfaz
    public bool RailCollapsed { get; set; }

    /// <summary>Apariencia: como Windows, clara u oscura (0.25).</summary>
    public GebeCAD.Core.Ui.AppTheme Theme { get; set; } = GebeCAD.Core.Ui.AppTheme.System;

    /// <summary>Color de acento (0.26): «Azul», «Verde»… o «Como Windows».</summary>
    public string Accent { get; set; } = GebeCAD.Core.Ui.ThemePalette.DefaultAccent;

    /// <summary>Secciones plegadas de la barra izquierda (0.25).</summary>
    public string[] CollapsedSections { get; set; } = [];

    /// <summary>Versión del diseño con la que se guardaron estos ajustes (0.25: sin nombres de punto de serie).</summary>
    public int DesignVersion { get; set; }

    /// <summary>Identificadores de la barra rápida; null = la de serie.</summary>
    public string[]? QuickBar { get; set; }

    /// <summary>Forma del menú de arriba (0.33): pestañas con tres filas o menús que se despliegan.</summary>
    public GebeCAD.Core.Ui.MenuStyle MenuStyle { get; set; } = GebeCAD.Core.Ui.MenuStyle.Tabs;

    /// <summary>Últimas herramientas usadas (0.33); null = ninguna todavía.</summary>
    public string[]? RecentTools { get; set; }

    /// <summary>Última pestaña elegida en la cinta.</summary>
    public string? RibbonTab { get; set; }

    /// <summary>Proyectos abiertos o guardados hace poco, el más reciente primero.</summary>
    public string[]? RecentFiles { get; set; }

    /// <summary>Carpeta de los patrones (0.39), la que enseña «Mis patrones»; null = todavía sin elegir.</summary>
    public string? PatternFolder { get; set; }

    /// <summary>«Mis patrones» como lista, sin dibujos.</summary>
    public bool LibraryAsList { get; set; }

    /// <summary>Moneda del costo (0.40); null = la de Windows.</summary>
    public string? Currency { get; set; }

    /// <summary>Lo último elegido en «Imprimir y plotter» (0.41); null = lo de serie.</summary>
    public GebeCAD.Core.Output.PiecePlot? PiecePlot { get; set; }
    public GebeCAD.Core.Output.MarkerPlot? MarkerPlot { get; set; }
    public PlotPaper? PlotPaper { get; set; }

    // Medidas
    public string Unit { get; set; } = "cm";

    // Dibujo
    public bool ShowGrid { get; set; } = true;

    /// <summary>Cada cuánto va la rejilla (0.49), y si los puntos nuevos caen en sus cruces.</summary>
    public double GridStepMm { get; set; } = 10;
    public bool SnapToGrid { get; set; }

    /// <summary>Regla en centímetros en los bordes del dibujo (0.49).</summary>
    public bool ShowRulers { get; set; } = true;

    /// <summary>Escalado del punto: ver el total de cada talla desde la base en vez de salto a salto.</summary>
    public bool GradeTotals { get; set; }
    public bool ShowPointNames { get; set; }
    public bool SnapToPoints { get; set; } = true;

    /// <summary>Con qué se rellenan las piezas, y los colores elegidos (0.54): de cada talla por su nombre y de cada número de piquete.</summary>
    public GebeCAD.Core.Ui.PieceFillMode PieceFill { get; set; }
    public Dictionary<string, string> SizeColors { get; set; } = [];
    public Dictionary<int, string> NotchColors { get; set; } = [];

    /// <summary>A cuántos píxeles atrae el imán a los puntos (0.54).</summary>
    public int SnapPx { get; set; } = 8;

    /// <summary>Frases hechas para los textos (0.54); null = las de serie.</summary>
    public string[]? Phrases { get; set; }

    [JsonIgnore]
    public IReadOnlyList<string> TextPhrases => Phrases ?? PhrasesWindow.Usual;

    // Proyectos nuevos
    public double DefaultSeamMm { get; set; } = PieceEntity.DefaultSeamMm;
    public string[] DefaultSizes { get; set; } = [.. SizeTable.Default.Names];
    public int DefaultBaseIndex { get; set; } = SizeTable.Default.BaseIndex;

    /// <summary>Tabla de piquetes de los proyectos nuevos (0.29); null = la de serie.</summary>
    public string[]? NotchTable { get; set; }

    /// <summary>Tabla de costuras de los proyectos nuevos (0.31); null = vacía.</summary>
    public string[]? SeamTable { get; set; }

    [JsonIgnore]
    public IReadOnlyList<SeamRow> DefaultSeamTable => SeamRow.Parse(SeamTable);

    [JsonIgnore]
    public IReadOnlyList<NotchType> DefaultNotchTypes => NotchType.Parse(NotchTable);

    // Seguridad del trabajo
    /// <summary>Minutos entre copias de recuperación; 0 = desactivado.</summary>
    public int AutosaveMinutes { get; set; } = 5;

    /// <summary>Telas guardadas (0.52): cómo se tiende cada una, lo que deja y sus límites.</summary>
    public StoredFabric[] Fabrics { get; set; } = [];

    /// <summary>Las de antes (0.21), que solo llevaban capas y largo: al abrir pasan a <see cref="Fabrics"/>.</summary>
    public MarkerCategory[]? MarkerCategories { get; set; }

    // Actualizaciones (desactivado por defecto: nunca se conecta sin que el usuario lo pida)
    public bool CheckUpdatesOnStart { get; set; }

    [JsonIgnore]
    public SizeTable DefaultSizeTable =>
        SizeTable.Validate(DefaultSizes, DefaultBaseIndex) is null ? new SizeTable(DefaultSizes, DefaultBaseIndex) : SizeTable.Default;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GebeCAD", "ajustes.json");

    public static UiSettings Load()
    {
        try
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Length > 1024 * 1024) return new UiSettings().Normalized();
            return (JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath)) ?? new UiSettings()).Normalized();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UiSettings();
        }
    }

    /// <summary>Corrige valores fuera de rango (por ejemplo si alguien edita el archivo a mano).</summary>
    public UiSettings Normalized()
    {
        if (Unit is not ("cm" or "mm")) Unit = "cm";
        Fabrics = StoredFabrics.Clean([.. Fabrics ?? [], .. (MarkerCategories ?? []).Where(c => c?.Name is { Length: > 0 }).Select(c => new StoredFabric
        {
            Name = c.Name, OnlyLimits = true, Settings = MarkerSettings.Default with { MaxPlies = c.MaxPlies, MaxSpreadMm = c.MaxSpreadMm },
        })]);
        MarkerCategories = null;
        if (PieceEntity.ValidateSeam(DefaultSeamMm) is not null) DefaultSeamMm = PieceEntity.DefaultSeamMm;
        if (DefaultSizes is null || SizeTable.Validate(DefaultSizes, DefaultBaseIndex) is not null)
        {
            DefaultSizes = [.. SizeTable.Default.Names];
            DefaultBaseIndex = SizeTable.Default.BaseIndex;
        }
        AutosaveMinutes = Math.Clamp(AutosaveMinutes, 0, 60);
        if (!(GridStepMm is >= 1 and <= 1000)) GridStepMm = 10;
        if (!Enum.IsDefined(PieceFill)) PieceFill = GebeCAD.Core.Ui.PieceFillMode.None;
        SizeColors = (SizeColors ?? []).Where(x => GebeCAD.Core.Ui.PieceColors.Clean(x.Value) is not null).ToDictionary(x => x.Key, x => x.Value);
        NotchColors = (NotchColors ?? []).Where(x => GebeCAD.Core.Ui.PieceColors.Clean(x.Value) is not null).ToDictionary(x => x.Key, x => x.Value);
        SnapPx = Math.Clamp(SnapPx, 3, 40);
        Phrases = Phrases?.Where(p => p is { Length: > 0 and <= PieceEntity.MaxTextLength }).Take(PhrasesWindow.Max).ToArray();
        if (!Enum.IsDefined(Theme)) Theme = GebeCAD.Core.Ui.AppTheme.System;
        if (Accent is null || !GebeCAD.Core.Ui.ThemePalette.AccentNames.Contains(Accent)) Accent = GebeCAD.Core.Ui.ThemePalette.DefaultAccent;
        CollapsedSections ??= [];
        if (DesignVersion < 25)
        {
            // Rediseño 0.25: como en la imagen, los puntos sin su nombre (se encienden en Ver).
            ShowPointNames = false;
            RailCollapsed = false;
            DesignVersion = 25;
        }
        if (QuickBar is not null) QuickBar = GebeCAD.Core.Ui.QuickBar.Normalize(QuickBar);
        if (!Enum.IsDefined(MenuStyle)) MenuStyle = GebeCAD.Core.Ui.MenuStyle.Tabs;
        if (RecentTools is not null) RecentTools = GebeCAD.Core.Ui.RecentTools.Normalize(RecentTools);
        if (RibbonTab is not null && GebeCAD.Core.Ui.MenuLayout.Of(GebeCAD.Core.Ui.MenuStyle.Tabs).All(t => t.Name != RibbonTab)) RibbonTab = null;
        RecentFiles = GebeCAD.Core.Ui.RecentFiles.Remove(RecentFiles, "").Take(GebeCAD.Core.Ui.RecentFiles.Max).ToArray();
        Currency = Currency?.Trim() is { Length: > 0 and <= 8 } currency && !currency.Any(char.IsControl) ? currency : null;
        if (string.IsNullOrWhiteSpace(PatternFolder)) PatternFolder = null;
        PiecePlot = PiecePlot?.Normalized();
        MarkerPlot = MarkerPlot?.Normalized();
        if (PlotPaper is not null && PlotPaper.Sheets.All(p => p.Name != PlotPaper.Sheet)) PlotPaper = null;
        return this;
    }

    public UiSettings Clone() => (UiSettings)MemberwiseClone();

    /// <summary>Guardados que se hacen por detrás, sin parar la ventana.</summary>
    internal static readonly BackgroundWriter Background = new(e => ErrorLog.Write(e));

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Guarda los ajustes. Se escriben por detrás: antes, cada cambio de herramienta esperaba al disco.</summary>
    public void Save()
    {
        var text = JsonSerializer.Serialize(this, Indented);
        Background.Enqueue("ajustes", () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFileWriter.WriteAllText(FilePath, text);
        });
    }
}
