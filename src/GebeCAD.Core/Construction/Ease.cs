using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pieza que recibe holgura: su línea de referencia (pecho, cadera…), las líneas de su costado o costados y su parte.</summary>
public sealed record EasePiece(int PieceId, int ReferenceLineId, IReadOnlyList<int> SideLineIds, double? Percent, double? ForcedMm);

public enum EaseMode
{
    Gradual,
    Uniform,
    Span,
}

/// <summary>Lo que recibe cada costado de una pieza (mm).</summary>
public sealed record EaseShare(int PieceId, double PerSideMm, bool Forced);

public static class Ease
{
    public static IReadOnlyList<EaseShare> Plan(IReadOnlyList<EasePiece> pieces, double totalMm) => throw new NotImplementedException();

    public static bool IsHalfPattern(PatternDocument doc, PieceEntity piece, IReadOnlyList<int> sideLineIds) => throw new NotImplementedException();

    public static ICommand Apply(PatternDocument doc, IReadOnlyList<EasePiece> pieces, double totalMm, EaseMode mode, (Vec2 A, Vec2 B)? span = null) =>
        throw new NotImplementedException($"{mode}{span}");
}
