using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Piezas que se mueven juntas (0.48).</summary>
public sealed record PieceGroup(string Name, IReadOnlyList<int> Pieces)
{
    public const int MaxName = 60;
}

/// <summary>Una línea de la pieza tal como estaba, en el sentido en que se recorre. <c>SeamMm</c>: su margen; null, si es de dentro.</summary>
public sealed record SnapshotLine(int LineId, string? Name, IReadOnlyList<Vec2> Points, IReadOnlyList<int> Corners, double? SeamMm)
{
    public IReadOnlyList<Vec2> Path => LineGeometry.Sample([.. Points], Corners.ToHashSet());
}

/// <summary>
/// Cómo estaba una pieza en la talla base (0.48), para compararla después. <c>Pose</c>: cómo estaba movida desde que se creó: así se puede poner
/// encima de la de ahora aunque se haya movido o girado.
/// </summary>
public sealed record PieceSnapshot(string When, Affine2 Pose, IReadOnlyList<SnapshotLine> Lines, IReadOnlyList<Vec2> Notches);
