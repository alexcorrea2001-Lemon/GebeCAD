using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.App;

/// <summary>Categoría de tendido: capas y largo máximos para un tipo de tejido.</summary>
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

    /// <summary>Identificadores de la barra rápida; null = la de serie.</summary>
    public string[]? QuickBar { get; set; }

    /// <summary>Última pestaña elegida en la cinta.</summary>
    public string? RibbonTab { get; set; }

    /// <summary>Proyectos abiertos o guardados hace poco, el más reciente primero.</summary>
    public string[]? RecentFiles { get; set; }

    // Medidas
    public string Unit { get; set; } = "cm";

    // Dibujo
    public bool ShowGrid { get; set; } = true;

    /// <summary>Escalado del punto: ver el total de cada talla desde la base en vez de salto a salto.</summary>
    public bool GradeTotals { get; set; }
    public bool ShowPointNames { get; set; } = true;
    public bool SnapToPoints { get; set; } = true;

    // Proyectos nuevos
    public double DefaultSeamMm { get; set; } = PieceEntity.DefaultSeamMm;
    public string[] DefaultSizes { get; set; } = [.. SizeTable.Default.Names];
    public int DefaultBaseIndex { get; set; } = SizeTable.Default.BaseIndex;

    // Seguridad del trabajo
    /// <summary>Minutos entre copias de recuperación; 0 = desactivado.</summary>
    public int AutosaveMinutes { get; set; } = 5;

    /// <summary>Categorías de tendido de la marcada (0.21): nombre, capas máximas y largo máximo (mm). Las pone el taller.</summary>
    public MarkerCategory[] MarkerCategories { get; set; } = [];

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
            if (!info.Exists || info.Length > 64 * 1024) return new UiSettings();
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
        MarkerCategories = (MarkerCategories ?? []).Where(c => c is not null && c.Name.Length > 0).ToArray();
        if (PieceEntity.ValidateSeam(DefaultSeamMm) is not null) DefaultSeamMm = PieceEntity.DefaultSeamMm;
        if (DefaultSizes is null || SizeTable.Validate(DefaultSizes, DefaultBaseIndex) is not null)
        {
            DefaultSizes = [.. SizeTable.Default.Names];
            DefaultBaseIndex = SizeTable.Default.BaseIndex;
        }
        AutosaveMinutes = Math.Clamp(AutosaveMinutes, 0, 60);
        if (QuickBar is not null) QuickBar = GebeCAD.Core.Ui.QuickBar.Normalize(QuickBar);
        if (RibbonTab is not null && (RibbonTab == "Archivo" || !GebeCAD.Core.Ui.CommandCatalog.Tabs.Contains(RibbonTab))) RibbonTab = null;
        RecentFiles = GebeCAD.Core.Ui.RecentFiles.Remove(RecentFiles, "").Take(GebeCAD.Core.Ui.RecentFiles.Max).ToArray();
        return this;
    }

    public UiSettings Clone() => (UiSettings)MemberwiseClone();

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFileWriter.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }
    }
}
