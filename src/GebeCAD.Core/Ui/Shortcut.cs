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
}
