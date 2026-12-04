using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pinzas: crear, trasladar y ajustar. Cada operación es un comando deshacible.</summary>
public static class Darts
{
    public static ICommand Create(PatternDocument doc, int pieceId, int lineId, Vec2 mouthClick, Vec2 apexClick,
        double mouthMm, double? lengthMm, double backoffMm, DartPress press, bool marks) => throw new NotImplementedException();
}
