using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>Dibujo para las pruebas de líneas de la 0.30.</summary>
public abstract class LinesFixture
{
    protected readonly PatternDocument Doc = new();
    protected readonly UndoStack Stack;

    protected LinesFixture() => Stack = new UndoStack(Doc);

    protected int Line(Vec2[] v, params int[] corners)
    {
        var kind = v.Length == 2 ? LineKind.Straight : LineKind.Curve;
        var c = AddGeometryCommand.WithCorners(v, [(kind, v.Select((_, i) => VertexRef.New(i)).ToArray(), corners)], "x");
        Stack.Execute(c);
        return c.CreatedLineIds[0];
    }

    /// <summary>Pieza de 160 × 100 con la esquina de abajo a la izquierda en el origen. Líneas: bajo, derecha, arriba, izquierda.</summary>
    protected (int Piece, int[] Lines) Box(double seam = 10)
    {
        var rect = Construct.Rectangle(new Vec2(0, 0), 160, 100);
        Stack.Execute(rect);
        var piece = new CreatePieceCommand(rect.CreatedLineIds, "Pieza", seam);
        Stack.Execute(piece);
        return (piece.CreatedId, [.. rect.CreatedLineIds]);
    }

    protected Vec2 Start(int line) => Doc.PointOf(Doc.LineOf(line).StartPointId).Position;
    protected Vec2 End(int line) => Doc.PointOf(Doc.LineOf(line).EndPointId).Position;
    protected double Length(int line) => Doc.LineLength(Doc.LineOf(line));
    protected double Area(int piece) => Math.Abs(Polygon.SignedArea(Doc.PieceSewLine(Doc.PieceOf(piece))));
    protected static void Near(Vec2 expected, Vec2 actual, double tolerance = 0.01) =>
        Assert.True(actual.NearlyEquals(expected, tolerance), $"Esperado {expected}, sale {actual}");
}
