using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Borra una línea y las piezas que la usan, como una sola operación.</summary>
public sealed class DeleteLineCommand(int lineId) : ICommand
{
    private LineEntity? line;
    private List<PieceEntity> removedPieces = [];

    public string Description => "Borrar línea";

    public void Do(PatternDocument doc)
    {
        line = doc.FindLine(lineId) ?? throw new ArgumentException($"La línea {lineId} no existe.");
        removedPieces = doc.Pieces.Where(p => p.UsesLine(lineId)).ToList();
        foreach (var p in removedPieces) doc.RemovePiece(p.Id);
        doc.RemoveLine(lineId);
    }

    public void Undo(PatternDocument doc)
    {
        doc.InsertLine(line!);
        foreach (var p in removedPieces) doc.InsertPiece(p);
    }
}
