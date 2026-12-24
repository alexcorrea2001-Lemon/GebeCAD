using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Markers;

/// <summary>Cómo va una línea de guía de la marcada (0.51).</summary>
public enum GuideKind
{
    /// <summary>De orillo a orillo.</summary>
    Across,

    /// <summary>A lo largo de toda la marcada.</summary>
    Along,

    /// <summary>De un punto a otro.</summary>
    Free,
}

/// <summary>
/// Línea de guía de la marcada (0.51): las piezas paran en ella al arrimarlas, y puede llevar un texto (un tono, una altura de capas). La que va de orillo a
/// orillo solo usa el largo de <c>From</c>, y la que va a lo largo, su ancho; así siguen valiendo si cambia la tela.
/// </summary>
public readonly record struct MarkerGuide(GuideKind Kind, Vec2 From, Vec2 To, string Text)
{
    /// <summary>Como en AccuMark: letras que caben en la línea.</summary>
    public const int MaxText = 20;

    /// <summary>De dónde a dónde va en una tela de ese ancho y una marcada de ese largo.</summary>
    public (Vec2 A, Vec2 B) Ends(double widthMm, double lengthMm) => Kind switch
    {
        GuideKind.Across => (new Vec2(From.X, 0), new Vec2(From.X, widthMm)),
        GuideKind.Along => (new Vec2(0, From.Y), new Vec2(lengthMm, From.Y)),
        _ => (From, To),
    };

    public string? Validate(double widthMm) =>
        !Enum.IsDefined(Kind) || !From.IsWithinLimits || !To.IsWithinLimits ? "Hay una línea de guía que no es válida."
        : Text is null || Text.Length > MaxText || Text.Any(char.IsControl) ? $"El texto de una línea de guía tiene como mucho {MaxText} letras."
        : Kind == GuideKind.Across && From.X < 0 ? "La línea de guía tiene que caer dentro de la tela."
        : Kind == GuideKind.Along && (From.Y <= 0 || From.Y >= widthMm) ? $"La línea de guía tiene que caer dentro de la tela: entre 0 y {(widthMm / 10).ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("es-ES"))} cm."
        : Kind == GuideKind.Free && From.DistanceTo(To) < 1 ? "La línea de guía es demasiado corta." : null;
}

/// <summary>
/// Hueco de cada lado de una pieza en la marcada (0.51), tal como entra en la tela, con el hilo hacia la derecha; gira con ella. Con <c>Cut</c>, en vez de
/// guardar el sitio, la pieza se corta así de grande («en bloque»: para entretelar o recortar después).
/// </summary>
public sealed record SideGaps(double Start, double End, double Bottom, double Top, bool Cut)
{
    public bool IsNone => Start == 0 && End == 0 && Bottom == 0 && Top == 0;
}

/// <summary>Arreglos que se le hacen a una sola pieza de la marcada (0.51), por su nombre, con cuánto (mm). El patrón no cambia.</summary>
public sealed record PieceRetouch(IReadOnlyDictionary<string, double> Amounts)
{
    public bool Equals(PieceRetouch? o) => o is not null && Model.Alteration.Same(Amounts, o.Amounts);

    public override int GetHashCode() => Amounts.Count;

    /// <summary>Para reconocerlo: siempre igual con los mismos arreglos.</summary>
    internal string Key => string.Join("|", Amounts.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={a.Value:R}"));
}
