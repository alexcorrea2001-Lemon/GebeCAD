using System.IO;

namespace GebeCAD.App;

/// <summary>Registro local de errores. Nunca se envía a ningún sitio.</summary>
internal static class ErrorLog
{
    public static string Directory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GebeCAD", "logs");

    public static string? Write(Exception? ex)
    {
        if (ex is null) return null;
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var path = Path.Combine(Directory, $"errores-{DateTime.Now:yyyyMMdd}.log");
            File.AppendAllText(path, $"[{DateTime.Now:O}] GEBECAD {App.CurrentVersion}\n{ex}\n\n");
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
