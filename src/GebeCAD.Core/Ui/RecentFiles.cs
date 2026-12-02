namespace GebeCAD.Core.Ui;

/// <summary>Archivos recientes: el último abierto o guardado primero, sin repetir, como mucho <see cref="Max"/>.</summary>
public static class RecentFiles
{
    public const int Max = 8;

    public static string[] Add(IEnumerable<string>? list, string path)
    {
        var rest = Clean(list).Where(p => !Same(p, path));
        return string.IsNullOrWhiteSpace(path) ? Clean(list).Take(Max).ToArray() : [.. new[] { path }.Concat(rest).Take(Max)];
    }

    public static string[] Remove(IEnumerable<string>? list, string path) => Clean(list).Where(p => !Same(p, path)).ToArray();

    private static IEnumerable<string> Clean(IEnumerable<string>? list) =>
        (list ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase);

    // Las rutas de Windows no distinguen mayúsculas.
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
