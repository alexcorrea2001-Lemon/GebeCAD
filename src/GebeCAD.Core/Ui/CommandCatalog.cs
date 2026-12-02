namespace GebeCAD.Core.Ui;

/// <summary>
/// Catálogo único de comandos: la cinta, la barra rápida, el buscador, las teclas y la ayuda de
/// teclas salen de aquí. Solo contiene lo que ya funciona.
/// </summary>
public static class CommandCatalog
{
    public static IReadOnlyList<string> Tabs { get; } =
        ["Archivo", "Crear", "Editar", "Modificar", "Avanzado", "Verificar", "Escalado", "Ver"];

    private const UiCommandKind T = UiCommandKind.Tool;
    private const UiCommandKind A = UiCommandKind.Action;
    private const UiCommandKind S = UiCommandKind.Toggle;

    public static IReadOnlyList<UiCommand> All { get; } =
    [
        new("new", "Nuevo", "Archivo", "", "Ctrl+N", "", "proyecto vacio empezar", "Empieza un proyecto nuevo", A),
        new("open", "Abrir…", "Archivo", "", "Ctrl+O", "", "cargar proyecto archivo", "Abre un proyecto .gbc", A),
        new("save", "Guardar", "Archivo", "", "Ctrl+S", "", "grabar", "Guarda el proyecto", A),
        new("saveAs", "Guardar como…", "Archivo", "", "Ctrl+Mayús+S", "", "grabar copia nombre", "Guarda el proyecto con otro nombre", A),
        new("settings", "Ajustes…", "Archivo", "", "Ctrl+,", "", "preferencias opciones configuracion unidades", "Unidades, rejilla, tallas por defecto, guardado automático", A),
        new("exit", "Salir", "Archivo", "", null, "", "cerrar", "Cierra GEBECAD", A),

        new("point", "Punto", "Crear", "Punto", "P", "IconPoint", "marcar coordenada", "Crea un punto donde hagas clic o en unas coordenadas", T),
        new("pointOnLine", "Punto en línea", "Crear", "Punto", "O", "IconPointOnLine", "distancia porcentaje medida sobre", "Crea un punto sobre una línea, a una distancia o porcentaje de un extremo", T),
        new("intersection", "Intersección", "Crear", "Punto", "I", "IconIntersection", "cruce corte", "Crea un punto donde se cruzan dos líneas", T),
        new("line", "Línea 2 puntos", "Crear", "Línea", "L", "IconLine", "recta segmento trazo", "Línea recta entre dos puntos", T),
        new("curve", "Curva", "Crear", "Línea", "C", "IconCurve", "curva sisa escote tiro", "Curva suave que pasa por los puntos que marques", T),
        new("parallel", "Paralela", "Crear", "Línea", "A", "IconParallel", "copiar en paralelo desplazar", "Copia una línea o curva a una distancia", T),
        new("perpendicular", "Perpendicular", "Crear", "Línea", "E", "IconPerpendicular", "escuadra angulo recto 90", "Línea a 90° desde un punto de otra línea", T),
        new("rectangle", "Rectángulo", "Crear", "Pieza", "M", "IconRectangle", "cuadrado base cinturilla", "Rectángulo de ancho por alto", T),
        new("piece", "Crear pieza", "Crear", "Pieza", "K", "IconPiece", "molde contorno cerrado", "Convierte un contorno cerrado en una pieza", T),
        new("notch", "Piquete", "Crear", "Piquete", "N", "IconNotch", "aplomo marca", "Añade un piquete en el contorno de una pieza", T),

        new("select", "Seleccionar", "Editar", "Selección", "V", "IconSelect", "elegir arrastrar", "Selecciona puntos, líneas y piezas; arrastra puntos para moverlos", T),
        new("delete", "Borrar", "Editar", "Selección", "Supr", "", "eliminar quitar suprimir", "Borra lo seleccionado", A),
        new("undo", "Deshacer", "Editar", "Historial", "Ctrl+Z", "", "atras", "Deshace el último cambio", A),
        new("redo", "Rehacer", "Editar", "Historial", "Ctrl+Y", "", "repetir", "Vuelve a hacer lo deshecho", A),

        new("move", "Mover punto", "Modificar", "Puntos", "X", "IconMove", "desplazar trasladar exacto", "Mueve el punto seleccionado una distancia exacta", T),

        new("seam", "Margen de costura", "Avanzado", "Costuras", "S", "IconSeam", "costura margen corte", "Añade o cambia el margen de costura de una pieza", T),
        new("grain", "Línea de hilo", "Avanzado", "Hilo", "H", "IconGrain", "hilo grano orillo direccion", "Dibuja la línea de hilo de una pieza", T),

        new("measure", "Medir distancia", "Verificar", "Medir", "D", "IconMeasure", "distancia largo recto regla", "Mide la distancia entre dos puntos", T),

        new("sizes", "Tabla de tallas…", "Escalado", "Tallas", null, "", "tallas base sistema", "Tallas del proyecto y talla base", A),
        new("showGrading", "Ver todas las tallas", "Escalado", "Tallas", "T", "", "nido escalado superpuesto", "Muestra todas las tallas superpuestas", S),
        new("copyGrade", "Copiar regla", "Escalado", "Reglas", "G", "IconCopyGrade", "escalado regla copiar", "Copia la regla de escalado de un punto a otros", T),

        new("fit", "Ver todo", "Ver", "Vista", "0", "", "encuadrar ajustar zoom", "Encuadra todo el patrón", A),
        new("zoomIn", "Acercar", "Ver", "Vista", "+", "", "zoom ampliar", "Acerca la vista", A),
        new("zoomOut", "Alejar", "Ver", "Vista", "−", "", "zoom reducir", "Aleja la vista", A),
        new("showGrid", "Rejilla", "Ver", "Mostrar", null, "", "cuadricula", "Muestra u oculta la rejilla", S),
        new("showPointNames", "Nombres de punto", "Ver", "Mostrar", null, "", "etiquetas numeros", "Muestra u oculta los nombres de los puntos", S),
        new("search", "Buscar comando", "Ver", "Ayuda", "Ctrl+K", "", "buscar herramienta", "Busca cualquier herramienta escribiendo su nombre", A),
        new("shortcuts", "Atajos de teclado", "Ver", "Ayuda", null, "", "teclas teclado", "Lista de teclas", A),
        new("update", "Buscar actualizaciones", "Ver", "Ayuda", null, "", "version nueva instalar", "Descarga e instala la versión nueva, si la hay", A),
        new("about", "Acerca de", "Ver", "Ayuda", null, "", "version informacion licencia", "Versión y licencia", A),
    ];

    private static readonly Dictionary<string, UiCommand> ById = All.ToDictionary(c => c.Id);

    public static UiCommand? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>Grupos de una pestaña, en el orden del catálogo.</summary>
    public static IReadOnlyList<string> GroupsOf(string tab) =>
        All.Where(c => c.Tab == tab).Select(c => c.Group).Distinct().ToArray();

    private static readonly Dictionary<string, string> Short = new()
    {
        ["saveAs"] = "Guardar como", ["pointOnLine"] = "En línea", ["intersection"] = "Cruce", ["line"] = "Línea",
        ["piece"] = "Pieza", ["move"] = "Mover", ["seam"] = "Margen", ["grain"] = "Hilo",
        ["measure"] = "Medir", ["sizes"] = "Tallas", ["showGrading"] = "Ver tallas", ["showPointNames"] = "Nombres",
        ["search"] = "Buscar", ["shortcuts"] = "Atajos", ["update"] = "Actualizar",
    };

    /// <summary>Nombre corto para la barra rápida (como mucho 13 letras).</summary>
    public static string ShortName(string id) =>
        Short.TryGetValue(id, out var s) ? s : Find(id)?.Name.TrimEnd('…') ?? id;

    /// <summary>Barra rápida de serie: las herramientas de la antigua barra lateral, en su orden.</summary>
    public static IReadOnlyList<string> DefaultQuickBar { get; } =
    [
        "select", "move", "point", "pointOnLine", "intersection", "line", "curve", "rectangle",
        "parallel", "perpendicular", "piece", "seam", "notch", "grain", "measure", "copyGrade",
    ];
}
