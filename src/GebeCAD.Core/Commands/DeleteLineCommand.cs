using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Borra una línea y las piezas que la usan en su contorno, como una sola operación. Si la línea es
/// interna de una pieza, la pieza se queda (sin esa línea).
/// </summary>
public sealed class DeleteLineCommand(int lineId) : ICommand
{
    private LineEntity? line;
    private List<PieceEntity> removedPieces = [];
    private List<PieceEntity> changedPieces = [];

    public string Description => "Borrar línea";

    public void Do(PatternDocument doc)
    {
        line = doc.FindLine(lineId) ?? throw new ArgumentException($"La línea {lineId} no existe.");
        removedPieces = doc.Pieces.Where(p => p.UsesLine(lineId)).ToList();
        changedPieces = doc.Pieces.Where(p => !p.UsesLine(lineId) && p.UsesInternal(lineId)).ToList();
        foreach (var p in removedPieces) doc.RemovePiece(p.Id);
        foreach (var p in changedPieces) doc.ReplacePiece(p.WithInternals(p.Internals.Where(i => i.LineId != lineId).ToArray()));
        doc.RemoveLine(lineId);
    }

    public void Undo(PatternDocument doc)
    {
        doc.InsertLine(line!);
        foreach (var p in changedPieces) doc.ReplacePiece(p);
        foreach (var p in removedPieces) doc.InsertPiece(p);
    }
}
