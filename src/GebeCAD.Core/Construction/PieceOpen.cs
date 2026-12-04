using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Puntos y puentes que deja una apertura: los fijos (p1, p2), los movidos (p1′, p2′) y los puentes p1→p1′ y p2′→p2.</summary>
public sealed record OpenResult(int FixedStartPointId, int FixedEndPointId, int MovedStartPointId, int MovedEndPointId, IReadOnlyList<int> BridgeLineIds);

/// <summary>Abrir una pieza por una línea: un lado se queda y el otro se separa con un movimiento rígido.</summary>
public static class PieceOpen
{
    public static SequenceCommand Open(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, double amountStartMm, double amountEndMm,
        Action<OpenResult>? done = null) => throw new NotImplementedException();
}
