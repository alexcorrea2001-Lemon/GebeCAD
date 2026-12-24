using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Comprobaciones comunes de taladros y anotaciones.</summary>
internal static class PieceMarks
{
    public static void Inside(PatternDocument doc, PieceEntity piece, Vec2 p, string what)
    {
        if (!p.IsWithinLimits || !Polygon.Contains(doc.PieceSewLine(piece), p))
            throw new ArgumentException($"{what} debe ir dentro de la pieza.");
    }

    public static void Index(int index, int count, string what)
    {
        if (index < 0 || index >= count) throw new ArgumentException($"Ese {what} no es de la pieza.");
    }
}

public sealed class AddDrillCommand(int pieceId, Vec2 position, double diameterMm, bool oneSide = false) : PieceEditCommand(pieceId)
{
    public override string Description => "Taladro";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (PieceEntity.ValidateDrill(diameterMm) is { } error) throw new ArgumentException(error);
        PieceMarks.Inside(doc, piece, position, "El taladro");
        if (piece.Drills.Any(d => d.Position.DistanceTo(position) < 0.5)) throw new ArgumentException("Ya hay un taladro en ese sitio.");
        return piece.WithDrills([.. piece.Drills, new Drill(position, diameterMm) { OneSide = oneSide }]);
    }
}

/// <summary>En una pieza simétrica (0.54), que ese taladro vaya solo en la mitad dibujada, o en las dos.</summary>
public sealed class SetDrillSideCommand(int pieceId, int index, bool oneSide) : PieceEditCommand(pieceId)
{
    public override string Description => "Taladro en un lado";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Drills.Count, "taladro");
        return piece.WithDrills([.. piece.Drills.Select((d, i) => i == index ? d with { OneSide = oneSide } : d)]);
    }
}

public sealed class MoveDrillCommand(int pieceId, int index, Vec2 position) : PieceEditCommand(pieceId)
{
    public override string Description => "Mover taladro";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Drills.Count, "taladro");
        PieceMarks.Inside(doc, piece, position, "El taladro");
        return piece.WithDrills(piece.Drills.Select((d, i) => i == index ? d with { Position = position } : d).ToArray());
    }
}

public sealed class RemoveDrillCommand(int pieceId, int index) : PieceEditCommand(pieceId)
{
    public override string Description => "Quitar taladro";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Drills.Count, "taladro");
        return piece.WithDrills(piece.Drills.Where((_, i) => i != index).ToArray());
    }
}

public sealed class AddAnnotationCommand(int pieceId, Vec2 position, string text, double heightMm, double angleDeg = 0) : PieceEditCommand(pieceId)
{
    public override string Description => "Anotación";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        if (PieceEntity.ValidateAnnotation(text, heightMm) is { } error) throw new ArgumentException(error);
        if (!double.IsFinite(angleDeg)) throw new ArgumentException("Ángulo no válido.");
        PieceMarks.Inside(doc, piece, position, "La anotación");
        return piece.WithAnnotations([.. piece.Annotations, new Annotation(position, text.Trim(), heightMm, PieceEntity.NormalizeAngle(angleDeg))]);
    }
}

public sealed class MoveAnnotationCommand(int pieceId, int index, Vec2 position) : PieceEditCommand(pieceId)
{
    public override string Description => "Mover anotación";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Annotations.Count, "texto");
        PieceMarks.Inside(doc, piece, position, "La anotación");
        return piece.WithAnnotations(piece.Annotations.Select((a, i) => i == index ? a with { Position = position } : a).ToArray());
    }
}

public sealed class RemoveAnnotationCommand(int pieceId, int index) : PieceEditCommand(pieceId)
{
    public override string Description => "Quitar anotación";

    protected override PieceEntity Apply(PatternDocument doc, PieceEntity piece)
    {
        PieceMarks.Index(index, piece.Annotations.Count, "texto");
        return piece.WithAnnotations(piece.Annotations.Where((_, i) => i != index).ToArray());
    }
}
