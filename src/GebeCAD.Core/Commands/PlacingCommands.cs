using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia la lista de posiciones guardadas (0.35).</summary>
public sealed class SetPositionsCommand(string description, IReadOnlyList<SavedPosition> positions) : ICommand
{
    private IReadOnlyList<SavedPosition>? before;

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        before = doc.Positions;
        doc.SetPositions(positions);
    }

    public void Undo(PatternDocument doc) => doc.SetPositions(before!);
}

/// <summary>Ancla las piezas que están sueltas y suelta las ancladas (0.35).</summary>
public sealed class AnchorPiecesCommand(IReadOnlyCollection<int> pieceIds) : ICommand
{
    private int[]? before;

    public string Description => "Anclar pieza";

    public void Do(PatternDocument doc)
    {
        var ids = pieceIds.Where(id => doc.FindPiece(id) is not null).ToHashSet();
        if (ids.Count == 0) throw new ArgumentException("Elige la pieza que quieres anclar o soltar.");
        before = doc.Pieces.Select(p => p.Id).Where(doc.IsAnchored).ToArray();
        doc.SetAnchored(before.Except(ids).Concat(ids.Except(before)));
    }

    public void Undo(PatternDocument doc) => doc.SetAnchored(before!);
}
