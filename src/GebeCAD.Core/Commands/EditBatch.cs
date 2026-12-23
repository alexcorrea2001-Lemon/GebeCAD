using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Conjunto de cambios que se aplican juntos al documento (los construyen las operaciones de
/// Modificar). Lo aplica y lo deshace <see cref="ApplyEditCommand"/>.
/// </summary>
public sealed class EditBatch
{
    public List<(int Id, Vec2 Position, IReadOnlyList<Vec2>? Grade)> AddedPoints { get; } = [];
    public Dictionary<int, Vec2> MovedPoints { get; } = [];

    /// <summary>Puntos que cambian de regla de escalado (null = sin regla).</summary>
    public Dictionary<int, IReadOnlyList<Vec2>?> Regraded { get; } = [];

    /// <summary>
    /// Puntos que giran, se reflejan o son copia de otro (0.45): de cuál salen y cómo cambian las direcciones. Los arreglos que los mueven giran con ellos.
    /// </summary>
    public Dictionary<int, (int From, Func<Vec2, Vec2> Turn)> Turned { get; } = [];
    public HashSet<int> RemovedPoints { get; } = [];
    public List<LineEntity> AddedLines { get; } = [];
    public List<LineEntity> ReplacedLines { get; } = [];
    public HashSet<int> RemovedLines { get; } = [];
    public List<PieceEntity> AddedPieces { get; } = [];
    public List<PieceEntity> ReplacedPieces { get; } = [];
    public HashSet<int> RemovedPieces { get; } = [];

    /// <summary>Piezas cuyo encogido cambia (0.34); null = ya no tienen.</summary>
    public Dictionary<int, Affine2?> Shrinks { get; } = [];

    /// <summary>Piezas que se mueven enteras (0.35): su posición desde que se crearon.</summary>
    public Dictionary<int, Affine2> Poses { get; } = [];

    /// <summary>Datos de puntos y piezas que cambian (0.37).</summary>
    public Dictionary<int, PointInfo> PointInfos { get; } = [];
    public Dictionary<int, PieceInfo> PieceInfos { get; } = [];

    /// <summary>Piezas que se pliegan (0.38); null = se despliegan.</summary>
    public Dictionary<int, PieceFold?> Folds { get; } = [];

    /// <summary>Aviso para la barra de estado (por ejemplo, cuántos puntos se han quitado), o null.</summary>
    public string? Note { get; set; }

    public bool IsEmpty =>
        AddedPoints.Count == 0 && MovedPoints.Count == 0 && Regraded.Count == 0 && RemovedPoints.Count == 0 && AddedLines.Count == 0
        && ReplacedLines.Count == 0 && RemovedLines.Count == 0 && AddedPieces.Count == 0 && ReplacedPieces.Count == 0 && RemovedPieces.Count == 0 && Shrinks.Count == 0 && Poses.Count == 0 && PointInfos.Count == 0 && PieceInfos.Count == 0 && Folds.Count == 0;

    /// <summary>Reserva un identificador nuevo del documento.</summary>
    public int NewId(PatternDocument doc) => doc.AllocateId();

    /// <summary>Posición de un punto tal como quedará: añadido, movido o la actual.</summary>
    public Vec2 PositionOf(PatternDocument doc, int pointId)
    {
        if (MovedPoints.TryGetValue(pointId, out var moved)) return moved;
        foreach (var p in AddedPoints) if (p.Id == pointId) return p.Position;
        return doc.PointOf(pointId).Position;
    }

    /// <summary>Línea tal como quedará (reemplazada o añadida), o la actual; null si se borra o no existe.</summary>
    public LineEntity? LineOf(PatternDocument doc, int lineId)
    {
        if (RemovedLines.Contains(lineId)) return null;
        var replaced = ReplacedLines.FindLast(l => l.Id == lineId) ?? AddedLines.FindLast(l => l.Id == lineId);
        return replaced ?? doc.FindLine(lineId);
    }
}
