namespace GebeCAD.Core.Ui;

/// <summary>Texto de una combinación de teclas, igual que se escribe en el catálogo («Ctrl+F9», «Alt+7»).</summary>
public static class Shortcut
{
    public static string Format(bool ctrl, bool shift, bool alt, string key)
    {
        var parts = new List<string>(4);
        if (ctrl) parts.Add("Ctrl");
        if (shift) parts.Add("Mayús");
        if (alt) parts.Add("Alt");
        parts.Add(key);
        return string.Join("+", parts);
    }

    /// <summary>Teclas del comando para mostrar («U · Ctrl+F9»), o null si no tiene.</summary>
    public static string? Of(UiCommand command) =>
        (command.Key, command.AltKey) switch
        {
            (null, null) => null,
            ({ } k, null) => k,
            (null, { } a) => a,
            ({ } k, { } a) => $"{k} · {a}",
        };

    /// <summary>
    /// Cada tecla en su caja (0.26): «L · Alt+7» → [L] y [Alt, 7]. Las alternativas van separadas por « · »; una tecla
    /// que es el propio «+» se respeta.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Keycaps(string keys) =>
        keys.Split(" · ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Caps).ToArray();

    private static IReadOnlyList<string> Caps(string combo)
    {
        if (combo == "+") return ["+"];
        var parts = combo.Split('+').ToList();
        // «Ctrl++»: las dos últimas partes vacías son la tecla «+».
        if (parts.Count >= 2 && parts[^1].Length == 0)
        {
            parts.RemoveAt(parts.Count - 1);
            parts[^1] = "+";
        }
        return parts.Where(p => p.Length > 0).ToArray();
    }
}

/// <summary>Lista de la ventana de atajos (0.26): por pestaña, más el ratón; con buscador por nombre o por tecla.</summary>
public static class ShortcutList
{
    /// <summary>Un renglón: sección (pestaña o «Ratón»), qué hace y con qué teclas o botones.</summary>
    public readonly record struct Row(string Section, string Name, string Keys);

    private static readonly (string Keys, string What)[] Mouse =
    [
        ("Clic izquierdo", "Elegir o marcar"),
        ("Intro o doble clic", "Terminar lo que estás dibujando"),
        ("Clic derecho", "Menú: aceptar, cancelar, situar el punto (medio, cruce…) y tipo de tramo"),
        ("Izquierdo y derecho a la vez, o Tab", "Escribir valores exactos junto al cursor"),
        ("Esc", "Cancelar lo que esté a medias; si no hay nada, salir de la herramienta"),
        ("F2", "Saltar del dibujo a los valores de la herramienta, y volver"),
        ("F10 · Ctrl+1 · Ctrl+2", "Cambiar entre Patrón y Marcada"),
        ("Rueda", "Zoom (acercar y alejar)"),
        ("Botón central o Espacio y arrastrar", "Mover la vista"),
        ("Mayús al dibujar o arrastrar", "Ángulos de 45° o solo horizontal y vertical"),
    ];

    private static readonly (string Keys, string What)[] MarkerMouse =
    [
        ("Flechas", "Mover poco a poco lo elegido (con Mayús, diez veces más)"),
        ("Mayús", "Con clic: añadir o quitar una pieza de lo elegido"),
    ];

    public static IReadOnlyList<Row> Rows(string? query)
    {
        var rows = new List<Row>();
        foreach (var tab in MenuLayout.Names)
            foreach (var c in CommandCatalog.All.Where(c => MenuLayout.TabOf(c.Id) == tab))
                if (Shortcut.Of(c) is { } keys) rows.Add(new Row(tab, c.Name, keys));
        foreach (var c in MarkerCatalog.All)
            if (Shortcut.Of(c) is { } keys) rows.Add(new Row(MarkerCatalog.Tab, c.Name, keys));
        rows.AddRange(MarkerMouse.Select(m => new Row(MarkerCatalog.Tab, m.What, m.Keys)));
        rows.AddRange(Mouse.Select(m => new Row("Ratón", m.What, m.Keys)));
        var words = CommandSearch.Normalize(query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return rows;
        return rows.Where(r =>
        {
            var text = CommandSearch.Normalize($"{r.Name} {r.Keys} {r.Section}");
            return words.All(w => text.Contains(w, StringComparison.Ordinal));
        }).ToArray();
    }
}
