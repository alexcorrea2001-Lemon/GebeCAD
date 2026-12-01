using System.Text.Json;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.IO;

/// <summary>Copia de recuperación que dejó otra sesión (por ejemplo, tras un cierre inesperado).</summary>
public sealed record RecoveryEntry(string SessionId, string? OriginalPath, DateTime SavedAtUtc, string GbcPath, string MetaPath);

/// <summary>
/// Guardado automático de recuperación: cada sesión escribe su copia en una carpeta propia del
/// usuario y la borra al cerrar bien. Las copias que quedan son de sesiones que se cerraron mal.
/// </summary>
public sealed class RecoveryStore(string directory, string sessionId)
{
    private sealed record Meta(string? OriginalPath, DateTime SavedAtUtc);

    private string OwnGbc => Path.Combine(directory, sessionId + ".gbc");
    private string OwnMeta => Path.Combine(directory, sessionId + ".json");

    public void Write(PatternDocument doc, string? originalPath)
    {
        Directory.CreateDirectory(directory);
        GbcSerializer.Save(doc, OwnGbc);
        AtomicFileWriter.WriteAllText(OwnMeta, JsonSerializer.Serialize(new Meta(originalPath, DateTime.UtcNow)));
        DeleteQuietly(OwnGbc + ".bak");
        DeleteQuietly(OwnMeta + ".bak");
    }

    /// <summary>Borra la copia de esta sesión (al guardar o al cerrar bien).</summary>
    public void Clear()
    {
        DeleteQuietly(OwnGbc);
        DeleteQuietly(OwnMeta);
    }

    public IReadOnlyList<RecoveryEntry> FindOrphans()
    {
        if (!Directory.Exists(directory)) return [];
        var found = new List<RecoveryEntry>();
        foreach (var metaPath in Directory.EnumerateFiles(directory, "*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(metaPath);
            var gbc = Path.Combine(directory, id + ".gbc");
            if (id == sessionId || !File.Exists(gbc)) continue;
            try
            {
                if (new FileInfo(metaPath).Length > 64 * 1024) continue;
                var meta = JsonSerializer.Deserialize<Meta>(File.ReadAllText(metaPath));
                if (meta is not null) found.Add(new RecoveryEntry(id, meta.OriginalPath, meta.SavedAtUtc, gbc, metaPath));
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
            }
        }
        return found.OrderByDescending(e => e.SavedAtUtc).ToArray();
    }

    public PatternDocument Read(RecoveryEntry entry) => GbcSerializer.Load(entry.GbcPath);

    public void Discard(RecoveryEntry entry)
    {
        DeleteQuietly(entry.GbcPath);
        DeleteQuietly(entry.MetaPath);
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
