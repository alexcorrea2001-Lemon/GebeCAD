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

    /// <summary>Secciones de la barra izquierda (0.25), en orden.</summary>
    public static IReadOnlyList<string> Sections { get; } = ["Básico", "Geometría", "Patronaje"];

    /// <summary>Sección de la barra izquierda donde sale un comando.</summary>
    public static string SectionOf(string id)
    {
        if (id is "select" or "move" or "point" or "pointOnLine") return "Básico";
        if (CommandCatalog.Find(id) is not { } c) return "Básico";
        if (id is "piece" or "trace" || c.Group == "Piquete") return "Patronaje";
        return c.Tab switch
        {
            "Archivo" or "Editar" or "Ver" => "Básico",
            "Crear" or "Modificar" => "Geometría",
            _ => "Patronaje",
        };
    }

    /// <summary>La barra repartida en sus secciones (sin las vacías), conservando el orden de cada una.</summary>
    public static IReadOnlyList<(string Section, IReadOnlyList<string> Ids)> Grouped(IEnumerable<string> bar)
    {
        var list = bar.ToArray();
        return Sections.Select(s => (s, (IReadOnlyList<string>)list.Where(id => SectionOf(id) == s).ToArray())).Where(g => g.Item2.Count > 0).ToArray();
    }
}
