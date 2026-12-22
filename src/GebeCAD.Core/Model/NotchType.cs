using System.Globalization;

namespace GebeCAD.Core.Model;

/// <summary>Formas de piquete, en el orden de AccuMark.</summary>
public enum NotchShape
{
    /// <summary>Recto: un corte.</summary>
    Slit,
    T,
    V,

    /// <summary>Cuadrado («castillo»).</summary>
    Castle,

    /// <summary>V con la punta hacia la izquierda.</summary>
    LeftCheck,

    /// <summary>V con la punta hacia la derecha.</summary>
    RightCheck,
    U,
}

/// <summary>
/// Fila de la tabla de piquetes (0.29): forma, ancho en el borde, ancho por dentro y profundidad, en mm. La profundidad
/// negativa sale hacia fuera de la pieza. El número del piquete es el de su fila, empezando en 1.
/// </summary>
public readonly record struct NotchType(NotchShape Shape, double EdgeMm, double InsideMm, double DepthMm)
{
    public const int MaxTypes = 99;
    public const double MaxMm = 50;

    public static IReadOnlyList<NotchType> Default { get; } =
    [
        new(NotchShape.Slit, 0, 0, 5),
        new(NotchShape.T, 0, 5, 5),
        new(NotchShape.V, 5, 0, 5),
        new(NotchShape.Castle, 5, 5, 5),
        new(NotchShape.LeftCheck, 5, 0, 5),
        new(NotchShape.RightCheck, 5, 0, 5),
        new(NotchShape.U, 5, 5, 5),
    ];

    public static bool UsesEdge(NotchShape shape) => shape is not (NotchShape.Slit or NotchShape.T);

    public static bool UsesInside(NotchShape shape) => shape is NotchShape.T or NotchShape.Castle or NotchShape.U;

    public static string NameOf(NotchShape shape) => shape switch
    {
        NotchShape.Slit => "Recto",
        NotchShape.T => "T",
        NotchShape.V => "V",
        NotchShape.Castle => "Cuadrado",
        NotchShape.LeftCheck => "V inclinada a la izquierda",
        NotchShape.RightCheck => "V inclinada a la derecha",
        _ => "U",
    };

    /// <summary>La fila sin las medidas que su forma no usa.</summary>
    public NotchType Clean => new(Shape, UsesEdge(Shape) ? EdgeMm : 0, UsesInside(Shape) ? InsideMm : 0, DepthMm);

    public static string? Validate(IReadOnlyList<NotchType>? types)
    {
        if (types is null || types.Count == 0) return "La tabla necesita al menos un piquete.";
        if (types.Count > MaxTypes) return $"Como máximo {MaxTypes} piquetes.";
        for (var i = 0; i < types.Count; i++)
        {
            var t = types[i];
            if (!Enum.IsDefined(t.Shape)) return $"Piquete {i + 1}: forma desconocida.";
            if (!double.IsFinite(t.DepthMm) || Math.Abs(t.DepthMm) is < 0.5 or > MaxMm)
                return $"Piquete {i + 1}: la profundidad va de 0,05 a 5 cm (negativa, hacia fuera).";
            if (UsesEdge(t.Shape) && !(t.EdgeMm is >= 0.5 and <= MaxMm)) return $"Piquete {i + 1}: el ancho en el borde va de 0,05 a 5 cm.";
            if (UsesInside(t.Shape) && !(t.InsideMm is >= 0.5 and <= MaxMm)) return $"Piquete {i + 1}: el ancho por dentro va de 0,05 a 5 cm.";
        }
        return null;
    }

    /// <summary>Texto para los ajustes: «V;5;0;5».</summary>
    public string ToText() => string.Create(CultureInfo.InvariantCulture, $"{Shape};{EdgeMm:R};{InsideMm:R};{DepthMm:R}");

    /// <summary>Tabla guardada en los ajustes, o la de serie si falta o no vale.</summary>
    public static IReadOnlyList<NotchType> Parse(IReadOnlyList<string>? rows)
    {
        if (rows is null) return Default;
        var list = new List<NotchType>();
        foreach (var row in rows)
        {
            var p = (row ?? "").Split(';');
            if (p.Length != 4 || !Enum.TryParse<NotchShape>(p[0], out var shape)
                || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var edge)
                || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var inside)
                || !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var depth)) return Default;
            list.Add(new NotchType(shape, edge, inside, depth));
        }
        return Validate(list) is null ? list : Default;
    }
}
