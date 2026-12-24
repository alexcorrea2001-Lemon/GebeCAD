namespace GebeCAD.Core.Model;

/// <summary>
/// Datos de un punto (0.37): su número (para casar y para alteraciones; no se repite en la pieza) y sus atributos, letras que dicen
/// cómo se escala, se traza o se corta ahí.
/// </summary>
public sealed record PointInfo(int? Number, string Attributes)
{
    public const int MaxNumber = 99999;

    /// <summary>Línea de hilo de más con la que escala (0.54); null = en horizontal y en vertical.</summary>
    public int? GrainLineId { get; init; }

    /// <summary>Los mismos datos en una copia: si su línea de hilo también se ha copiado, la copia.</summary>
    internal PointInfo Copied(IReadOnlyDictionary<int, int> lines) => GrainLineId is int id && lines.TryGetValue(id, out var copy) ? this with { GrainLineId = copy } : this;

    public static PointInfo None { get; } = new(null, "");

    /// <summary>Atributos que existen: letra, nombre y para qué sirve.</summary>
    public static IReadOnlyList<(char Letter, string Name, string Use)> Known { get; } =
    [
        ('A', "Regla media", "escala con la media del punto escalado de antes y el de después"),
        ('B', "Principio de separación", "el hueco por lado de la marcada va solo de aquí a la Q siguiente"),
        ('E', "Entrada", "por aquí entra la cuchilla (para la cortadora: aquí solo se guarda)"),
        ('F', "Orientación", "dos puntos F dicen cómo se coloca la pieza en la marcada"),
        ('K', "Otra salida", "otro sitio por el que se puede empezar a cortar (para la cortadora: aquí solo se guarda)"),
        ('L', "Levantar y clavar", "la cuchilla sale, gira y vuelve a entrar (para la cortadora: aquí solo se guarda)"),
        ('M', "Ajuste a medida", "punto que se mueve al ajustar la línea a medida en AccuMark (aquí solo se guarda)"),
        ('N', "Sin suavizar", "esquina: la línea no se redondea"),
        ('P', "Fijo al anterior", "misma distancia al punto anterior en todas las tallas; si el punto ya tiene regla, no cuenta"),
        ('Q', "Fin de separación", "aquí acaba el tramo que se separa, siguiendo el reloj desde la B"),
        ('R', "Giro del apilado", "con una Z, las tallas superpuestas giran para que casen los dos puntos"),
        ('S', "Suavizar", "la línea pasa redondeada"),
        ('X', "Fijo al siguiente", "misma distancia al punto siguiente en todas las tallas; si el punto ya tiene regla, no cuenta"),
        ('Z', "Apilado", "al ver todas las tallas, coinciden en este punto"),
    ];

    /// <summary>Letras ordenadas y sin repetir («z, n» → «NZ»); lanza un aviso si alguna no existe.</summary>
    public static string Clean(string? attributes)
    {
        var letters = (attributes ?? "").ToUpperInvariant().Where(c => !char.IsWhiteSpace(c) && c is not (',' or ';' or '.')).Distinct().Order().ToArray();
        foreach (var c in letters)
            if (Known.All(k => k.Letter != c)) throw new ArgumentException($"«{c}» no es un atributo de punto. Los que hay son {string.Join(", ", Known.Select(k => k.Letter))}.");
        return new string(letters);
    }
}

/// <summary>Datos de una pieza (0.37) además de su nombre: categoría (delantero, manga…) y descripción.</summary>
public sealed record PieceInfo(string Category, string Description)
{
    public const int MaxCategory = 40;
    public const int MaxDescription = 200;

    public static PieceInfo None { get; } = new("", "");

    /// <summary>Su color para verla rellena (0.54), «#RRGGBB»; null = el que le toque.</summary>
    public string? Color { get; init; }

    /// <summary>Cuándo se tocó por última vez (0.54); null si no se sabe.</summary>
    public DateTime? Touched { get; init; }

    public static string? Validate(string category, string description) =>
        category.Trim().Length > MaxCategory ? $"La categoría tiene como mucho {MaxCategory} letras."
        : description.Trim().Length > MaxDescription ? $"La descripción tiene como mucho {MaxDescription} letras."
        : (category + description).Any(char.IsControl) ? "La categoría o la descripción tienen letras que no valen." : null;
}

/// <summary>Etiquetas de las líneas de dentro (0.37): una letra que dice qué es cada una.</summary>
public static class LineLabels
{
    public const string Default = "I";

    /// <summary>Borde de un hueco: lo de dentro se quita (0.54).</summary>
    public const string Hole = "H";

    /// <summary>Línea de hilo de más, para escalar con ella (0.54).</summary>
    public const string Grain = "G";

    public static IReadOnlyList<(char Letter, string Use)> Known { get; } =
    [
        ('I', "línea de dentro"), ('A', "texto en dos puntos"), ('B', "texto en tres puntos"), ('C', "parada de la máquina"), ('D', "taladro"),
        ('G', "hilo de más, para escalar con él"), ('H', "hueco de dentro"), ('M', "espejo (lomo)"), ('P', "corte para añadir"), ('S', "costura"), ('T', "guía de piezas grandes"),
    ];

    public static string Clean(string? label)
    {
        var clean = (label ?? "").Trim().ToUpperInvariant();
        return clean.Length == 0 ? Default
            : clean.Length == 1 && clean[0] is >= 'A' and <= 'Z' ? clean
            : throw new ArgumentException("La etiqueta de la línea es una sola letra, de la A a la Z.");
    }
}
