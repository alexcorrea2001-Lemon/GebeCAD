namespace GebeCAD.Core.Ui;

/// <summary>
/// Órdenes de la marcada (0.42): su barra, sus teclas y su parte en el buscador. Van aparte de las del patrón porque solo sirven con la marcada a la
/// vista. Las teclas del teclado numérico son las de AccuMark: el 7 arrima hacia arriba a la izquierda, el 8 hacia arriba…
/// </summary>
public static class MarkerCatalog
{
    public const string Tab = "Marcada";

    private const UiCommandKind A = UiCommandKind.Action;
    private const UiCommandKind S = UiCommandKind.Toggle;

    /// <summary>Hacia dónde arrima cada tecla del teclado numérico (a lo largo y a lo ancho de la tela); el 5 centra.</summary>
    public static IReadOnlyList<(string Id, int Key, int Dx, int Dy)> Slides { get; } =
    [
        ("mkSlide7", 7, -1, 1), ("mkSlide8", 8, 0, 1), ("mkSlide9", 9, 1, 1),
        ("mkSlide4", 4, -1, 0), ("mkCenter", 5, 0, 0), ("mkSlide6", 6, 1, 0),
        ("mkSlide1", 1, -1, -1), ("mkSlide2", 2, 0, -1), ("mkSlide3", 3, 1, -1),
    ];

    public static IReadOnlyList<UiCommand> All { get; } =
    [
        new("mkAuto", "Colocar sola…", Tab, "Colocar", "A", "IconAutoPlace", "automatica automatico optimizar aprovechar encajar nesting sola", "Busca la mejor manera de colocar las piezas durante el tiempo que le digas, sin saltarse ningún permiso", A),
        new("mkCompact", "Compactar", Tab, "Colocar", null, "IconCompact", "apretar juntar acortar automatica", "Arrima hacia el principio todas las piezas, o las elegidas, mientras la marcada se acorte. No las gira ni las cambia de orden", A),
        new("mkGarment", "Bajar una prenda", Tab, "Colocar", "G", "IconGarmentDown", "prenda paquete talla bandeja tela sacar", "Baja a la tela todas las piezas de la siguiente prenda, detrás de lo que ya hay, para irlas arrimando", A),
        new("mkAllDown", "Bajar todas", Tab, "Colocar", null, "IconAllDown", "bandeja tela sacar piezas", "Baja a la tela todas las piezas que quedan en la bandeja", A),
        new("mkCopy", "Copiar otra marcada…", Tab, "Colocar", null, "IconCopyLayout", "copiar colocacion repetir otra talla patron", "Coloca las piezas como en otra marcada, de este patrón o de otro", A),
        new("mkTray", "A la bandeja", Tab, "Colocar", "Supr", "IconTray", "quitar devolver borrar", "Devuelve a la bandeja las piezas elegidas", A),
        new("mkClear", "Vaciar la tela", Tab, "Colocar", null, "IconClearMarker", "quitar todo empezar borrar devolver", "Devuelve todas las piezas a la bandeja", A),
        new("mkRepeat", "Repetir la marcada", Tab, "Colocar", null, "IconRepeatMarker", "duplicar doble otra vez detras prendas", "Pone la misma marcada otra vez detrás, con el doble de prendas", A),
        new("mkRightOf", "Las de la derecha", Tab, "Piezas", null, "IconRightOf", "abrir hueco mover seleccionar resto", "Elige todas las que quedan a la derecha de la pieza elegida, para moverlas juntas y abrir un hueco", A),
        new("mkAll", "Elegir todas", Tab, "Colocar", "Ctrl+A", "IconMarkAll", "seleccionar todo", "Elige todas las piezas de la tela", A),

        new("mkSlide7", "Arrimar arriba a la izquierda", Tab, "Arrimar", "Núm 7", "IconSlide", "deslizar empujar juntar", "Arrima lo elegido en diagonal: al tocar otra pieza, resbala mientras puede", A),
        new("mkSlide8", "Arrimar hacia arriba", Tab, "Arrimar", "Núm 8", "IconSlide", "deslizar empujar juntar orillo", "Arrima lo elegido hacia arriba hasta tocar otra pieza o el orillo", A),
        new("mkSlide9", "Arrimar arriba a la derecha", Tab, "Arrimar", "Núm 9", "IconSlide", "deslizar empujar juntar", "Arrima lo elegido en diagonal: al tocar otra pieza, resbala mientras puede", A),
        new("mkSlide4", "Arrimar a la izquierda", Tab, "Arrimar", "B", "IconSlide", "deslizar empujar juntar principio", "Arrima lo elegido hacia el principio de la tela hasta tocar otra pieza", A) { AltKey = "Núm 4" },
        new("mkCenter", "Centrar en el hueco", Tab, "Arrimar", "Núm 5", "IconCenterGap", "centro medio hueco", "Deja lo elegido a la misma distancia de lo que tiene a cada lado", A),
        new("mkSlide6", "Arrimar a la derecha", Tab, "Arrimar", "Núm 6", "IconSlide", "deslizar empujar juntar final", "Arrima lo elegido hacia la derecha, hasta otra pieza o el final de la marcada", A),
        new("mkSlide1", "Arrimar abajo a la izquierda", Tab, "Arrimar", "Núm 1", "IconSlide", "deslizar empujar juntar", "Arrima lo elegido en diagonal: al tocar otra pieza, resbala mientras puede", A),
        new("mkSlide2", "Arrimar hacia abajo", Tab, "Arrimar", "Núm 2", "IconSlide", "deslizar empujar juntar orillo", "Arrima lo elegido hacia abajo hasta tocar otra pieza o el orillo", A),
        new("mkSlide3", "Arrimar abajo a la derecha", Tab, "Arrimar", "Núm 3", "IconSlide", "deslizar empujar juntar", "Arrima lo elegido en diagonal: al tocar otra pieza, resbala mientras puede", A),

        new("mkAlignTop", "Alinear por arriba", Tab, "Arrimar", null, "IconAlignEdge", "enrasar igualar borde", "Alinea lo elegido con el borde de arriba de la primera pieza que elegiste", A),
        new("mkAlignBottom", "Alinear por abajo", Tab, "Arrimar", null, "IconAlignEdge", "enrasar igualar borde", "Alinea lo elegido con el borde de abajo de la primera pieza que elegiste", A),
        new("mkAlignLeft", "Alinear por la izquierda", Tab, "Arrimar", null, "IconAlignEdge", "enrasar igualar borde", "Alinea lo elegido con el borde izquierdo de la primera pieza que elegiste", A),
        new("mkAlignRight", "Alinear por la derecha", Tab, "Arrimar", null, "IconAlignEdge", "enrasar igualar borde", "Alinea lo elegido con el borde derecho de la primera pieza que elegiste", A),

        new("mkHalf", "Media vuelta", Tab, "Girar", "R", "IconHalfTurn", "girar 180 rotar", "Gira 180° lo elegido. Si la tela va en un sentido, no se puede", A),
        new("mkFlip", "Voltear", Tab, "Girar", "F", "IconFlipPiece", "reflejar espejo par izquierda derecha", "Da la vuelta a lo elegido, como la otra pieza de un par", A),
        new("mkStraight", "Enderezar", Tab, "Girar", null, "IconStraighten", "quitar inclinacion hilo recto", "El hilo vuelve a ir a lo largo de la tela", A),
        new("mkLeft90", "90° a la izquierda", Tab, "Girar", "Núm 0", "IconTurnLeft", "girar rotar cuarto vuelta", "Gira un cuarto de vuelta a la izquierda", A),
        new("mkRight90", "90° a la derecha", Tab, "Girar", "Núm punto", "IconTurnRight", "girar rotar cuarto vuelta", "Gira un cuarto de vuelta a la derecha", A),
        new("mkTiltLeft", "Inclinar a la izquierda", Tab, "Girar", "Núm menos", "IconTiltLeft", "girar grados poco angulo", "Inclina lo elegido los grados que pone al lado", A),
        new("mkTiltRight", "Inclinar a la derecha", Tab, "Girar", "Núm más", "IconTiltRight", "girar grados poco angulo", "Inclina lo elegido los grados que pone al lado", A),

        new("mkGroup", "Unir piezas", Tab, "Piezas", "U", "IconGroup", "juntar grupo casar pegar", "Une las piezas elegidas: desde entonces se mueven y giran como una sola", A),
        new("mkUngroup", "Separar", Tab, "Piezas", "Mayús+U", "IconUngroup", "soltar desunir grupo", "Suelta las piezas que estaban unidas", A),
        new("mkFold", "Al doblez", Tab, "Piezas", "D", "IconOnFold", "doblar media lomo tubular poner", "Pone media pieza en el doblez de la tela, y otra vez la abre. Hace falta que tenga línea de lomo", A),
        new("mkSplit", "Partir…", Tab, "Piezas", null, "IconSplitPiece", "cortar dividir costura aprovechar", "Parte la pieza en dos, con su costura, para aprovechar un hueco", A),
        new("mkJoin", "Juntar partes", Tab, "Piezas", null, "IconJoinPieces", "unir deshacer partir entera", "Vuelve a dejar entera una pieza partida", A),

        new("mkFabric", "Tela y permisos…", Tab, "Tela", null, "IconFabric", "tendido enfrentada doblada tubular abierta sentido rayas cuadros casar separacion orillo ajustes limites", "Cómo se tiende la tela, hacia dónde van las prendas, rayas y cuadros, y qué se le permite a cada pieza", A),
        new("mkFlaw", "Zona mala", Tab, "Tela", "Z", "IconFlaw", "tara mancha defecto tela roto", "Marca un trozo de tela con una tara: al arrimar, las piezas lo respetan", S),
        new("mkSlideOnDrop", "Arrimar al soltar", Tab, "Arrimar", null, "IconSlideOnDrop", "automatico izquierda dejar", "Al soltar una pieza, se arrima sola hacia la izquierda", S),
        new("mkOverride", "Saltar los límites", Tab, "Tela", null, "IconUnlock", "permitir girar voltear inclinar aunque", "Deja girar, voltear o inclinar aunque los ajustes de la marcada digan que no. La pieza sale en rojo, para que se vea", S),
    ];

    private static readonly Dictionary<string, UiCommand> byId = All.ToDictionary(c => c.Id);

    public static UiCommand? Find(string id) => byId.GetValueOrDefault(id);

    public static IReadOnlyList<string> Groups { get; } = [.. All.Select(c => c.Group).Distinct()];
}
