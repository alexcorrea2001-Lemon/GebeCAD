using System.IO;
using System.Text.Json;
using GebeCAD.Core.IO;

namespace GebeCAD.App;

/// <summary>Preferencias de la interfaz que se recuerdan entre sesiones (solo en este ordenador).</summary>
internal sealed class UiSettings
{
    public bool RailCollapsed { get; set; }

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GebeCAD", "ajustes.json");

    public static UiSettings Load()
    {
        try
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Length > 64 * 1024) return new UiSettings();
            return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath)) ?? new UiSettings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UiSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFileWriter.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }
    }
}
