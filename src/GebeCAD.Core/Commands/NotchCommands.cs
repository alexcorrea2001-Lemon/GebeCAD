using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Cambia la tabla de piquetes del documento.</summary>
public sealed class SetNotchTypesCommand(IReadOnlyList<NotchType> types) : ICommand
{
    private IReadOnlyList<NotchType>? before;

    public string Description => "Tabla de piquetes";

    public void Do(PatternDocument doc)
    {
        if (NotchType.Validate(types) is { } error) throw new ArgumentException(error);
        var used = doc.Pieces.SelectMany(p => p.Notches).Select(n => n.Type).DefaultIfEmpty(1).Max();
        if (used > types.Count) throw new ArgumentException($"Hay piquetes del número {used} puestos en una pieza: no se puede quitar de la tabla.");
        before = doc.NotchTypes;
        doc.SetNotchTypes(types.Select(t => t.Clean).ToArray());
    }

    public void Undo(PatternDocument doc) => doc.SetNotchTypes(before!);
}

/// <summary>Cambia el número y el ángulo de un piquete.</summary>
public sealed class ChangeNotchCommand(int pieceId, int index, int type, double angleDeg) : PieceEditCommand(pieceId)
{
    public override string Description => "Cambiar piquete";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Notches.Count, "piquete");
        AddNotchCommand.CheckStyle(doc, type, angleDeg);
        return piece.WithNotches(piece.Notches.Select((n, i) => i == index ? n with { Type = type, AngleDeg = angleDeg } : n).ToArray());
    }
}

public sealed class RemoveNotchCommand(int pieceId, int index) : PieceEditCommand(pieceId)
{
    public override string Description => "Quitar piquete";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Notches.Count, "piquete");
        return piece.WithNotches(piece.Notches.Where((_, i) => i != index).ToArray());
    }
}

/// <summary>
/// Piquete donde una línea cruza el contorno, o lo cruzaría si se alargara. Si después se mueve cualquiera de las dos,
/// el piquete sigue al cruce.
/// </summary>
public sealed class AddCrossNotchCommand(int pieceId, int lineId, int crossLineId, int type, double angleDeg = 0) : PieceEditCommand(pieceId)
{
    public override string Description => "Piquete en cruce";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (!piece.UsesLine(lineId)) throw new ArgumentException("El piquete debe ir en el contorno de la pieza.");
        if (lineId == crossLineId) throw new ArgumentException("Elige otra línea: la que cruza el contorno.");
        doc.LineOf(crossLineId);
        if (doc.CrossAlong(lineId, crossLineId) is not double along)
            throw new ArgumentException("Esas dos líneas no se cruzan, ni alargándolas.");
        return AddNotchCommand.Add(doc, piece, new Notch(lineId, along, false, type, angleDeg, crossLineId));
    }
}

/// <summary>Pone una X: un punto que se ve siempre, para tomar referencias. Dentro de una pieza, se mueve con ella.</summary>
public sealed class AddMarkCommand(Vec2 position) : ICommand
{
    private readonly AddPointCommand add = new(position);

    public int CreatedId => add.CreatedId;

    public string Description => "Marcar punto";

    public void Do(PatternDocument doc)
    {
        add.Do(doc);
        doc.SetMarked(doc.MarkedPoints.Append(add.CreatedId));
    }

    public void Undo(PatternDocument doc)
    {
        doc.SetMarked(doc.MarkedPoints.Where(id => id != add.CreatedId));
        add.Undo(doc);
    }
}
