using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class LineEditsJoinTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public LineEditsJoinTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    private int[] Chain(params (bool Curve, Vec2[] Points)[] parts)
    {
        // Encadena líneas: cada una empieza donde acabó la anterior.
        var ids = new List<int>();
        int? last = null;
        foreach (var (curve, pts) in parts)
        {
            var refs = new List<VertexRef>();
            var news = new List<Vec2>();
            foreach (var (p, i) in pts.Select((p, i) => (p, i)))
            {
                if (i == 0 && last is int l) refs.Add(VertexRef.Existing(l));
                else { refs.Add(VertexRef.New(news.Count)); news.Add(p); }
            }
            var c = new AddGeometryCommand(news, [(curve ? LineKind.Curve : LineKind.Straight, refs)], "x");
            stack.Execute(c);
            var line = doc.FindLine(c.CreatedLineIds[0])!;
            last = line.EndPointId;
            ids.Add(line.Id);
        }
        return ids.ToArray();
    }

    [Fact]
    public void Dos_rectas_en_L_quedan_igual()
    {
        var ids = Chain((false, [new(0, 0), new(10, 0)]), (false, [new(10, 0), new(10, 10)]));
        var before = State();
        stack.Execute(LineEdits.Join(doc, ids));
        var line = Assert.Single(doc.Lines);
        Assert.Equal(ids[0], line.Id);
        Assert.Equal(3, line.PointIds.Count);
        Assert.True(line.IsCorner(1));
        Assert.Equal(3, doc.LinePolyline(line).Count);
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Curva_y_recta_dibujada_al_reves()
    {
        var ids = Chain((true, [new(0, 0), new(30, 20), new(60, 0)]));
        var curve = doc.FindLine(ids[0])!;
        var poly = doc.LinePolyline(curve).ToArray();
        var c = new AddGeometryCommand([new(100, 0)], [(LineKind.Straight, [VertexRef.New(0), VertexRef.Existing(curve.EndPointId)])], "x");
        stack.Execute(c);
        stack.Execute(LineEdits.Join(doc, [ids[0], c.CreatedLineIds[0]]));
        var line = Assert.Single(doc.Lines);
        var joined = doc.LinePolyline(line);
        Assert.Equal(60 + 40, doc.LineLength(line) - Polyline.Length(poly) + 60, 6);
        Assert.True(joined[^1].NearlyEquals(new(100, 0)));
        for (var i = 0; i < poly.Length; i++) Assert.True(joined[i].NearlyEquals(poly[i], 1e-9));
    }

    [Fact]
    public void Tres_lineas()
    {
        var ids = Chain((false, [new(0, 0), new(10, 0)]), (false, [new(10, 0), new(20, 5)]), (true, [new(20, 5), new(30, 15), new(40, 10)]));
        stack.Execute(LineEdits.Join(doc, ids));
        var line = Assert.Single(doc.Lines);
        Assert.Equal(5, line.PointIds.Count);
        Assert.Equal([1, 2], line.Corners.ToArray());
    }

    [Fact]
    public void No_seguidas_se_rechaza()
    {
        var a = Chain((false, [new(0, 0), new(10, 0)]));
        var b = Chain((false, [new(50, 0), new(60, 0)]));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.Join(doc, [a[0], b[0]])));
        Assert.Contains("seguidas", e.Message);
    }

    [Fact]
    public void Cerrar_sobre_si_misma_se_rechaza()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 10, 10));
        var ids = doc.Lines.Select(l => l.Id).ToArray();
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.Join(doc, ids)));
        Assert.Contains("cerrar", e.Message);
    }

    [Fact]
    public void Contorno_de_pieza_conserva_los_piquetes()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var create = new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray());
        stack.Execute(create);
        var piece = doc.Pieces[0];
        var a = doc.FindLine(piece.Edges[0].LineId)!;
        var b = doc.FindLine(piece.Edges[1].LineId)!;
        stack.Execute(new AddNotchCommand(piece.Id, a.Id, 30));
        stack.Execute(new AddNotchCommand(piece.Id, b.Id, 20));
        piece = doc.Pieces[0];
        var notches = piece.Notches.Select(n => doc.NotchGeometry(piece, n).Outer).ToArray();
        stack.Execute(LineEdits.Join(doc, [a.Id, b.Id]));
        piece = doc.Pieces[0];
        Assert.Equal(3, piece.Edges.Count);
        var after = piece.Notches.Select(n => doc.NotchGeometry(piece, n).Outer).ToArray();
        Assert.Equal(2, after.Length);
        foreach (var n in notches) Assert.Contains(after, x => x.NearlyEquals(n, 1e-6));
    }

    [Fact]
    public void Pieza_con_solo_parte_de_las_lineas_se_rechaza()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var rect = doc.Lines.ToArray();
        var corner = rect[0].EndPointId;
        var c = new AddGeometryCommand([new(150, -30)], [(LineKind.Straight, [VertexRef.Existing(corner), VertexRef.New(0)])], "x");
        stack.Execute(c);
        stack.Execute(new CreatePieceCommand(rect.Select(l => l.Id).ToArray(), "Espalda"));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.Join(doc, [rect[0].Id, c.CreatedLineIds[0]])));
        Assert.Contains("Espalda", e.Message);
    }
}
