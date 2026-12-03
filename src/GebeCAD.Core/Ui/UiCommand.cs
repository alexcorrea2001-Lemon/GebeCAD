namespace GebeCAD.Core.Ui;

public enum UiCommandKind
{
    /// <summary>Activa una herramienta del lienzo.</summary>
    Tool,

    /// <summary>Hace algo al momento (guardar, deshacer…).</summary>
    Action,

    /// <summary>Enciende o apaga algo (ver tallas, rejilla…).</summary>
    Toggle,
}

/// <summary>
/// Un comando de la interfaz. <see cref="Key"/> es el texto de la tecla tal como se muestra («M», «Ctrl+Z»).
/// <see cref="Icon"/> es el nombre de un icono de trazo («IconLine») o un carácter de la fuente de símbolos.
/// </summary>
public sealed record UiCommand(
    string Id, string Name, string Tab, string Group, string? Key, string Icon,
    string Keywords, string Description, UiCommandKind Kind)
{
    /// <summary>Segunda tecla (las combinaciones de AccuMark: «Ctrl+F9», «Alt+7»…), o null.</summary>
    public string? AltKey { get; init; }
}
