using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>
/// 0.27: una pinza en un borde curvo no debe llenar la pieza de puntos (vídeo del 19 dic). La curva conserva su
/// forma, pero con pocos puntos nuevos, y no quedan puntos sueltos donde estaba la boca.
/// </summary>
public class DartCurveTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public DartCurveTests() => stack = new UndoStack(doc);

    /// <summary>Pieza como la del vídeo: abajo y a la izquierda rectas; arriba y a la derecha una sola curva con la esquina redondeada.</summary>
    private (int Piece, int Curve, IReadOnlyList<Vec2> CurveShape, int[] Straight) Piece()
    {
        Vec2[] pts = [new(0, 0), new(400, 0), new(400, 250), new(360, 370), new(250, 400), new(0, 400)];
        (LineKind, IReadOnlyList<VertexRef>)[] lines =
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
            (LineKind.Curve, [VertexRef.New(1), VertexRef.New(2), VertexRef.New(3), VertexRef.New(4), VertexRef.New(5)]),
            (LineKind.Straight, [VertexRef.New(5), VertexRef.New(0)]),
        ];
        var add = new AddGeometryCommand(pts, lines, "x");
        stack.Execute(add);
        var create = new CreatePieceCommand(add.CreatedLineIds);
        stack.Execute(create);
        var curve = add.CreatedLineIds[1];
        return (create.CreatedId, curve, doc.LinePolyline(doc.LineOf(curve)), [add.CreatedLineIds[0], add.CreatedLineIds[2]]);
    }

    private void AddDart(int piece, int curve) =>
        stack.Execute(Darts.Create(doc, piece, curve, new Vec2(330, 385), new Vec2(300, 300), 20, 100, 0, DartPress.TowardA, false));

    [Fact]
    public void Pinza_en_curva_añade_pocos_puntos()
    {
        var (piece, curve, _, _) = Piece();
        var before = doc.Points.Count;
        AddDart(piece, curve);
        // Nuevos: los dos extremos de la boca y el ápice, más unos pocos para conservar la curva (antes, unos 20).
        Assert.InRange(doc.Points.Count - before, 3, 12);
    }

    [Fact]
    public void Pinza_en_curva_no_deja_puntos_sueltos()
    {
        var (piece, curve, _, _) = Piece();
        AddDart(piece, curve);
        var used = doc.Lines.SelectMany(l => l.PointIds).ToHashSet();
        Assert.All(doc.Points, p => Assert.Contains(p.Id, used));
    }

    [Fact]
    public void Pinza_en_curva_conserva_la_forma()
    {
        var (piece, curve, shape, straight) = Piece();
        AddDart(piece, curve);
        var p = doc.PieceOf(piece);
        var dart = DartGeometry.Shape(doc, p, p.Darts[0]);
        var skip = new HashSet<int>(straight) { p.Darts[0].LegALineId, p.Darts[0].LegBLineId };
        foreach (var edge in p.Edges.Where(e => !skip.Contains(e.LineId)))
            foreach (var q in doc.LinePolyline(doc.LineOf(edge.LineId)))
                Assert.True(Polyline.Closest(shape, q).Distance <= 0.5, $"El borde se aleja de la curva en {q} (pinza en {dart.Apex}).");
    }
}
