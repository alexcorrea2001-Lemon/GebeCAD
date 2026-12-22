using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Base de los comandos que modifican una pieza: guardan la versión anterior para deshacer.</summary>
public abstract class PieceEditCommand(int pieceId) : ICommand
{
    private PieceEntity? before;
    private PieceEntity? after;

    public abstract string Description { get; }

    /// <summary>Devuelve la pieza modificada o lanza ArgumentException si el cambio no es válido.</summary>
    protected abstract PieceEntity Apply(PatternDocument doc, PieceEntity piece);

    public void Do(PatternDocument doc)
    {
        before = doc.PieceOf(pieceId);
        after ??= Apply(doc, before);
        doc.ReplacePiece(after);
    }

    public void Undo(PatternDocument doc) => doc.ReplacePiece(before!);
}

/// <summary>Margen de costura de un tramo (o de todos si <c>edgeIndex</c> es null).</summary>
public sealed class SetSeamCommand(int pieceId, int? edgeIndex, double seamMm) : PieceEditCommand(pieceId)
{
    public override string Description => "Margen de costura";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (PieceEntity.ValidateSeam(seamMm) is { } error) throw new ArgumentException(error);
        if (edgeIndex is int i && (i < 0 || i >= piece.Edges.Count)) throw new ArgumentException("Ese tramo no es de la pieza.");
        var seams = piece.SeamMm.Select((s, k) => edgeIndex is null || k == edgeIndex ? seamMm : s).ToArray();
        return piece.WithSeams(seams);
    }
}

public sealed class AddNotchCommand(int pieceId, int lineId, double alongMm, bool bisector = false, int type = 1, double angleDeg = 0) : PieceEditCommand(pieceId)
{
    public override string Description => "Piquete";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (!piece.UsesLine(lineId)) throw new ArgumentException("El piquete debe ir en el contorno de la pieza.");
        var length = doc.LineLength(doc.LineOf(lineId));
        if (!double.IsFinite(alongMm)) throw new ArgumentException("Posición de piquete no válida.");
        var along = Math.Clamp(alongMm, 0, length);
        if (bisector)
        {
            // En la mitad del ángulo: solo en una esquina (un extremo de la línea).
            if (along > 0.5 && along < length - 0.5)
                throw new ArgumentException("El piquete en la mitad del ángulo va en una esquina: haz clic en el extremo de la línea.");
            along = along <= 0.5 ? 0 : length;
        }
        return Add(doc, piece, new Notch(lineId, along, bisector, type, angleDeg));
    }

    /// <summary>Número que esté en la tabla y una inclinación que no se tumbe sobre el borde.</summary>
    internal static void CheckStyle(PatternDocument doc, int type, double angleDeg)
    {
        if (type < 1 || type > doc.NotchTypes.Count) throw new ArgumentException($"El piquete {type} no está en la tabla de piquetes.");
        if (!(Math.Abs(angleDeg) <= 80)) throw new ArgumentException("El ángulo del piquete va de −80 a 80° (0 = perpendicular al borde).");
    }

    internal static PieceEntity Add(PatternDocument doc, PieceEntity piece, Notch notch)
    {
        CheckStyle(doc, notch.Type, notch.AngleDeg);
        // Comparar por posición real: una esquina es el final de una línea y el inicio de la siguiente.
        var position = GebeCAD.Core.Geometry.Polyline.AtDistance(doc.LinePolyline(doc.LineOf(notch.LineId)), notch.AlongMm).Point;
        if (piece.Notches.Any(n =>
                GebeCAD.Core.Geometry.Polyline.AtDistance(doc.LinePolyline(doc.LineOf(n.LineId)), n.AlongMm).Point.DistanceTo(position) < 0.5))
            throw new ArgumentException("Ya hay un piquete en ese sitio.");
        return piece.WithNotches([.. piece.Notches, notch]);
    }
}

public sealed class SetGrainCommand(int pieceId, GebeCAD.Core.Geometry.Vec2 start, GebeCAD.Core.Geometry.Vec2 end) : PieceEditCommand(pieceId)
{
    public override string Description => "Línea de hilo";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (!start.IsWithinLimits || !end.IsWithinLimits) throw new ArgumentException("Posición de la línea de hilo no válida.");
        if (start.DistanceTo(end) < 1) throw new ArgumentException("La línea de hilo es demasiado corta.");
        return piece.WithGrain(start, end);
    }
}

public sealed class RenamePieceCommand(int pieceId, string name) : PieceEditCommand(pieceId)
{
    public override string Description => "Renombrar pieza";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (PieceEntity.ValidateName(name) is { } error) throw new ArgumentException(error);
        return piece.WithName(name.Trim());
    }
}

/// <summary>Lado hacia el que se plancha una pinza de la pieza.</summary>
public sealed class SetDartPressCommand(int pieceId, int dartIndex, DartPress press) : PieceEditCommand(pieceId)
{
    public override string Description => "Planchado de la pinza";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (dartIndex < 0 || dartIndex >= piece.Darts.Count) throw new ArgumentException("Elige una pinza de la pieza.");
        return piece.WithDarts(piece.Darts.Select((d, i) => i == dartIndex ? d with { Press = press } : d).ToArray());
    }
}
