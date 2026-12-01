using System.IO.Compression;
using GebeCAD.Core.IO;

namespace GebeCAD.Core.Update;

/// <summary>
/// Instala una versión ya verificada: extrae solo versions/&lt;v&gt;/ del zip en una carpeta
/// nueva y después cambia current.txt. Si algo falla, la versión activa no cambia.
/// </summary>
public static class UpdateInstaller
{
    private const long MaxUncompressedBytes = 2L * 1024 * 1024 * 1024;

    public static void Install(InstallLayout layout, string zipPath, AppVersion expected)
    {
        var current = layout.ReadCurrent();
        if (current is { } c && expected <= c)
            throw new InvalidOperationException($"La versión {expected} no es más nueva que la instalada ({c}).");

        var dest = layout.VersionDir(expected);
        var partial = dest + ".partial";
        DeleteDirectory(partial);
        DeleteDirectory(dest);

        try
        {
            Extract(zipPath, $"versions/{expected}/", partial);
            if (!File.Exists(Path.Combine(partial, InstallLayout.AppExeName)))
                throw new InvalidDataException($"El paquete no contiene {InstallLayout.AppExeName} para la versión {expected}.");
            Directory.Move(partial, dest);
        }
        catch
        {
            DeleteDirectory(partial);
            throw;
        }

        if (current is { } prev) AtomicFileWriter.WriteAllText(layout.PreviousFile, prev.ToString());
        AtomicFileWriter.WriteAllText(layout.CurrentFile, expected.ToString());
        RemoveOldVersions(layout, keep: [expected, current]);
    }

    private static void Extract(string zipPath, string prefix, string destination)
    {
        var destFull = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(destFull);
        using var zip = ZipFile.OpenRead(zipPath);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var relative = name[prefix.Length..];
            if (relative.Length == 0) continue;

            if (Path.IsPathRooted(relative) || relative.Contains(':'))
                throw new InvalidDataException($"Ruta no permitida en el paquete: {entry.FullName}");
            var target = Path.GetFullPath(Path.Combine(destFull, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Ruta no permitida en el paquete: {entry.FullName}");

            if (name.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            total += entry.Length;
            if (total > MaxUncompressedBytes) throw new InvalidDataException("El paquete es demasiado grande.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: false);
        }
    }

    private static void RemoveOldVersions(InstallLayout layout, AppVersion?[] keep)
    {
        if (!Directory.Exists(layout.VersionsDir)) return;
        foreach (var dir in Directory.GetDirectories(layout.VersionsDir))
        {
            if (!AppVersion.TryParse(Path.GetFileName(dir), out var v) || keep.Contains(v)) continue;
            try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* se reintenta en la próxima */ }
        }
    }

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, true);
    }
}
