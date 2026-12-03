using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class PieceEditsCutJoinTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PieceEditsCutJoinTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    private PieceEntity Rect(double x, double w, double h, string name = "Delantero")
    {
        var before = doc.Lines.Select(l => l.Id).ToHashSet();
        stack.Execute(Construct.Rectangle(new Vec2(x, 0), w, h));
        var create = new CreatePieceCommand(doc.Lines.Where(l => !before.Contains(l.Id)).Select(l => l.Id).ToArray(), name);
        stack.Execute(create);
        return doc.FindPiece(create.CreatedId)!;
    }

    [Fact]
    public void Cortar_un_rectangulo_en_dos()
    {
        var piece = Rect(0, 100, 200);
        var bottom = doc.Lines.First(l => piece.UsesLine(l.Id) && doc.LineVertices(l).All(p => Math.Abs(p.Y) < 1e-9));
        stack.Execute(new AddNotchCommand(piece.Id, bottom.Id, 20));
        stack.Execute(new AddNotchCommand(piece.Id, bottom.Id, 80));
        var hip = Construct.Line((null, new Vec2(10, 150)), (null, new Vec2(90, 150)));
        stack.Execute(hip);
        piece = doc.FindPiece(piece.Id)!;
        stack.Execute(new ApplyEditCommand("x", _ =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(piece.WithInternals([new InternalLine(hip.CreatedLineIds[0], false)]));
            return b;
        }));
        var cut = Construct.Line((null, new Vec2(40, -30)), (null, new Vec2(60, 230)));
        stack.Execute(cut);
        var before = State();
        var area = Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.Pieces[0])));
        stack.Execute(PieceEdits.Cut(doc, piece.Id, cut.CreatedLineIds[0], 12));
        Assert.Equal(2, doc.Pieces.Count);
        Assert.Equal(["Delantero-1", "Delantero-2"], doc.Pieces.Select(p => p.Name).Order().ToArray());
        var areas = doc.Pieces.Select(p => Math.Abs(Polygon.SignedArea(doc.PieceSewLine(p)))).ToArray();
        Assert.Equal(area, areas.Sum(), 6);
        Assert.All(doc.Pieces, p => Assert.Equal(4, p.Edges.Count));
        Assert.All(doc.Pieces, p => Assert.Single(p.Notches));
        Assert.All(doc.Pieces, p => Assert.Contains(12.0, p.SeamMm));
        Assert.Equal(1, doc.Pieces.Sum(p => p.Internals.Count));
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Linea_que_no_atraviesa_se_rechaza()
    {
        var piece = Rect(0, 100, 200);
        var half = Construct.Line((null, new Vec2(50, -30)), (null, new Vec2(50, 100)));
        stack.Execute(half);
        var e = Assert.Throws<ArgumentException>(() => PieceEdits.Cut(doc, piece.Id, half.CreatedLineIds[0], 10));
        Assert.Contains("lado a lado", e.Message);
    }

    [Fact]
    public void Corte_por_las_esquinas()
    {
        var piece = Rect(0, 100, 200);
        var diagonal = Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 200)));
        stack.Execute(diagonal);
        stack.Execute(PieceEdits.Cut(doc, piece.Id, diagonal.CreatedLineIds[0], 10));
        Assert.Equal(2, doc.Pieces.Count);
        Assert.All(doc.Pieces, p => Assert.Equal(3, p.Edges.Count));
    }

    [Fact]
    public void Unir_dos_piezas_con_lado_comun()
    {
        var left = Rect(0, 100, 200, "Izquierda");
        var shared = doc.Lines.First(l => left.UsesLine(l.Id) && doc.LineVertices(l).All(p => Math.Abs(p.X - 100) < 1e-9));
        var v = doc.LineVertices(shared);
        var low = v[0].Y < v[1].Y ? shared.StartPointId : shared.EndPointId;
        var high = low == shared.StartPointId ? shared.EndPointId : shared.StartPointId;
        var c = new AddGeometryCommand([new(180, 0), new(180, 200)],
            [(LineKind.Straight, [VertexRef.Existing(low), VertexRef.New(0)]),
             (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
             (LineKind.Straight, [VertexRef.New(1), VertexRef.Existing(high)])], "x");
        stack.Execute(c);
        var right = new CreatePieceCommand([shared.Id, .. c.CreatedLineIds], "Derecha");
        stack.Execute(right);
        var before = State();
        stack.Execute(PieceEdits.Join(doc, left.Id, right.CreatedId));
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal("Izquierda", piece.Name);
        Assert.Equal(6, piece.Edges.Count);
        Assert.Equal([new InternalLine(shared.Id, false)], piece.Internals);
        Assert.Equal(180 * 200, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(piece))), 6);
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Unir_sin_lado_comun_se_rechaza()
    {
        var a = Rect(0, 100, 200);
        var b = Rect(300, 100, 200);
        var e = Assert.Throws<ArgumentException>(() => PieceEdits.Join(doc, a.Id, b.Id));
        Assert.Contains("comparten", e.Message);
        Assert.Throws<ArgumentException>(() => PieceEdits.Join(doc, a.Id, a.Id));
    }
}
