using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Fruncidos: añadir la tela que falta para el largo a fruncir y dejar sus marcas.</summary>
public static class Gathers
{
    public static SequenceCommand Create(PatternDocument doc, int pieceId, Vec2 start, Vec2 end, double gatheredMm, double? finalMm,
        int? targetLineId, int? cuts, bool fan, bool basting) => throw new NotImplementedException($"{fan}{basting}");
}
