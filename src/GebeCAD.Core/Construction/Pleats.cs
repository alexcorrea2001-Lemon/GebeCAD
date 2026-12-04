using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pliegues: abrir la pieza (o solo marcar) y dejar sus líneas, piquetes y taladros.</summary>
public static class Pleats
{
    public static ICommand Create(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, PleatKind kind, PleatReach reach,
        double depthMm, double? depthEndMm, double? sewnMm, PleatSide side, bool markOnly) =>
        throw new NotImplementedException($"{kind}{reach}{side}");
}
