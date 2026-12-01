using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Borra una pieza; sus líneas se quedan.</summary>
public sealed class DeletePieceCommand(int pieceId) : ICommand
{
    private PieceEntity? piece;

    public string Description => "Borrar pieza";

    public void Do(PatternDocument doc)
    {
        piece = doc.PieceOf(pieceId);
        doc.RemovePiece(pieceId);
    }

    public void Undo(PatternDocument doc) => doc.InsertPiece(piece!);
}
