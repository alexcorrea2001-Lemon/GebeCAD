using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Borra un punto, las líneas que lo usan y las piezas que usan esas líneas, como una sola operación.</summary>
public sealed class DeletePointCommand(int pointId) : ICommand
{
    private PointEntity? point;
    private List<LineEntity> removedLines = [];
    private List<PieceEntity> removedPieces = [];

    public string Description => "Borrar punto";

    public void Do(PatternDocument doc)
    {
        point = doc.PointOf(pointId);
        removedLines = doc.Lines.Where(l => l.Uses(pointId)).ToList();
        removedPieces = doc.Pieces.Where(p => removedLines.Any(l => p.UsesLine(l.Id))).ToList();
        foreach (var p in removedPieces) doc.RemovePiece(p.Id);
        foreach (var l in removedLines) doc.RemoveLine(l.Id);
        doc.RemovePoint(pointId);
    }

    public void Undo(PatternDocument doc)
    {
        doc.InsertPoint(point!);
        foreach (var l in removedLines) doc.InsertLine(l);
        foreach (var p in removedPieces) doc.InsertPiece(p);
    }
}
