using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Margen en cuña: de una medida en el inicio de la línea a otra en su final.</summary>
public sealed class SetSeamTaperCommand(int pieceId, int lineId, double startMm, double endMm) : PieceEditCommand(pieceId)
{
    public override string Description => "Margen en cuña";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if ((PieceEntity.ValidateSeam(startMm) ?? PieceEntity.ValidateSeam(endMm)) is { } error) throw new ArgumentException(error);
        var i = piece.EdgeIndexOf(lineId);
        if (i < 0) throw new ArgumentException("Ese tramo no es de la pieza.");
        var plain = piece.WithSeams(piece.SeamMm.Select((s, k) => k == i ? Math.Max(startMm, endMm) : s).ToArray());
        var style = plain.Style with { Tapers = plain.Style.Tapers.Where(t => t.LineId != lineId).ToArray() };
        return plain.WithStyle(startMm == endMm ? style : style.With(new SeamTaper(lineId, startMm, endMm)));
    }
}

/// <summary>Pone o cambia esquinas del margen.</summary>
public sealed class SetCornersCommand(int pieceId, IReadOnlyList<SeamCorner> corners) : PieceEditCommand(pieceId)
{
    public override string Description => corners.Count == 1 ? "Esquina del margen" : "Esquinas del margen";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        var style = piece.Style with { CornersOff = false };
        foreach (var c in corners)
        {
            if (doc.CornerIndex(piece, c.PointId) < 0) throw new ArgumentException("Haz clic en una esquina del contorno de la pieza.");
            AddNotchCommand.CheckStyle(doc, c.NotchType, 0);
            style = style.With(c);
        }
        return piece.WithStyle(style);
    }
}

/// <summary>Quita de la vista el margen, o deja las esquinas normales sin perder las especiales.</summary>
public sealed class SetSeamViewCommand(int pieceId, bool cornersOff, bool hidden) : PieceEditCommand(pieceId)
{
    public override string Description => "Ver margen";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece) => piece.WithStyle(piece.Style with { CornersOff = cornersOff, Hidden = hidden });
}

/// <summary>Cambia la tabla de costuras del documento.</summary>
public sealed class SetSeamTableCommand(IReadOnlyList<SeamRow> rows) : ICommand
{
    private IReadOnlyList<SeamRow>? before;

    public string Description => "Tabla de costuras";

    public void Do(PatternDocument doc)
    {
        if (SeamRow.Validate(rows) is { } error) throw new ArgumentException(error);
        before = doc.SeamTable;
        doc.SetSeamTable(rows.Select(r => r with { Name = r.Name.Trim() }).ToArray());
    }

    public void Undo(PatternDocument doc) => doc.SetSeamTable(before!);
}
