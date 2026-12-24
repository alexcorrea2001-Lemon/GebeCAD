namespace GebeCAD.Core.Ui;

/// <summary>Qué clase de botón o casilla es, en la barra de la marcada.</summary>
public enum MarkerItemKind
{
    /// <summary>Botón grande: el dibujo arriba y el nombre debajo.</summary>
    Big,

    /// <summary>Botón de una fila: el dibujo y el nombre al lado.</summary>
    Small,

    /// <summary>Botón de una fila que abre unas cuantas órdenes parecidas.</summary>
    Menu,

    /// <summary>Las nueve teclas de arrimar.</summary>
    Slides,

    /// <summary>Casilla: lo que se deja al arrimar.</summary>
    Leave,

    /// <summary>Casilla: lo que mueve cada flecha.</summary>
    Step,

    /// <summary>Inclinar a un lado y a otro, con los grados.</summary>
    Tilt,
}

/// <summary>Algo de la barra de la marcada, con las órdenes que hace.</summary>
public sealed record MarkerItem(MarkerItemKind Kind, params IReadOnlyList<string> Ids)
{
    /// <summary>En los desplegables, cómo se llama, su dibujo y para qué es.</summary>
    public string Name { get; init; } = "";

    public string Icon { get; init; } = "";
    public string Tip { get; init; } = "";
}

public sealed record MarkerGroup(string Name, IReadOnlyList<MarkerItem> Items);

public sealed record MarkerTab(string Name, IReadOnlyList<MarkerGroup> Groups);

/// <summary>
/// Cómo se reparten las órdenes en la barra de la marcada (0.51). Eran más de cuarenta en una sola franja; en tres pestañas caben con su nombre y sin
/// apretar: lo de ir colocando, lo que se le hace a la pieza elegida y lo que afecta a la marcada entera.
/// </summary>
public static class MarkerLayout
{
    private static MarkerItem Big(string id) => new(MarkerItemKind.Big, id);

    private static MarkerItem Small(string id) => new(MarkerItemKind.Small, id);

    private static MarkerItem Menu(string name, string icon, string tip, params string[] ids) => new(MarkerItemKind.Menu, ids) { Name = name, Icon = icon, Tip = tip };

    public static IReadOnlyList<MarkerTab> Tabs { get; } =
    [
        new("Colocar",
        [
            new("Bajar a la tela", [Big("mkAuto"), Big("mkGarment"), Big("mkAllDown")]),
            new("Arrimar", [new(MarkerItemKind.Slides, [.. MarkerCatalog.Slides.Select(s => s.Id)]), Small("mkSlideOnDrop"), new(MarkerItemKind.Leave), new(MarkerItemKind.Step), Big("mkCompact")]),
            new("Girar", [Small("mkHalf"), Small("mkFlip"), Small("mkStraight"), Small("mkLeft90"), Small("mkRight90"), new(MarkerItemKind.Tilt, "mkTiltLeft", "mkTiltRight")]),
            new("Elegir y quitar", [Small("mkAll"), Small("mkRightOf"), Small("mkTray")]),
        ]),
        new("Pieza elegida",
        [
            new("Varias a la vez", [Big("mkGroup"), Big("mkUngroup")]),
            new("Alinear", [Small("mkAlignTop"), Small("mkAlignBottom"), Small("mkAlignLeft"), Small("mkAlignRight")]),
            new("Cambiarla solo en esta tela", [Big("mkFold"), Big("mkSplit"), Big("mkJoin"), Big("mkRetouch"), Big("mkSides")]),
        ]),
        new("Toda la marcada",
        [
            new("Qué se corta", [Big("mkModels"), Big("mkFabric")]),
            new("Marcas en la tela", [Menu("Línea de guía", "IconGuideAcross", "Pone una línea en la que paran las piezas al arrimarlas", "mkGuideAcross", "mkGuideAlong", "mkGuideFree"), Small("mkFlaw"), Small("mkOverride")]),
            new("Cambiarla entera", [Menu("Dar la vuelta", "IconMirrorEnds", "Da la vuelta a la marcada entera", "mkMirrorSides", "mkMirrorEnds", "mkMirrorBoth"), Small("mkRepeat"), Small("mkClear"), Small("mkCopy")]),
            new("Ver", [Small("mkMeasure"), Menu("Rótulos", "IconAnnotation", "Qué se lee en cada pieza en la pantalla", "mkLabelsBasic", "mkLabelsPaper", "mkLabelsNone"), Small("mkOnlyMarks")]),
            new("Sacar y costo", [Big("printScale"), Big("productionOrder"), Big("costs")]),
        ]),
    ];

    /// <summary>En qué pestaña está una orden, o null.</summary>
    public static string? TabOf(string id) => Tabs.FirstOrDefault(t => t.Groups.Any(g => g.Items.Any(i => i.Ids.Contains(id))))?.Name;
}
