namespace GebeCAD.Core.Ui;

/// <summary>
/// Catálogo único de comandos: la cinta, la barra rápida, el buscador, las teclas y la ayuda de
/// teclas salen de aquí. Solo contiene lo que ya funciona.
/// </summary>
public static class CommandCatalog
{
    public static IReadOnlyList<string> Tabs { get; } =
        ["Archivo", "Crear", "Editar", "Modificar", "Líneas", "Marcas", "Pieza", "Plegar", "Costuras", "Confección", "Verificar", "Escalado", "Producción", "Ver", "Ajustes"];

    private const UiCommandKind T = UiCommandKind.Tool;
    private const UiCommandKind A = UiCommandKind.Action;
    private const UiCommandKind S = UiCommandKind.Toggle;

    public static IReadOnlyList<UiCommand> All { get; } =
    [
        new("new", "Nuevo", "Archivo", "", "Ctrl+N", "", "proyecto vacio empezar", "Empieza un proyecto nuevo", A),
        new("open", "Abrir…", "Archivo", "", "Ctrl+O", "", "cargar proyecto archivo", "Abre un proyecto .gbc", A),
        new("library", "Mis patrones…", "Archivo", "", null, "IconLibrary", "carpetas temporada cliente marca modelo buscar piezas categoria descripcion traer biblioteca", "Tus patrones ordenados en carpetas: búscalos por nombre, categoría o descripción, ábrelos o trae sus piezas", A) { AltKey = "Ctrl+Mayús+O" },
        new("save", "Guardar", "Archivo", "", "Ctrl+S", "", "grabar", "Guarda el proyecto", A),
        new("saveAs", "Guardar como…", "Archivo", "", "Ctrl+Mayús+S", "", "grabar copia nombre", "Guarda el proyecto con otro nombre", A),
        new("digitize", "Digitalizar foto…", "Archivo", "", null, "IconDigitize", "foto escaneo escanear patron papel digitalizar tableta camara movil folio scan accuscan", "Saca las piezas de una o varias fotos del patrón de papel, a su tamaño real", A),
        new("importDxf", "Importar DXF…", "Archivo", "", null, "IconImportDxf", "dxf aama astm abrir importar accumark lectra optitex", "Abre un patrón en DXF AAMA o ASTM, con todas sus tallas", A),
        new("exportDxf", "Exportar DXF…", "Archivo", "", null, "IconExportDxf", "dxf aama astm guardar exportar accumark lectra optitex", "Guarda las piezas en DXF AAMA o ASTM, en la talla base o en todas", A),
        new("printScale", "Imprimir…", "Archivo", "", "Ctrl+P", "IconPrint", "imprimir escala real 1:1 hojas pegar plotter pdf tallas nido vista previa", "Imprime el patrón o la marcada: las tallas y las piezas que quieras, viendo antes cómo sale", A),
        new("exportPlt", "Plotter (PLT)…", "Archivo", "", null, "IconPlotter", "plotter hpgl plt trazador exportar tallas nido papel rollo", "Coloca las piezas o la marcada en el papel del plotter y lo guarda en HP-GL (.plt)", A),
        new("settings", "Ajustes…", "Archivo", "", "Ctrl+,", "", "preferencias opciones configuracion unidades", "Colores, unidad, rejilla, tallas de serie, copias y actualizaciones", A),
        new("exit", "Salir", "Archivo", "", null, "", "cerrar", "Cierra GEBECAD", A),

        new("point", "Punto", "Crear", "Punto", "P", "IconPoint", "marcar coordenada", "Crea un punto donde hagas clic o en unas coordenadas", T),
        new("pointOnLine", "Punto en línea", "Crear", "Punto", "O", "IconPointOnLine", "distancia porcentaje medida sobre", "Crea un punto sobre una línea, a una distancia o porcentaje de un extremo", T),
        new("intersection", "Intersección", "Crear", "Punto", "I", "IconIntersection", "cruce corte", "Crea un punto donde se cruzan dos líneas", T),
        new("line", "Línea 2 puntos", "Crear", "Línea", "L", "IconLine", "recta segmento trazo", "Línea recta entre dos puntos", T) { AltKey = "Alt+7" },
        new("curve", "Curva", "Crear", "Línea", "C", "IconCurve", "curva sisa escote tiro", "Curva suave que pasa por los puntos que marques", T) { AltKey = "Alt+8" },
        new("curve2", "Curva 2 puntos", "Crear", "Línea", null, "IconCurve2", "curva arco flecha abombar dos puntos", "Curva de un punto a otro que pasa por donde quieras, o con la flecha (lo que se abomba)", T),
        new("arc", "Arco", "Crear", "Línea", null, "IconArc", "arco circunferencia circulo radio centro tres puntos redondo", "Arco por tres puntos (inicio, paso y fin) o por centro y radio; también circunferencia completa", T),
        new("parallel", "Paralela", "Crear", "Línea", "A", "IconParallel", "copiar en paralelo desplazar", "Copia una línea o curva a una distancia", T) { AltKey = "Ctrl+F4" },
        new("copyLine", "Copiar línea", "Crear", "Línea", null, "IconCopyLine", "duplicar trasladar copia", "Copia una línea desplazada a otro sitio", T),
        new("mirrorLine", "Línea espejo", "Crear", "Línea", null, "IconMirrorLine", "reflejar simetria simetrica", "Copia una línea reflejada respecto a una recta", T),
        new("offsetLine", "Línea con desplazamiento", "Crear", "Línea", null, "IconOffsetLine", "desplazamiento dx dy x y desplazar escuadra delta", "Línea desde un punto de otra línea, desplazada en X y en Y", T),
        new("perpendicular", "Perpendicular", "Crear", "Línea", "E", "IconPerpendicular", "escuadra angulo recto 90", "Línea a 90° desde un punto de otra línea", T),
        new("rectangle", "Rectángulo", "Crear", "Pieza", "M", "IconRectangle", "cuadrado base cinturilla", "Rectángulo desde una esquina, con el ratón o con su ancho y su alto", T) { AltKey = "Mayús+F6" },
        new("piece", "Crear pieza", "Crear", "Pieza", "K", "IconPiece", "molde contorno cerrado", "Convierte un contorno cerrado en una pieza", T),
        new("trace", "Crear trazo", "Crear", "Pieza", null, "IconTrace", "trazo lomo doblez pieza lineas internas", "Calca una pieza nueva de las líneas que elijas, aunque se crucen o sean de varias piezas; el molde no cambia", T),
        new("pieceSize", "Pieza por medidas", "Crear", "Pieza", null, "IconPieceSize", "falda capa vuelo cuello medidas basica", "Crea una falda de capa o un cuello escribiendo sus medidas", T),
        new("facing", "Vista", "Crear", "Pieza", null, "IconFacing", "vista vuelta falso tapeta facing", "Saca una pieza nueva con la parte que queda a un lado de una línea; la original no cambia", T),
        new("extractPiece", "Extraer pieza", "Crear", "Pieza", null, "IconExtractPiece", "extraer sacar zona calcar canesu partes", "Saca una pieza nueva con las zonas que elijas entre las líneas de otra", T),

        new("select", "Seleccionar", "Editar", "Selección", "V", "IconSelect", "elegir arrastrar", "Selecciona puntos, líneas y piezas; arrastra puntos para moverlos", T),
        new("delete", "Borrar", "Editar", "Selección", "Supr", "", "eliminar quitar suprimir", "Borra lo seleccionado", A),
        new("copyPiece", "Copiar pieza", "Editar", "Portapapeles", "Ctrl+C", "IconCopyPiece", "copiar portapapeles duplicar pieza", "Copia la pieza elegida (o las del rectángulo) para pegarla aquí o en otro proyecto", A),
        new("pastePiece", "Pegar pieza", "Editar", "Portapapeles", "Ctrl+V", "IconPastePiece", "pegar portapapeles pieza", "Pega las piezas copiadas, al lado de lo que ya hay", A),
        new("undo", "Deshacer", "Editar", "Historial", "Ctrl+Z", "", "atras", "Deshace el último cambio", A),
        new("redo", "Rehacer", "Editar", "Historial", "Ctrl+Y", "", "repetir", "Vuelve a hacer lo deshecho", A),
        new("pointInfo", "Datos del punto", "Editar", "Información", null, "IconPointInfo", "informacion info punto numero atributo piquete regla seguimiento", "Ve y cambia los datos de cada punto (nombre, número, regla, piquete, atributos) y pasa al siguiente", T),
        new("lineInfo", "Datos de la línea", "Editar", "Información", null, "IconLineInfo", "informacion info linea nombre etiqueta margen seguimiento", "Ve y cambia los datos de cada línea (nombre, etiqueta, margen) y pasa a la siguiente", T),
        new("pieceInfo", "Datos de la pieza", "Editar", "Información", null, "IconPieceInfo", "informacion info pieza categoria descripcion nombre seguimiento", "Ve y cambia el nombre, la categoría y la descripción de cada pieza, y pasa a la siguiente", T),
        new("copyPointNumbers", "Copiar números", "Editar", "Información", null, "IconCopyPointNumbers", "copiar numero de punto pieza", "Copia los números de punto de una pieza a otra, uno o todos", T),
        new("showInfo", "Datos en el dibujo", "Editar", "Información", null, "IconShowInfo", "ver mostrar numeros reglas piquetes atributos nombres etiquetas", "Elige qué datos de puntos y líneas se ven escritos en el dibujo", T),

        new("moveParallel", "Mover paralelo", "Modificar", "Líneas", null, "IconMoveParallel", "subir bajar bajo desplazar paralela recortar", "Desplaza una línea en paralelo; las rectas vecinas se alargan o acortan", T),
        new("moveLine", "Mover línea", "Modificar", "Líneas", null, "IconMoveLine", "trasladar desplazar", "Traslada una línea entera", T),
        new("rotateLine", "Girar línea", "Modificar", "Líneas", null, "IconRotateLine", "rotar angulo", "Gira una línea sobre uno de sus extremos", T),
        new("makeParallel", "Hacer paralela", "Modificar", "Líneas", null, "IconMakeParallel", "alinear orientar", "Gira una recta hasta dejarla paralela a otra", T),
        new("changeLength", "Cambiar largo", "Modificar", "Líneas", null, "IconChangeLength", "alargar acortar proyectar ajustar medida", "Alarga o acorta una línea por un extremo, o la deja de un largo exacto", T),
        new("splitLine", "Cortar línea", "Modificar", "Líneas", null, "IconSplitLine", "partir dividir mitad", "Parte una línea en dos a una distancia, un porcentaje o la mitad", T),
        new("joinLines", "Unir líneas", "Modificar", "Líneas", "U", "IconJoinLines", "juntar fusionar combinar", "Une líneas seguidas en una sola sin cambiar su forma", T) { AltKey = "Ctrl+F9" },
        new("addPoint", "Añadir punto", "Modificar", "Curva", null, "IconAddPoint", "insertar punto curva", "Añade un punto a una línea sin cambiar su forma", T),
        new("removePoint", "Quitar punto", "Modificar", "Curva", null, "IconRemovePoint", "eliminar punto curva", "Quita un punto intermedio de una línea", T),
        new("toggleCorner", "Esquina / curva", "Modificar", "Curva", null, "IconToggleCorner", "vertice suavizar redondear pico", "Cambia un punto de una línea de esquina a curva o al revés", T),
        new("reducePoints", "Reducir puntos", "Modificar", "Curva", null, "IconReducePoints", "simplificar limpiar sobrantes", "Quita los puntos que sobran de una línea sin cambiar su forma", T),
        new("move", "Mover punto", "Modificar", "Puntos", "X", "IconMove", "desplazar trasladar exacto", "Mueve el punto seleccionado una distancia exacta", T),
        new("movePoints", "Mover puntos", "Modificar", "Puntos", null, "IconMovePoints", "varios desplazar seleccion", "Mueve juntos varios puntos", T),
        new("alignPoints", "Alinear puntos", "Modificar", "Puntos", null, "IconAlignPoints", "recta nivelar horizontal vertical", "Pone varios puntos en la recta que marcan otros dos", T),

        new("offsetUneven", "Paralela desigual", "Líneas", "Dibujar", null, "IconOffsetUneven", "desplazar distinto cada punto vista abrir", "Copia una línea desplazando cada punto una distancia distinta", T),
        new("blend", "Empalme", "Líneas", "Dibujar", null, "IconBlend", "copiar final abrir transicion suave", "Copia el final de una línea desde el punto donde empalma y lo abre girando", T),
        new("tangent", "Tangente", "Líneas", "Dibujar", null, "IconTangent", "tangente curva rozar prolongar", "Recta que roza una curva: en un sitio de ella o desde un punto de fuera", T),
        new("circle", "Círculo", "Líneas", "Dibujar", null, "IconCircle", "circulo circunferencia radio centro tangente redondo pieza", "Círculo por centro, por dos o tres puntos, o tangente a una o dos líneas; dentro de una pieza o como pieza nueva", T),
        new("setRotate", "Fijar y girar", "Líneas", "Contorno", null, "IconSetRotate", "encajar punto con punto girar linea casar", "Lleva un punto de una línea sobre un punto de otra y la gira alrededor de él", T),
        new("clipLine", "Recortar línea", "Líneas", "Contorno", null, "IconClipLine", "recortar cortar sobrante sale contorno clip", "Quita el trozo de una línea que se sale de la pieza", T),
        new("replaceLine", "Cambiar contorno", "Líneas", "Contorno", null, "IconReplaceLine", "reemplazar intercambiar sustituir swap replace linea interna", "Una línea de dentro pasa a ser el contorno; la vieja se borra o se queda dentro", T),
        new("roundCorner", "Redondear esquina", "Líneas", "Contorno", null, "IconRoundCorner", "esquina redonda radio curva bolsillo cuello", "Cambia una esquina por un arco del radio que quieras", T),
        new("smoothLine", "Suavizar", "Líneas", "Forma", null, "IconSmoothLine", "alisar curva picos limpiar", "Alisa una línea o un tramo de ella sin mover sus extremos", T),
        new("flattenLine", "Aplanar", "Líneas", "Forma", null, "IconFlattenLine", "recta enderezar quitar puntos", "Deja recta una línea o un tramo de ella", T),
        new("lineName", "Nombre de línea", "Líneas", "Nombres", null, "IconLineName", "nombrar etiqueta sisa bajo costado", "Pone nombre a una línea (hasta 10 letras)", T),
        new("copyLineNames", "Copiar nombres", "Líneas", "Nombres", null, "IconCopyLineNames", "copiar nombres lineas pieza", "Copia el nombre de una línea a otra, o los de todo el contorno de una pieza a otra", T),

        new("notch", "Piquete", "Marcas", "Piquetes", "N", "IconNotch", "aplomo marca", "Pone un piquete en el contorno de una pieza, con su número de la tabla; también lo cambia o lo quita", T),
        new("notchCross", "Piquete en cruce", "Marcas", "Piquetes", null, "IconNotchCross", "interseccion cruce lomo linea piquete", "Pone un piquete donde una línea cruza el contorno, o lo cruzaría si se alargara, y la sigue si se mueve", T),
        new("notchTable", "Tabla de piquetes…", "Marcas", "Piquetes", null, "IconNotchTable", "tipos formas recto v t castillo u profundidad ancho", "Forma y medidas de cada número de piquete", A),
        new("drill", "Taladro", "Marcas", "Taladros", null, "IconDrill", "taladro agujero bolsillo pinza marca punto", "Pone una marca de taladro dentro de una pieza", T),
        new("drillRow", "Fila de taladros", "Marcas", "Taladros", null, "IconDrillRow", "varios ojales botones repartir distancia", "Pone varios taladros en línea recta, repartidos por igual o cada cierta distancia", T),
        new("markPoint", "Marcar punto X", "Marcas", "Puntos", null, "IconMarkPoint", "marca x referencia visible", "Pone una X que se ve siempre, para tomar referencias", T),
        new("spreadPoints", "Repartir en línea", "Marcas", "Puntos", null, "IconSpread", "varios puntos piquetes marcas taladros proporcional distancia multiples", "Pone varios piquetes, X, taladros o puntos en un tramo de una línea", T),
        new("annotation", "Anotación", "Marcas", "Texto", null, "IconAnnotation", "texto rotulo etiqueta nombre talla cortar", "Escribe un texto dentro de una pieza", T),
        new("textOnLine", "Texto por línea", "Marcas", "Texto", null, "IconTextOnLine", "texto rotulo siguiendo linea curva contorno borde anotacion", "Escribe un texto que sigue una línea y se mueve con ella", T),
        new("phrases", "Frases hechas…", "Marcas", "Texto", null, "IconPhrases", "frases textos biblioteca anotacion guardar repetir", "Los textos que más usas, para ponerlos sin escribirlos", A),

        new("grain", "Línea de hilo", "Pieza", "Hilo", "H", "IconGrain", "hilo grano orillo direccion", "Dibuja la línea de hilo de una pieza, u otra más para escalar puntos con ella", T),
        new("biasGrain", "Hilo al bies", "Pieza", "Hilo", null, "IconBiasGrain", "bies sesgo 45 diagonal hilo", "Pone el hilo de una pieza a 45°", T),

        new("unfold", "Pieza simétrica", "Pieza", "Pieza", null, "IconUnfold", "simetrica lomo doblez mitad media desdoblar completar abrir entera", "Se dibuja media pieza y la otra mitad se hace sola", T),
        new("mirrorPiece", "Pieza espejo", "Pieza", "Pieza", null, "IconMirrorPiece", "reflejar izquierda derecha simetrica copia", "Copia una pieza reflejada respecto a una recta", T),
        new("foldPiece", "Doblar pieza", "Pieza", "Pieza", null, "IconFoldPiece", "doblar plegar mitad lomo simetrica abrir", "Dobla la pieza por una recta o casando dos puntos y se queda con una mitad, o quita su lomo", T),
        new("cutPiece", "Cortar pieza", "Pieza", "Pieza", null, "IconCutPiece", "dividir separar canesu corte", "Corta una pieza en dos por una línea que la atraviesa", T),
        new("joinPieces", "Unir piezas", "Pieza", "Pieza", null, "IconJoinPieces", "juntar fusionar combinar", "Une dos piezas que comparten un lado", T),
        new("shrinkPiece", "Encoger o estirar", "Pieza", "Pieza", null, "IconShrinkPiece", "encoger estirar mengua escala tela lavado porcentaje", "Agranda o encoge piezas a lo ancho y a lo alto, en % o en cm, por lo que mengua la tela", T),

        new("foldLine", "Plegar por una línea", "Plegar", "Plegar", null, "IconFoldLine", "doblar plegar linea hilo comprobar asimetrico papel", "Pliega la pieza como si fuera papel por una línea de dentro o por el hilo, para comprobarla; la pieza no cambia", T),
        new("foldLines", "Plegar línea con línea", "Plegar", "Plegar", null, "IconFoldLines", "doblar plegar casar lados pierna raya comprobar", "Pliega la pieza de forma que una línea quede encima de otra, para ver si casan", T),
        new("foldPoints", "Plegar punto con punto", "Plegar", "Plegar", null, "IconFoldPoints", "doblar plegar casar puntos piquetes comprobar", "Pliega la pieza de forma que un punto quede encima de otro, por ejemplo dos piquetes", T),
        new("foldEdge", "Plegar por dos puntos", "Plegar", "Plegar", null, "IconFoldEdge", "doblar plegar borde perimetro puño vuelta comprobar", "Pliega la pieza por la recta entre dos puntos de su borde", T),
        new("foldDartView", "Plegar una pinza", "Plegar", "Plegar", null, "IconFoldDartView", "doblar plegar pinza cosida comprobar patas", "Enseña la pieza con la pinza ya cosida, para ver cómo queda el borde; la pinza no cambia", T),
        new("foldPleat", "Plegar un pliegue", "Plegar", "Plegar", null, "IconFoldPleat", "doblar plegar pliegue tabla fondo comprobar", "Enseña la pieza con uno o dos pliegues cerrados, para ver si la tela de dentro es la justa", T),
        new("unfoldView", "Desplegar", "Plegar", "Desplegar", null, "IconUnfoldView", "desdoblar extender abrir quitar pliegue", "Vuelve a extender una pieza plegada", T),
        new("unfoldKeep", "Desplegar con línea", "Plegar", "Desplegar", null, "IconUnfoldKeep", "desdoblar extender dejar linea doblez", "Extiende la pieza y deja dibujada por dentro la línea por donde estaba plegada", T),

        new("seam", "Margen de costura", "Costuras", "Margen", "S", "IconSeam", "costura margen corte", "Añade o cambia el margen de costura de una pieza", T),
        new("seamSpan", "Margen en un tramo", "Costuras", "Margen", null, "IconSeamSpan", "costura margen distinto zona parte cremallera", "Cambia el margen solo entre dos sitios de una línea del contorno", T),
        new("seamTable", "Tabla de costuras…", "Costuras", "Margen", null, "IconSeamTable", "tabla margen nombre linea etiqueta costura", "Margen de cada línea según su nombre, para ponerlo de una vez en todas las piezas", A),
        new("hole", "Hueco con margen", "Costuras", "Margen", null, "IconHole", "hueco ventana agujero dentro interior cutout recorte ojal bolsillo", "Hace un hueco dentro de la pieza con unas líneas cerradas, con su margen de costura", T),
        new("seamCorner", "Esquina del margen", "Costuras", "Esquinas", null, "IconSeamCorner", "esquina inglete biselada pestaña espejo recortado vuelta marco sobre escalon inclinado cuadrada casar pique", "Forma del margen en las esquinas: biselada, inglete, pestaña, espejo, vuelta, marco, escalón, cuadrada o casada con otra pieza", T),
        new("seamSwap", "Cambiar costura y corte", "Costuras", "Contorno", null, "IconSeamSwap", "cambiar corte costura dibujado strip swap", "Lo dibujado era el corte y la costura va por dentro, o al revés", T),
        new("seamView", "Ver margen", "Costuras", "Contorno", null, "IconSeamView", "ocultar quitar margen esquinas ver mostrar", "Oculta el margen de una pieza, quita sus esquinas especiales o el margen entero", T),

        new("dart", "Pinza", "Confección", "Pinzas", null, "IconDart", "pinza dart entalle volumen apice profundidad", "Hace una pinza en el borde: su ancho se reparte a los dos lados y eliges hacia dónde apunta", T),
        new("dartFromMarks", "Pinza desde marcas", "Confección", "Pinzas", null, "IconDartFromMarks", "pinza crear igualar igualacion patas piquetes taladro", "Hace la pinza con dos piquetes del borde y un taladro en la punta, y puede igualar sus patas", T),
        new("dartFullness", "Pinza con holgura", "Confección", "Pinzas", null, "IconDartFullness", "pinza holgura abrir cortar bisagra volumen añadir tela", "Corta la pieza hasta el otro borde y la abre: la pinza nueva no le quita tela", T),
        new("diamondDart", "Pinza doble punta", "Confección", "Pinzas", null, "IconDiamondDart", "pinza doble punta entalle rombo cuerpo vestido", "Pinza en rombo por dentro de la pieza, con una punta a cada lado, para entallar el cuerpo", T),
        new("dartSeries", "Varias pinzas iguales", "Confección", "Pinzas", null, "IconDartSeries", "refrenado escote pinzas pequeñas repartir", "Reparte varias pinzas pequeñas por un borde, por ejemplo para recoger el escote", T),
        new("adjustDart", "Ajustar pinza", "Confección", "Cambiar pinzas", null, "IconAdjustDart", "pinza boca largo profundidad planchado cerrada", "Cambia el ancho o el largo de una pinza, o el lado hacia el que se plancha, y te enseña cómo queda cerrada", T),
        new("equalDart", "Igualar patas", "Confección", "Cambiar pinzas", null, "IconEqualDart", "pinza patas iguales mismo largo media", "Deja las dos patas de la pinza con el mismo largo: el medio, o el de la pata que elijas", T),
        new("transferDart", "Trasladar pinza", "Confección", "Cambiar pinzas", null, "IconTransferDart", "pinza trasladar pivotar girar mover rotar", "Lleva una pinza (toda o una parte) a otro sitio del borde girando la pieza alrededor de su punta o de otro punto", T),
        new("spreadDart", "Repartir pinza", "Confección", "Cambiar pinzas", null, "IconSpreadDart", "pinza repartir distribuir misma linea varias dividir", "Reparte la pinza en otras a lo largo de su misma línea, sin girar la pieza", T),
        new("combineDart", "Juntar pinzas", "Confección", "Cambiar pinzas", null, "IconCombineDart", "pinza juntar combinar unir sumar dos", "Cierra una pinza y pasa su ancho a otra, en la misma línea o en otra girando", T),
        new("foldDart", "Cerrar o abrir pinza", "Confección", "Cambiar pinzas", null, "IconFoldDart", "pinza cerrar doblar abrir desdoblar pico plegar", "Cierra la pinza (queda por dentro y el borde lleva su pico) o la vuelve a abrir", T),
        new("copyDart", "Copiar pinza", "Confección", "Cambiar pinzas", null, "IconCopyDart", "copiar duplicar repetir pinza otra pieza espejo", "Pone una pinza igual en otro borde o en otra pieza", T),
        new("dartCap", "Salida de pinza", "Confección", "Cambiar pinzas", null, "IconDartCap", "salida pinza pico cargar planchar igualar", "Dibuja el pico que hay que dejar en el borde para que, con la pinza cosida y planchada, quede seguido", T),
        new("removeDart", "Quitar pinza", "Confección", "Cambiar pinzas", null, "IconRemoveDart", "anular borrar quitar eliminar pinza costado sin pinzas", "Quita la pinza sin más, o quitando su ancho en la esquina del costado", T),
        new("pleat", "Pliegue", "Confección", "Pliegues y holgura", null, "IconPleat", "pliegue serie varios tabla tablon plisado cuchillo hueco encontrado", "Abre la pieza para un pliegue (plano, hueco o encontrado) y deja sus líneas y piquetes", T),
        new("gather", "Fruncido", "Confección", "Pliegues y holgura", null, "IconGather", "fruncido frunce recoger vuelo cinturilla canesu", "Añade la tela que falta para fruncir un tramo hasta su medida final", T),
        new("reshapeCurve", "Curva en varias piezas", "Confección", "Varias piezas", null, "IconReshapeCurve", "curva sisa escote varias piezas panel juntas retocar reshape", "Retoca una curva hecha con varias piezas, como una sisa de cuatro paneles, moviéndola como una sola línea", T),
        new("armholeSleeve", "Sisa y manga", "Confección", "Varias piezas", null, "IconArmholeSleeve", "sisa manga copa embebido a la vez casar armhole", "Cambia la sisa y la copa de la manga a la vez, y la copa sigue casando", T),
        new("strip", "Tira o volante", "Confección", "Piezas que se cosen", null, "IconStrip", "vivo bies ribete cinta puño cuello volante capa tira binding medir costuras", "Saca una tira, un vivo o un volante a la medida de unas costuras, con sus piquetes y escalado", T),
        new("fusible", "Entretela", "Confección", "Piezas que se cosen", null, "IconFusible", "entretela fusible termoadhesiva franja refuerzo", "Saca la entretela de una pieza, un poco metida por dentro del corte, o solo una franja", T),
        new("baseSleeve", "Manga base", "Confección", "Piezas que se cosen", null, "IconBaseSleeve", "manga trazar sisa copa puño codo embebido largo", "Traza la manga a la medida de la sisa del delantero y la espalda, con sus piquetes", T),
        new("ease", "Holgura", "Confección", "Pliegues y holgura", null, "IconEase", "holgura amplitud ensanchar contorno pecho cadera costado", "Reparte una holgura total entre piezas desplazando sus costados", T),
        new("slash", "Cortar y abrir", "Confección", "Pliegues y holgura", null, "IconSlash", "cortar abrir holgura vuelo evasé paralela conica variable slash spread", "Corta una o varias piezas por una o varias líneas y las abre: en paralelo, en cónico o distinto en cada punta", T),
        new("fullness", "Holgura en línea", "Confección", "Pliegues y holgura", null, "IconFullness", "holgura vuelo linea bajo repartir desde un punto fullness", "Alarga o acorta una línea del contorno repartiéndolo por igual, entera o desde un punto; la de enfrente no cambia", T),

        new("movePiece", "Mover pieza", "Pieza", "Colocar", null, "IconMovePiece", "rejilla varias punto trasladar desplazar colocar pieza", "Mueve una pieza; si comparte el trazo, se separa de él", T),
        new("rotatePiece", "Girar pieza", "Pieza", "Colocar", null, "IconRotatePiece", "rotar angulo pieza", "Gira una pieza alrededor de su centro", T),
        new("flipPiece", "Invertir pieza", "Pieza", "Colocar", null, "IconFlipPiece", "voltear simetria espejo dar la vuelta", "Da la vuelta a una pieza: izquierda-derecha o arriba-abajo", T) { AltKey = "Mayús+F9" },
        new("placePiece", "Colocar y girar", "Pieza", "Colocar", null, "IconPlacePiece", "encajar casar hombro coincidir", "Lleva un punto y una línea de una pieza sobre los de otra", T) { AltKey = "Mayús+F12" },
        new("matchEdges", "Casar bordes", "Pieza", "Colocar", null, "IconMatchEdges", "casar unir borde inclinado corte juntar colocar", "Coloca una pieza con un borde sobre el de otra (por fuera, sin deformarla), para unirlas", T),
        new("storePiece", "Enviar al menú", "Pieza", "Colocar", null, "IconStorePiece", "guardar aparte menu quitar mesa esconder ocultar piezas", "Guarda la pieza elegida aparte, sin borrarla: sale de la mesa, de la marcada y de la orden hasta que la saques desde «Piezas aparte» en el panel derecho", A),
        new("alignGrain", "Realinear hilo", "Pieza", "Colocar", null, "IconAlignGrain", "hilo recto vertical horizontal", "Gira la pieza para dejar el hilo vertical u horizontal", T),
        new("positions", "Posiciones guardadas", "Pieza", "Colocar", null, "IconPositions", "posicion guardar recuperar colocacion montaje sitio", "Guarda con un nombre cómo están colocadas las piezas, para volver a ponerlas así", T),
        new("anchorPiece", "Anclar pieza", "Pieza", "Colocar", null, "IconAnchorPiece", "anclar bloquear fijar soltar candado", "Ancla una pieza para que no se mueva sin querer, o la suelta", T),

        new("measure", "Medir distancia", "Verificar", "Medir", "D", "IconMeasure", "distancia largo recto regla cota", "Mide la distancia entre dos puntos y deja la cota dibujada", T),
        new("measurePieces", "Pieza a pieza", "Verificar", "Medir", null, "IconMeasurePieces", "distancia piezas separacion hueco", "Distancia más corta entre las líneas de corte de dos piezas", T),
        new("measureLines", "Entre líneas", "Verificar", "Medir", null, "IconMeasureLines", "distancia dos lineas separacion paralelas vertical horizontal hilo perpendicular", "Distancia entre dos líneas: la más corta, en horizontal, en vertical o según el hilo", T),
        new("measureAngle", "Medir ángulo", "Verificar", "Medir", null, "IconMeasureAngle", "angulo grados esquina dos lineas", "Ángulo entre dos líneas, en grados", T),
        new("clearDimensions", "Borrar cotas", "Verificar", "Medir", null, "IconClearDimensions", "cotas medidas borrar quitar limpiar", "Borra todas las cotas dibujadas (con Medir, Mayús+clic quita una)", A),
        new("measureTable", "Medidas de la prenda…", "Verificar", "Medidas de la prenda", null, "IconMeasureTable", "tabla medidas pecho cintura cliente comparar tolerancia ficha", "La tabla de medidas de la prenda en todas las tallas: cambia con el patrón y se compara con lo que pide el cliente", A),
        new("takeMeasure", "Tomar medida", "Verificar", "Medidas de la prenda", null, "IconTakeMeasure", "medida nombre tabla pecho añadir", "Añade una medida con nombre a la tabla de la prenda: por la costura o de un punto a otro", T),
        new("perimeter", "Perímetro", "Verificar", "Contorno", null, "IconPerimeter", "perimetro contorno largo total costura corte", "Lo que mide el contorno de una pieza, de costura y de corte", T),
        new("perimeter2", "Perímetro 2 puntos", "Verificar", "Contorno", null, "IconPerimeter2", "perimetro dos puntos tramo contorno largo", "Lo que mide el contorno entre dos sitios, por un lado y por el otro", T),
        new("notchGaps", "Entre piquetes", "Verificar", "Contorno", null, "IconNotchGaps", "piquetes distancia entre contorno", "Distancia por el contorno de cada piquete al siguiente", T),
        new("compareSeams", "Casar puntos", "Verificar", "Contorno", null, "IconCompareSeams", "casar costuras unidas largo diferencia comparar piquetes", "Compara el largo de dos costuras que se cosen juntas y dónde caen sus piquetes", T),
        new("walk", "Caminar pieza", "Verificar", "Contorno", null, "IconWalk", "caminar rodar costura piquetes comprobar", "Hace rodar una pieza por el contorno de otra para ver si casan los piquetes", T),
        new("walkSeveral", "Caminar contra varias", "Verificar", "Contorno", null, "IconWalkSeveral", "caminar rodar varias piezas manga sisa costura piquetes igualar pliegues", "Camina una costura contra otra que pasa por varias piezas seguidas (la manga contra delantero y espalda), y puede igualar el final", T),
        new("finished", "Terminado", "Verificar", "Revisar", null, "IconFinished", "revisar comprobar errores piezas repetidas margen hilo terminado", "Revisa todas las piezas: repetidas, sin margen, hilo fuera, pinzas mal hechas…", A),
        new("cleanup", "Limpiar", "Verificar", "Revisar", null, "IconCleanup", "limpiar puntos sueltos basura borrar sobrantes", "Quita los puntos sueltos y las líneas sin largo", A),
        new("snapshotPiece", "Guardar cómo está", "Verificar", "Revisar", null, "IconSnapshotPiece", "guardar antes foto comparar version pieza", "Guarda cómo está la pieza ahora para compararla más tarde", A),
        new("comparePiece", "Comparar con antes", "Verificar", "Revisar", null, "IconComparePiece", "comparar antes ahora diferencia cambio version pieza", "Enseña la pieza de ahora encima de como estaba, con lo que ha cambiado cada línea", A),

        new("sizes", "Tabla de tallas…", "Escalado", "Tallas", null, "", "tallas base sistema", "Tallas del proyecto y talla base", A),
        new("showGrading", "Ver todas las tallas", "Escalado", "Tallas", "T", "", "nido escalado superpuesto", "Muestra todas las tallas superpuestas", S),
        new("quickGrade", "Escalado rápido…", "Escalado", "Tallas", null, "IconQuickGrade", "escalar pieza entera proporcion crecer porcentaje ancho alto rapido", "Escala una pieza entera de una vez: di cuánto crece de ancho y de alto en cada talla", A),
        new("nestPieces", "Juntar tallas…", "Escalado", "Tallas", null, "IconNestPieces", "montar escalado piezas sueltas nido una por talla unir", "Junta la misma pieza dibujada en varias tallas en una sola, ya escalada", A),
        new("sizesView", "Qué tallas se ven", "Escalado", "Tallas", null, "IconSizesView", "nido apilar tallas elegidas saltos ver superpuestas punto", "Elige las tallas que se ven superpuestas y apílalas en un punto", T),
        new("measureSizes", "Medir por tallas", "Escalado", "Tallas", null, "IconMeasureSizes", "largo linea todas las tallas tabla comparar diferencia", "Tabla con el largo de unas líneas en cada talla, y la diferencia con otras", T),
        new("specialSizes", "Largos y a medida…", "Escalado", "Largos y a medida", null, "IconSpecialSizes", "corto normal largo cliente medida arreglo especial talla pierna manga cintura", "Hace un corto y un largo de cada talla, o una talla a medida para un cliente", A),
        new("alterPoints", "Puntos del arreglo", "Escalado", "Largos y a medida", null, "IconAlterPoints", "arreglo largo medida mover puntos porcentaje regla alteracion", "Elige qué puntos se mueven al cambiar una medida, y cuánto cada uno", T),
        new("gradeRules", "Reglas…", "Escalado", "Reglas", null, "IconGradeRules", "reglas numero biblioteca tabla escalado exportar", "Biblioteca de reglas de escalado con número: guárdalas una vez y ponlas en los puntos", A),
        new("sizePiece", "Sacar una talla", "Escalado", "Tallas", null, "IconSizePiece", "separar talla suelta pieza aparte una sola extraer congelar", "Saca una talla de una pieza como pieza aparte, que ya no crece", T),
        new("moveSize", "Mover una talla", "Escalado", "Reglas", null, "IconMoveSize", "mover punto una sola talla retocar escalado raton nido", "Mueve con el ratón el punto de una sola talla, sin tocar las demás", T),
        new("copyGrade", "Copiar regla", "Escalado", "Reglas", "G", "IconCopyGrade", "escalado regla copiar x y pieza", "Copia la regla de escalado de un punto a otros (entera, solo X o solo Y) o de pieza a pieza", T),
        new("turnGrade", "Girar regla", "Escalado", "Reglas", null, "IconTurnGrade", "signo invertir voltear 90 grados regla", "Cambia el signo de una regla en horizontal o vertical, o la gira 90°", T),
        new("addGradePoint", "Punto escalado", "Escalado", "Reglas", null, "IconAddGradePoint", "anadir punto con escalado repartir", "Da escalado a un punto de la línea sin cambiar la forma en ninguna talla", T),
        new("saveRules", "Guardar reglas", "Escalado", "Reglas", null, "IconSaveRules", "exportar reglas biblioteca numero tabla", "Guarda en la biblioteca, con número, las reglas de un punto o de una pieza", T),
        new("matchGrade", "Igualar largo", "Escalado", "Automáticas", null, "IconMatchGrade", "igualar largo tallas coser misma medida", "Gradúa una punta para que la línea crezca lo mismo que otra en todas las tallas", T),
        new("keepAngle", "Mantener ángulo", "Escalado", "Automáticas", null, "IconKeepAngle", "angulo esquina igual todas tallas", "Gradúa un punto para que un ángulo sea el mismo en todas las tallas", T),
        new("parallelGrade", "Paralela en tallas", "Escalado", "Automáticas", null, "IconParallelGrade", "paralela misma inclinacion todas tallas", "Gradúa un punto para que su línea quede paralela a la de la talla base", T),
        new("alongGrade", "Distancia fija", "Escalado", "Automáticas", null, "IconAlongGrade", "piquete punto distancia por la linea fija tallas", "Un punto o un piquete, a la misma distancia de la punta de su línea en todas las tallas", T),
        new("contourGrade", "Hasta el contorno", "Escalado", "Automáticas", null, "IconContourGrade", "interseccion linea interior llegar borde tallas", "La punta de una línea de dentro llega al borde de la pieza en todas las tallas", T),
        new("offsetGrade", "Por desplazamiento", "Escalado", "Automáticas", null, "IconOffsetGrade", "desplazamiento borde perpendicular crecer hacia fuera", "Gradúa una esquina diciendo cuánto salen sus dos bordes en cada talla", T),

        new("model", "Modelo…", "Producción", "Modelo", null, "IconModel", "ficha prenda tejido forro entretela cortar piezas par", "Ficha de la prenda: tejidos y cómo se corta cada pieza (tejido, cantidad, par y tallas)", A),
        new("variants", "Variantes…", "Producción", "Modelo", null, "IconVariants", "variante opciones version manga larga corta con sin cuello otra tela contraste model options", "La misma prenda con otras piezas o con alguna de otra tela, sin hacer otro patrón", A),
        new("productionOrder", "Orden de producción…", "Producción", "Orden", null, "IconOrder", "orden fabrica cantidades tallas colores tendido capas hoja imprimir marcada repartir reparto plan de corte", "Lo que se pide de cada talla, color y variante, y en qué marcadas se reparte, con sus capas; hoja imprimible", A),
        new("costs", "Costo…", "Producción", "Orden", null, "IconCosts", "costo coste precio metro consumo tela gasto botones confeccion avios desperdicio aprovechamiento forro entretela", "Tela que gasta el modelo, por tejido y por talla, y lo que cuesta cada prenda con sus otros gastos", A),
        new("matchLine", "Línea de casado", "Producción", "Orden", null, "IconMatchLine", "cuadro raya casar casado", "Marca en una pieza la línea donde tiene que casar el cuadro o la raya (clic otra vez para quitarla)", T),

        new("fit", "Ver todo", "Ver", "Vista", "0", "", "encuadrar ajustar zoom", "Encuadra todo el patrón", A),
        new("zoomIn", "Acercar", "Ver", "Vista", "+", "", "zoom ampliar", "Acerca la vista", A),
        new("zoomOut", "Alejar", "Ver", "Vista", "−", "", "zoom reducir", "Aleja la vista", A),
        new("zoomPiece", "Ver de cerca", "Ver", "Vista", null, "IconZoomPiece", "zoom pieza elegida encuadrar cerca", "Encuadra la pieza elegida", A),
        new("zoomReal", "Tamaño real", "Ver", "Vista", null, "IconZoomReal", "1:1 escala real tamaño verdadero", "Se ve en la pantalla al tamaño que tiene de verdad", A),
        new("separatePieces", "Separar piezas", "Ver", "Piezas", null, "IconSeparatePieces", "separar repartir ordenar montadas encima", "Reparte las piezas en filas para que no se monten, sin girarlas", A),
        new("focusPieces", "Trabajar en estas", "Ver", "Piezas", null, "IconFocusPieces", "solo pieza actual bloquear demas current", "Solo se dejan tocar las piezas elegidas; las demás se ven en claro", A),
        new("onlyPieces", "Ver solo estas", "Ver", "Piezas", null, "IconOnlyPieces", "solo pieza elegida esconder ocultar demas aislar", "Solo se ven las piezas elegidas (las demás siguen en el patrón)", A),
        new("allPieces", "Ver todas", "Ver", "Piezas", null, "IconAllPieces", "todas piezas volver", "Vuelve a ver y a dejar tocar todas las piezas", A),
        new("groupPieces", "Agrupar", "Ver", "Piezas", null, "IconGroupPieces", "grupo juntas mover varias piezas", "Junta las piezas elegidas en un grupo: se mueven, giran y voltean juntas", A),
        new("ungroupPieces", "Deshacer grupo", "Ver", "Piezas", null, "IconUngroupPieces", "grupo soltar separar piezas", "Suelta las piezas del grupo de la que esté elegida", A),
        new("showGrid", "Rejilla", "Ver", "Mostrar", null, "", "cuadricula", "Muestra u oculta la rejilla", S),
        new("snapGrid", "Pegar a la rejilla", "Ver", "Mostrar", null, "IconSnapGrid", "iman cuadricula ajustar redondear centimetro cruce", "Los puntos nuevos caen en los cruces de la rejilla", S),
        new("showRulers", "Regla en los bordes", "Ver", "Mostrar", null, "IconRulers", "reglas centimetros medida borde lienzo", "Enseña una regla en centímetros arriba y a la izquierda", S),
        new("showPhoto", "Foto de fondo", "Ver", "Mostrar", null, "IconShowPhoto", "foto digitalizar calcar fondo imagen papel", "Enseña o esconde la foto digitalizada debajo de sus piezas", S),
        new("colors", "Colores…", "Ver", "Mostrar", null, "IconColors", "color colores rellenar relleno piezas tallas piquetes tela arcoiris", "Rellena las piezas y elige el color de cada pieza, de cada talla y de cada piquete", A),
        new("showPointNames", "Nombres de punto", "Ver", "Mostrar", null, "", "etiquetas numeros", "Muestra u oculta los nombres de los puntos", S),
        new("hideLines", "Ocultar líneas", "Ver", "Mostrar", null, "IconHideLines", "esconder quitar vista lineas internas contorno", "Oculta las líneas que estorban con un clic, sin borrarlas", T),
        new("showLines", "Ver las ocultas", "Ver", "Mostrar", null, "IconShowLines", "mostrar lineas ocultas volver", "Vuelve a enseñar las líneas ocultas", A),
        new("search", "Buscar comando", "Ver", "Ayuda", "Ctrl+K", "", "buscar herramienta", "Busca cualquier herramienta escribiendo su nombre", A),
        new("shortcuts", "Atajos de teclado", "Ver", "Ayuda", null, "", "teclas teclado", "Lista de teclas", A),
        // En la ventana de Ajustes (1.1.0): no salen en los menús, pero sí en el buscador.
        new("update", "Buscar actualizaciones", "Ajustes", "Actualizaciones", null, "", "version nueva instalar", "Descarga e instala la versión nueva, si la hay", A),
        new("about", "Acerca de", "Ajustes", "Acerca de", null, "", "version informacion licencia", "Versión y licencia", A),
    ];

    private static readonly Dictionary<string, UiCommand> ById = All.ToDictionary(c => c.Id);

    public static UiCommand? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>Grupos de una pestaña, en el orden del catálogo.</summary>
    public static IReadOnlyList<string> GroupsOf(string tab) =>
        All.Where(c => c.Tab == tab).Select(c => c.Group).Distinct().ToArray();

    private static readonly Dictionary<string, string> Short = new()
    {
        ["unfold"] = "Simétrica", ["snapGrid"] = "A la rejilla", ["showRulers"] = "Regla", ["showPhoto"] = "Foto", ["digitize"] = "Foto", ["foldLine"] = "Plegar línea", ["foldLines"] = "Línea-línea", ["foldPoints"] = "Punto-punto", ["foldEdge"] = "Plegar borde", ["foldDartView"] = "Plegar pinza", ["foldPleat"] = "Ver pliegue", ["unfoldKeep"] = "Desp. línea", ["saveAs"] = "Guardar como", ["pointOnLine"] = "En línea", ["intersection"] = "Cruce", ["line"] = "Línea",
        ["piece"] = "Pieza", ["move"] = "Mover", ["seam"] = "Margen", ["grain"] = "Hilo", ["moveSize"] = "Mover talla", ["sizePiece"] = "Sacar talla", ["textOnLine"] = "Texto línea", ["phrases"] = "Frases", ["seamSpan"] = "Margen tramo", ["biasGrain"] = "Bies",
        ["measure"] = "Medir", ["sizes"] = "Tallas", ["showGrading"] = "Ver tallas", ["showPointNames"] = "Nombres",
        ["walkSeveral"] = "Cam. varias", ["snapshotPiece"] = "Guardar cómo", ["comparePiece"] = "Comparar", ["zoomPiece"] = "De cerca", ["zoomReal"] = "Real", ["separatePieces"] = "Separar", ["focusPieces"] = "Solo tocar", ["onlyPieces"] = "Solo ver", ["ungroupPieces"] = "Soltar grupo", ["hideLines"] = "Ocultar lín.", ["showLines"] = "Ver ocultas", ["search"] = "Buscar", ["specialSizes"] = "Largos", ["reshapeCurve"] = "Curva varias", ["measureTable"] = "Medidas", ["armholeSleeve"] = "Sisa y manga", ["strip"] = "Tira, volante", ["quickGrade"] = "Esc. rápido", ["nestPieces"] = "Juntar tallas", ["alterPoints"] = "Ptos. arreglo", ["notchCross"] = "Piquete cruce", ["seamTable"] = "T. costuras", ["hole"] = "Hueco", ["seamCorner"] = "Esquina marg.", ["seamSwap"] = "Cost./corte", ["offsetUneven"] = "P. desigual", ["clipLine"] = "Recortar", ["replaceLine"] = "C. contorno", ["roundCorner"] = "Redondear", ["lineName"] = "Nombre línea", ["copyLineNames"] = "Copiar nom.", ["notchTable"] = "T. piquetes", ["drillRow"] = "Fila taladros", ["markPoint"] = "Marcar X", ["spreadPoints"] = "Repartir", ["moveParallel"] = "Paralelo", ["toggleCorner"] = "Esquina", ["reducePoints"] = "Reducir", ["changeLength"] = "Largo", ["alignPoints"] = "Alinear", ["makeParallel"] = "H. paralela", ["placePiece"] = "Colocar", ["alignGrain"] = "Realinear", ["flipPiece"] = "Invertir", ["shortcuts"] = "Atajos", ["update"] = "Actualizar", ["transferDart"] = "Trasladar", ["positions"] = "Posiciones", ["anchorPiece"] = "Anclar", ["measureAngle"] = "Ángulo", ["sizesView"] = "Qué tallas", ["measureSizes"] = "Medir tallas", ["addGradePoint"] = "P. escalado", ["saveRules"] = "Guard. reglas", ["keepAngle"] = "Mant. ángulo", ["parallelGrade"] = "Par. tallas", ["alongGrade"] = "Dist. fija", ["contourGrade"] = "Al contorno", ["offsetGrade"] = "Por desplaz.", ["pointInfo"] = "Datos punto", ["lineInfo"] = "Datos línea", ["pieceInfo"] = "Datos pieza", ["copyPointNumbers"] = "Copiar núm.", ["showInfo"] = "Ver datos", ["pieceSize"] = "Por medidas", ["extractPiece"] = "Extraer", ["shrinkPiece"] = "Encoger", ["fullness"] = "Holgura línea", ["slash"] = "Cortar abrir", ["dartFromMarks"] = "Desde marcas", ["dartFullness"] = "Con holgura", ["spreadDart"] = "Repartir pin.", ["combineDart"] = "Juntar", ["foldDart"] = "Cerrar pinza", ["dartCap"] = "Salida", ["diamondDart"] = "Doble punta", ["dartSeries"] = "Varias pinzas", ["perpendicular"] = "Escuadra", ["offsetLine"] = "Línea X/Y", ["curve2"] = "Curva 2 ptos", ["productionOrder"] = "Orden", ["matchLine"] = "Casado", ["storePiece"] = "Al menú", ["importDxf"] = "Importar DXF", ["exportDxf"] = "Exportar DXF", ["printScale"] = "Imprimir", ["exportPlt"] = "Plotter", ["perimeter2"] = "Perímetro 2", ["notchGaps"] = "Piquetes", ["compareSeams"] = "Casar", ["copyPiece"] = "Copiar", ["pastePiece"] = "Pegar",
    };

    /// <summary>Nombre corto para la barra rápida (como mucho 13 letras).</summary>
    public static string ShortName(string id) =>
        Short.TryGetValue(id, out var s) ? s : Find(id)?.Name.TrimEnd('…') ?? id;

    /// <summary>Letras como mucho por renglón del rótulo de la barra rápida.</summary>
    public const int QuickBarLineLength = 11;

    /// <summary>
    /// Rótulo de la barra rápida partido en renglones de <see cref="QuickBarLineLength"/> letras como mucho, para que
    /// no se corte con «…».
    /// </summary>
    public static IReadOnlyList<string> QuickBarLines(string id)
    {
        var lines = new List<string>();
        foreach (var word in ShortName(id).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (lines.Count > 0 && lines[^1].Length + 1 + word.Length <= QuickBarLineLength) lines[^1] += " " + word;
            else lines.Add(word);
        }
        return lines;
    }

    /// <summary>Barra rápida de serie: las herramientas de la antigua barra lateral, en su orden.</summary>
    public static IReadOnlyList<string> DefaultQuickBar { get; } =
    [
        "select", "move", "point", "pointOnLine", "intersection", "line", "curve", "rectangle",
        "parallel", "perpendicular", "piece", "seam", "notch", "grain", "measure", "copyGrade",
    ];
}
