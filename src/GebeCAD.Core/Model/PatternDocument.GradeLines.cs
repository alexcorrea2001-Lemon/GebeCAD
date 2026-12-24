using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Más de una línea de hilo por pieza (0.54): las de dentro con la etiqueta G. Un punto puede escalar contando desde una de ellas: sus números van a lo
/// largo de esa línea y de través, no en horizontal y en vertical. En <see cref="PointEntity.Grade"/> está siempre lo que se mueve de verdad.
/// </summary>
public sealed partial class PatternDocument
{
    /// <summary>Las líneas de hilo de más de la pieza, en orden: la primera es el «Hilo 1».</summary>
    public IReadOnlyList<LineEntity> GradeLinesOf(PieceEntity piece) =>
        [.. piece.Internals.Select(i => FindLine(i.LineId)).OfType<LineEntity>().Where(l => l.Label == LineLabels.Grain)];

    /// <summary>La línea con la que escala el punto, o null si crece en horizontal y en vertical.</summary>
    public LineEntity? GradeLineOf(int pointId) => InfoOfPoint(pointId).GrainLineId is int id && FindLine(id) is { Label: LineLabels.Grain } line ? line : null;

    /// <summary>Hacia dónde va esa línea (radianes, de su principio a su fin).</summary>
    public double DirectionOf(LineEntity line)
    {
        var d = PointOf(line.EndPointId).Position - PointOf(line.StartPointId).Position;
        return d.Length < 1e-9 ? 0 : Math.Atan2(d.Y, d.X);
    }

    /// <summary>Giro que lleva los números del punto a lo que se mueve en el dibujo.</summary>
    public Affine2 GradeAxisOf(int pointId) => GradeLineOf(pointId) is { } line ? Affine2.Rotation(Vec2.Zero, DirectionOf(line)) : Affine2.Identity;

    /// <summary>Lo que crece el punto en cada salto, contado con su línea de hilo.</summary>
    public IReadOnlyList<Vec2>? GradeNumbersOf(int pointId)
    {
        if (PointOf(pointId).Grade is not { } grade) return null;
        if (GradeLineOf(pointId) is null) return grade;
        var back = GradeAxisOf(pointId).Inverse();
        return [.. grade.Select(back.Linear)];
    }
}
