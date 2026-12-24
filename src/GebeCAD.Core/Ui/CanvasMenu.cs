namespace GebeCAD.Core.Ui;

/// <summary>Qué se está haciendo al pulsar el botón derecho en el lienzo.</summary>
public sealed record CanvasMenuContext
{
    /// <summary>Hay una herramienta en uso (no «Seleccionar»).</summary>
    public bool ToolActive { get; init; }
    public bool PlacesPoints { get; init; }
    public string PointMode { get; init; } = CanvasMenu.Normal;
    public bool DrawsLine { get; init; }

    /// <summary>Puntos ya puestos de la línea que se dibuja.</summary>
    public int LinePoints { get; init; }
    public bool Curve { get; init; }

    /// <summary>Id del tramo obligado («line.horizontal»…), o null.</summary>
    public string? LineLock { get; init; }
    public bool HasSelection { get; init; }
    public bool HasPiece { get; init; }

    /// <summary>Hay un punto o una línea elegidos (sus datos se pueden ver).</summary>
    public bool HasElement { get; init; }
    public bool CanUndo { get; init; }
    public bool CanRedo { get; init; }
}

public readonly record struct CanvasMenuItem(string Id, string Text, string Group, bool Enabled = true, bool Checked = false);

/// <summary>Contenido del menú del botón derecho del lienzo (0.28).</summary>
public static class CanvasMenu
{
    public const string Normal = "point.normal";

    public static IReadOnlyList<CanvasMenuItem> Items(CanvasMenuContext c)
    {
        var items = new List<CanvasMenuItem>();
        void Add(string group, string id, string text, bool enabled = true, bool isChecked = false) =>
            items.Add(new CanvasMenuItem(id, text, group, enabled, isChecked));

        if (!c.ToolActive)
        {
            Add("Historial", "undo", "Deshacer", c.CanUndo);
            Add("Historial", "redo", "Rehacer", c.CanRedo);
            Add("Información", "info", "Ver y cambiar sus datos", c.HasPiece || c.HasElement);
            Add("Pieza", "storePiece", "Enviar pieza al menú", c.HasPiece);
            Add("Pieza", "removePiece", "Quitar pieza", c.HasPiece);
            Add("Selección", "deleteSelection", "Borrar selección", c.HasSelection);
            Add("Selección", "selectAll", "Seleccionar todo");
            Add("Ajustes", "settings", "Ajustes…");
            return items;
        }

        Add("Acción", "ok", "Aceptar");
        // Como en AccuMark: «Cancel» sale de la herramienta sin hacer lo que estuviera a medias.
        Add("Acción", "cancel", "Cancelar y salir");
        if (c.DrawsLine)
        {
            Add("Tramo", "line.straight", "Recta", true, !c.Curve);
            Add("Tramo", "line.curve", "Curva", true, c.Curve);
            Add("Dirección", "line.horizontal", "Horizontal", c.LinePoints >= 1, c.LineLock == "line.horizontal");
            Add("Dirección", "line.vertical", "Vertical", c.LinePoints >= 1, c.LineLock == "line.vertical");
            Add("Dirección", "line.perp", "Perpendicular al último tramo", c.LinePoints >= 2, c.LineLock == "line.perp");
            Add("Dirección", "line.follow", "Seguir el último tramo", c.LinePoints >= 2, c.LineLock == "line.follow");
            Add("Línea", "line.undo", "Borrar el último punto", c.LinePoints >= 1);
            Add("Línea", "line.close", "Cerrar la línea", c.LinePoints >= 3);
            Add("Línea", "line.finish", "Terminar la línea", c.LinePoints >= 2);
        }
        if (c.PlacesPoints)
            foreach (var (id, text) in PointModes)
                Add("Situar el punto", id, text, true, id == c.PointMode);
        Add("Selección", "deleteSelection", "Borrar selección", c.HasSelection);
        Add("Selección", "selectAll", "Seleccionar todo");
        return items;
    }

    private static readonly (string Id, string Text)[] PointModes =
    [
        (Normal, "Normal"),
        ("point.mid", "Punto medio de una línea"),
        ("point.divide", "Dividir una línea en partes iguales…"),
        ("point.step", "Marcas cada cierta distancia…"),
        ("point.cross", "Cruce de dos líneas"),
        ("point.perp", "Por la perpendicular a una línea"),
        ("point.tangent", "Por la tangente a una línea"),
        ("point.from", "A una distancia de un punto o piquete…"),
    ];
}
