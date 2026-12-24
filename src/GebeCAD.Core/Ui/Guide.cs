namespace GebeCAD.Core.Ui;

/// <summary>Textos de la guía del paso que se muestra encima del lienzo.</summary>
public static class Guide
{
    /// <summary>
    /// Paso actual a partir de la ayuda de la herramienta, sin el prefijo con su nombre
    /// («Paralela: haz clic…» → «Haz clic…»). Si el texto no empieza por un nombre, se deja igual.
    /// </summary>
    public static string StepOf(string hint)
    {
        var colon = hint.IndexOf(": ", StringComparison.Ordinal);
        if (colon <= 0 || colon > 25 || hint[..colon].Contains('.')) return hint;
        var rest = hint[(colon + 2)..];
        return rest.Length == 0 ? hint : char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    /// <summary>Leyenda del ratón y el teclado, solo con lo que sirve en la herramienta actual.</summary>
    /// <param name="tool">Hay una herramienta en uso: Esc cancela lo que esté a medias y, si no hay nada, sale de ella (0.52.1).</param>
    public static string Legend(bool finish, bool popup, bool tool = true)
    {
        var parts = new List<string>(4);
        if (finish) parts.Add("Intro: terminar");
        parts.Add("Clic derecho: menú");
        if (popup) parts.Add("Izq.+Der. o Tab: valores exactos");
        parts.Add(tool ? "Esc: cancelar o salir" : "Esc: no elegir nada");
        return string.Join(" · ", parts);
    }
}
