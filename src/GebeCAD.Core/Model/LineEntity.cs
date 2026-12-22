namespace GebeCAD.Core.Model;

/// <summary>
/// Línea que pasa por sus puntos en orden. Cada punto intermedio es esquina o curva: la línea se
/// parte en sus esquinas en tramos; un tramo de dos puntos es recto y uno de tres o más es curvo.
/// Una recta es una línea de dos puntos. Inmutable.
/// </summary>
public sealed class LineEntity : IEquatable<LineEntity>
{
    private static readonly IReadOnlySet<int> NoCorners = new HashSet<int>();

    public LineEntity(int id, IReadOnlyList<int> pointIds, LineKind kind, IReadOnlyCollection<int>? corners = null, string? name = null, string? label = null)
    {
        Label = label;
        Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        Id = id;
        PointIds = pointIds.ToArray();
        Kind = kind;
        if (corners is null || corners.Count == 0) Corners = NoCorners;
        else
        {
            if (corners.Any(i => i < 1 || i > PointIds.Count - 2))
                throw new ArgumentException("Solo los puntos intermedios de una línea pueden ser esquina.");
            Corners = new SortedSet<int>(corners);
        }
    }

    public LineEntity(int id, int startPointId, int endPointId) : this(id, [startPointId, endPointId], LineKind.Straight) { }

    public int Id { get; }
    public IReadOnlyList<int> PointIds { get; }
    public LineKind Kind { get; }

    /// <summary>Índices de los puntos intermedios que son esquina (los demás intermedios son curva).</summary>
    public IReadOnlySet<int> Corners { get; }

    /// <summary>Letras como mucho de un nombre de línea (las mismas que en AccuMark).</summary>
    public const int MaxNameLength = 10;

    /// <summary>Nombre de la línea (SISA, BAJO…), o null si no tiene.</summary>
    public string? Name { get; }

    /// <summary>Etiqueta de una línea de dentro (una letra, 0.37), o null si es la de serie.</summary>
    public string? Label { get; }

    public int StartPointId => PointIds[0];
    public int EndPointId => PointIds[^1];

    /// <summary>¿El punto en esa posición de la línea es esquina? Los extremos cuentan como esquina.</summary>
    public bool IsCorner(int vertexIndex) =>
        vertexIndex <= 0 || vertexIndex >= PointIds.Count - 1 || Corners.Contains(vertexIndex);

    /// <summary>Misma línea (mismo id) con otros puntos. Dos puntos = recta; más = curva.</summary>
    public LineEntity WithPoints(IReadOnlyList<int> pointIds, IReadOnlyCollection<int> corners) =>
        new(Id, pointIds, pointIds.Count == 2 ? LineKind.Straight : LineKind.Curve, pointIds.Count == 2 ? null : corners, Name, Label);

    public LineEntity WithName(string? name) => new(Id, PointIds, Kind, Corners, name, Label);

    public LineEntity WithLabel(string? label) => new(Id, PointIds, Kind, Corners, Name, label);

    /// <summary>Qué le pasa a ese nombre, o null si vale (vacío = sin nombre).</summary>
    public static string? ValidateName(string? name) =>
        name is not null && name.Trim().Length > MaxNameLength ? $"El nombre de la línea tiene como mucho {MaxNameLength} letras."
        : name is not null && name.Any(char.IsControl) ? "El nombre de la línea no es válido." : null;

    /// <summary>Nombre del tipo para la interfaz.</summary>
    public string KindLabel =>
        PointIds.Count == 2 ? "Recta" : Corners.Count == PointIds.Count - 2 ? "Línea con esquinas" : "Curva";

    public bool Uses(int pointId) => PointIds.Contains(pointId);

    /// <summary>Cierto si es una recta entre esos dos puntos (en cualquier sentido).</summary>
    public bool Connects(int a, int b) =>
        Kind == LineKind.Straight && ((StartPointId == a && EndPointId == b) || (StartPointId == b && EndPointId == a));

    public bool Equals(LineEntity? other) =>
        other is not null && Id == other.Id && Name == other.Name && Label == other.Label && Kind == other.Kind && PointIds.SequenceEqual(other.PointIds)
        && Corners.SetEquals(other.Corners);

    public override bool Equals(object? obj) => Equals(obj as LineEntity);

    public override int GetHashCode() => HashCode.Combine(Id, Kind, PointIds.Count, PointIds[0], PointIds[^1], Corners.Count);

    public override string ToString() =>
        $"{Kind} {Id}: {string.Join("-", PointIds)}" + (Corners.Count > 0 ? $" esquinas {string.Join(",", Corners)}" : "");

    /// <summary>Número mínimo de puntos válido para el tipo, o null si el número es correcto.</summary>
    public static string? ValidatePointCount(LineKind kind, int count) => kind switch
    {
        LineKind.Straight when count != 2 => "Una recta necesita exactamente dos puntos.",
        LineKind.Curve when count < 3 => "Una curva necesita al menos tres puntos.",
        _ => null,
    };
}
