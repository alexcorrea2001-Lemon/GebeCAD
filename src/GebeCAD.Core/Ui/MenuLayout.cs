namespace GebeCAD.Core.Ui;

/// <summary>Forma del menú de arriba (0.33): pestañas con tres filas de botones, o menús que se despliegan.</summary>
public enum MenuStyle
{
    Tabs,
    Menus,
}

/// <summary>Grupo de herramientas dentro de una pestaña o de un menú.</summary>
public sealed record MenuGroup(string Name, IReadOnlyList<string> Ids);

/// <summary>Pestaña o menú de arriba.</summary>
public sealed record MenuTab(string Name, IReadOnlyList<MenuGroup> Groups);

/// <summary>
/// Dónde sale cada comando en el menú de arriba. El catálogo dice qué comandos hay; esto, cómo se reparten en cada una de las
/// dos formas. Archivo no está: tiene su propio panel.
/// </summary>
public static class MenuLayout
{
    private static readonly MenuGroup Edit = G("Editar", "select", "delete", "copyPiece", "pastePiece", "undo", "redo");
    private static readonly MenuGroup Info = G("Información", "pointInfo", "lineInfo", "pieceInfo", "copyPointNumbers", "showInfo");
    private static readonly MenuGroup Pleats = G("Pliegues y holgura", "pleat", "gather", "ease", "slash", "fullness");
    private static readonly MenuGroup Several = G("Varias piezas", "reshapeCurve", "armholeSleeve");
    private static readonly MenuGroup Sewn = G("Piezas que se cosen", "baseSleeve", "strip", "fusible");
    private static readonly MenuGroup Specs = G("Medidas de la prenda", "measureTable", "takeMeasure");
    private static readonly MenuGroup NewDarts = G("Pinzas", "dart", "dartFromMarks", "dartFullness", "diamondDart", "dartSeries");
    private static readonly MenuGroup ChangeDarts = G("Cambiar pinzas", "adjustDart", "equalDart", "transferDart", "spreadDart", "combineDart", "foldDart", "copyDart", "dartCap", "removeDart");
    private static readonly MenuGroup Place = G("Colocar", "movePiece", "rotatePiece", "flipPiece", "placePiece", "matchEdges", "alignGrain", "positions", "anchorPiece", "storePiece");
    private static readonly MenuGroup Change = G("Pieza", "cutPiece", "joinPieces", "foldPiece", "unfold", "mirrorPiece", "shrinkPiece");
    private static readonly MenuGroup Folds = G("Plegar para ver", "foldLine", "foldLines", "foldPoints", "foldEdge", "foldDartView", "foldPleat", "unfoldView", "unfoldKeep");
    private static readonly MenuGroup Grain = G("Hilo y hueco", "grain", "biasGrain", "hole");
    private static readonly MenuGroup Measure = G("Medir", "measure", "measurePieces", "measureLines", "measureAngle", "clearDimensions");
    private static readonly MenuGroup Contour = G("Contorno", "perimeter", "perimeter2", "notchGaps", "compareSeams", "walk", "walkSeveral");
    private static readonly MenuGroup Check = G("Revisar", "finished", "cleanup", "snapshotPiece", "comparePiece");
    private static readonly MenuGroup Zoom = G("Vista", "fit", "zoomIn", "zoomOut", "zoomPiece", "zoomReal");
    private static readonly MenuGroup OnTable = G("Piezas", "separatePieces", "focusPieces", "onlyPieces", "allPieces", "groupPieces", "ungroupPieces");
    private static readonly MenuGroup Show = G("Mostrar", "colors", "showGrid", "snapGrid", "showRulers", "showPhoto", "showPointNames", "hideLines", "showLines");
    private static readonly MenuGroup Help = G("Ayuda", "search", "shortcuts");
    private static readonly MenuGroup Sizes = G("Tallas", "sizes", "quickGrade", "nestPieces", "sizePiece", "showGrading", "sizesView", "measureSizes");
    private static readonly MenuGroup Special = G("Largos y a medida", "specialSizes", "alterPoints");
    private static readonly MenuGroup Rules = G("Reglas", "gradeRules", "moveSize", "copyGrade", "turnGrade", "addGradePoint", "saveRules");
    private static readonly MenuGroup AutoRules = G("Reglas automáticas", "matchGrade", "keepAngle", "parallelGrade", "alongGrade", "contourGrade", "offsetGrade");
    private static readonly MenuGroup Order = G("Modelo y orden", "model", "variants", "productionOrder", "costs", "matchLine");

    private static readonly IReadOnlyList<MenuTab> TabsLayout =
    [
        new("Dibujar",
        [
            G("Punto", "point", "pointOnLine", "intersection"),
            G("Línea", "line", "curve", "curve2", "arc", "circle", "tangent", "parallel", "offsetUneven", "perpendicular", "copyLine", "mirrorLine", "offsetLine", "blend"),
            G("Pieza", "rectangle", "piece", "trace", "pieceSize", "facing", "extractPiece"),
            G("Marcas", "notch", "notchCross", "notchTable", "drill", "drillRow", "markPoint", "spreadPoints", "annotation", "textOnLine"),
        ]),
        new("Modificar",
        [
            Edit,
            G("Puntos", "move", "movePoints", "alignPoints", "addPoint", "removePoint", "reducePoints", "toggleCorner"),
            G("Líneas", "moveLine", "moveParallel", "rotateLine", "makeParallel", "changeLength", "splitLine", "joinLines", "setRotate", "clipLine"),
            G("Forma y nombres", "replaceLine", "roundCorner", "smoothLine", "flattenLine", "lineName", "copyLineNames", "phrases"),
        ]),
        new("Pieza", [Change, Place, Grain, G("Margen de costura", "seam", "seamSpan", "seamTable", "seamCorner", "seamSwap", "seamView"), Folds]),
        new("Confección", [NewDarts, ChangeDarts, Pleats, Several, Sewn]),
        new("Medir", [Measure, Specs, Contour, Info, Check]),
        new("Tallas", [Sizes, Special, Rules, AutoRules, Order]),
        new("Ver", [Zoom, OnTable, Show, Help]),
    ];

    private static readonly IReadOnlyList<MenuTab> MenusLayout =
    [
        new("Editar", [Edit, Info]),
        new("Punto",
        [
            G("Crear", "point", "pointOnLine", "intersection", "markPoint", "spreadPoints"),
            G("Cambiar", "move", "movePoints", "alignPoints", "addPoint", "removePoint", "reducePoints", "toggleCorner"),
            G("Piquetes y taladros", "notch", "notchCross", "notchTable", "drill", "drillRow"),
        ]),
        new("Línea",
        [
            G("Crear", "line", "curve", "curve2", "arc", "circle", "tangent", "blend", "parallel", "offsetUneven", "perpendicular", "copyLine", "mirrorLine", "offsetLine"),
            G("Mover y cambiar", "moveLine", "moveParallel", "rotateLine", "setRotate", "makeParallel", "changeLength", "splitLine", "joinLines"),
            G("Contorno y forma", "replaceLine", "clipLine", "roundCorner", "smoothLine", "flattenLine"),
            G("Nombres", "lineName", "copyLineNames"),
        ]),
        new("Pieza", [G("Crear", "rectangle", "piece", "trace", "pieceSize", "facing", "extractPiece"), G("Cambiar", "cutPiece", "joinPieces", "foldPiece", "unfold", "mirrorPiece", "shrinkPiece"), Folds, Place, G("Hilo y texto", "grain", "biasGrain", "annotation", "textOnLine", "phrases")]),
        new("Costura", [G("Margen", "seam", "seamSpan", "seamTable", "hole"), G("Esquinas y contorno", "seamCorner", "seamSwap", "seamView"), Several, Sewn]),
        new("Pinza", [NewDarts, ChangeDarts]),
        new("Pliegue", [Pleats]),
        new("Medir", [Measure, Specs, Contour, Check]),
        new("Tallas", [Sizes, Special, Rules, AutoRules]),
        new("Orden", [Order]),
        new("Ver", [Zoom, OnTable, Show, Help]),
    ];

    /// <summary>La forma que se está usando: la ponen los Ajustes y la siguen el buscador, los atajos y «Personalizar».</summary>
    public static MenuStyle Current { get; set; } = MenuStyle.Tabs;

    /// <summary>Pestaña o menú donde está un comando.</summary>
    public static string TabOf(string id) => PlaceOf(Current, id).Split(" › ")[0];

    /// <summary>Nombres de arriba, con Archivo el primero.</summary>
    public static IReadOnlyList<string> Names => ["Archivo", .. Of(Current).Select(t => t.Name)];

    private static MenuGroup G(string name, params string[] ids) => new(name, ids);

    public static IReadOnlyList<MenuTab> Of(MenuStyle style) => style == MenuStyle.Menus ? MenusLayout : TabsLayout;

    /// <summary>Dónde está un comando: «Dibujar › Línea».</summary>
    public static string PlaceOf(MenuStyle style, string id)
    {
        if (MarkerCatalog.Find(id) is { } own) return $"{MarkerCatalog.Tab} › {own.Group}";
        foreach (var tab in Of(style))
            foreach (var group in tab.Groups)
                if (group.Ids.Contains(id)) return tab.Name == group.Name ? tab.Name : $"{tab.Name} › {group.Name}";
        return CommandCatalog.Find(id) is { Tab: "Ajustes" } setting ? $"Ajustes › {setting.Group}" : "Archivo";
    }
}

/// <summary>Últimas herramientas usadas: la fila que sale debajo de los menús que se despliegan.</summary>
public static class RecentTools
{
    public const int Max = 8;

    /// <summary>Las que salen mientras no se ha usado ninguna.</summary>
    private static readonly string[] Start = ["line", "curve", "move", "parallel", "notch", "seam", "dart", "measure"];

    private static bool Counts(string id) => id != "select" && CommandCatalog.Find(id)?.Kind == UiCommandKind.Tool;

    /// <summary>Lista limpia: sin repetidas ni desconocidas; vacía, la de serie.</summary>
    public static string[] Normalize(IEnumerable<string>? list)
    {
        var clean = (list ?? []).Where(Counts).Distinct().Take(Max).ToArray();
        return clean.Length > 0 ? clean : Start;
    }

    /// <summary>Apunta una herramienta usada. Si ya está en la lista no cambia nada: los botones no se mueven debajo del ratón.</summary>
    public static string[] Use(IEnumerable<string> list, string id)
    {
        var now = list.ToArray();
        return !Counts(id) || now.Contains(id) ? now : [id, .. now.Take(Max - 1)];
    }
}
