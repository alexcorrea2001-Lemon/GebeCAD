namespace GebeCAD.Core.Ui;

/// <summary>Barra rápida: lista ordenada de identificadores de comandos, sin repetidos ni desconocidos.</summary>
public static class QuickBar
{
    /// <summary>Null (ajustes antiguos) → barra de serie. Quita identificadores desconocidos y repetidos.</summary>
    public static string[] Normalize(IEnumerable<string>? ids) =>
        ids is null ? [.. CommandCatalog.DefaultQuickBar] : ids.Where(id => CommandCatalog.Find(id) is not null).Distinct().ToArray();

    public static string[] Add(string[] bar, string id) =>
        CommandCatalog.Find(id) is null || bar.Contains(id) ? bar : [.. bar, id];

    public static string[] Remove(string[] bar, string id) => bar.Where(x => x != id).ToArray();

    /// <summary>Sube (delta negativo) o baja un comando, sin salirse de la barra.</summary>
    public static string[] Move(string[] bar, string id, int delta)
    {
        var i = Array.IndexOf(bar, id);
        if (i < 0) return bar;
        var j = Math.Clamp(i + delta, 0, bar.Length - 1);
        if (i == j) return bar;
        var list = bar.ToList();
        list.RemoveAt(i);
        list.Insert(j, id);
        return [.. list];
    }
}
