using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Medidas de una pinza calculadas de sus puntos. A y B siguen el recorrido de la pieza: <c>MouthA</c> es el
/// extremo de boca de la pata A (la que llega al ápice) y <c>MouthB</c> el de la pata B (la que sale de él).
/// </summary>
public readonly record struct DartShape(Vec2 Apex, Vec2 MouthA, Vec2 MouthB, Vec2 MouthCenter, double MouthMm, double LengthMm, double AngleRad, int LegAIndex);

public static class DartGeometry
{
    public static DartShape Shape(PatternDocument doc, PieceEntity piece, Dart dart) => throw new NotImplementedException();

    public static string? Problem(PatternDocument doc, PieceEntity piece, Dart dart) => throw new NotImplementedException();
}
