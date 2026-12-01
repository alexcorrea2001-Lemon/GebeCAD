namespace GebeCAD.Core.Model;

/// <summary>Línea recta (2 puntos) o curva (3 o más puntos por los que pasa). Inmutable.</summary>
public sealed class LineEntity : IEquatable<LineEntity>
{
    public LineEntity(int id, IReadOnlyList<int> pointIds, LineKind kind)
    {
        Id = id;
        PointIds = pointIds.ToArray();
        Kind = kind;
    }

    public LineEntity(int id, int startPointId, int endPointId) : this(id, [startPointId, endPointId], LineKind.Straight) { }

    public int Id { get; }
    public IReadOnlyList<int> PointIds { get; }
    public LineKind Kind { get; }

    public int StartPointId => PointIds[0];
    public int EndPointId => PointIds[^1];

    public bool Uses(int pointId) => PointIds.Contains(pointId);

    /// <summary>Cierto si es una recta entre esos dos puntos (en cualquier sentido).</summary>
    public bool Connects(int a, int b) =>
        Kind == LineKind.Straight && ((StartPointId == a && EndPointId == b) || (StartPointId == b && EndPointId == a));

    public bool Equals(LineEntity? other) =>
        other is not null && Id == other.Id && Kind == other.Kind && PointIds.SequenceEqual(other.PointIds);

    public override bool Equals(object? obj) => Equals(obj as LineEntity);

    public override int GetHashCode() => HashCode.Combine(Id, Kind, PointIds.Count, PointIds[0], PointIds[^1]);

    public override string ToString() => $"{Kind} {Id}: {string.Join("-", PointIds)}";

    /// <summary>Número mínimo de puntos válido para el tipo, o null si el número es correcto.</summary>
    public static string? ValidatePointCount(LineKind kind, int count) => kind switch
    {
        LineKind.Straight when count != 2 => "Una recta necesita exactamente dos puntos.",
        LineKind.Curve when count < 3 => "Una curva necesita al menos tres puntos.",
        _ => null,
    };
}
