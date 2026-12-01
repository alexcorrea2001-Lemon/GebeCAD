using System.Text;

namespace GebeCAD.Core.IO;

/// <summary>
/// Escribe un archivo de forma que un corte de luz o un error a mitad nunca deja
/// el original a medias: temporal → volcado a disco → reemplazo. El anterior queda en ".bak".
/// </summary>
public static class AtomicFileWriter
{
    public static void WriteAllText(string path, string content) =>
        WriteAllBytes(path, new UTF8Encoding(false).GetBytes(content));

    public static void WriteAllBytes(string path, byte[] content)
    {
        var full = Path.GetFullPath(path);
        var tmp = full + ".tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(content);
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(full))
                File.Replace(tmp, full, full + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(tmp, full);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* lo importante es el error original */ }
            throw;
        }
    }
}
