using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class LineEditsSplitTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public LineEditsSplitTests() => stack = new UndoStack(doc);

    private string State() =>
        string.Join(";", doc.Points.Select(p => $"{p.Id}:{p.Position}")) + "|" + string.Join(";", doc.Lines) + "|" + string.Join(";", doc.Pieces);

    private LineEntity Line(params Vec2[] v)
    {
        var kind = v.Length == 2 ? LineKind.Straight : LineKind.Curve;
        var c = new AddGeometryCommand(v, [(kind, v.Select((_, i) => VertexRef.New(i)).ToArray())], "x");
        stack.Execute(c);
        return doc.FindLine(c.CreatedLineIds[0])!;
    }

    private LineEntity Bottom() => doc.Lines.First(l => doc.LineVertices(l).All(p => Math.Abs(p.Y) < 1e-9));

    [Fact]
    public void Recta_cortada_desde_el_fin()
    {
        var line = Line(new(0, 0), new(100, 0));
        var before = State();
        stack.Execute(LineEdits.Split(doc, line.Id, false, 30));
        Assert.Equal(2, doc.Lines.Count);
        var a = doc.FindLine(line.Id)!;
        var b = doc.Lines.Single(l => l.Id != line.Id);
        Assert.Equal(70, doc.LineLength(a), 9);
        Assert.Equal(30, doc.LineLength(b), 9);
        Assert.Equal(a.EndPointId, b.StartPointId);
        Assert.True(doc.FindPoint(a.EndPointId)!.Position.NearlyEquals(new(70, 0)));
        stack.Undo();
        Assert.Equal(before, State());
    }

    [Fact]
    public void Curva_cortada_a_la_mitad_conserva_la_forma()
    {
        var line = Line(new(0, 0), new(30, 40), new(80, 10), new(130, 50), new(180, 0));
        var original = doc.LinePolyline(line).ToArray();
        stack.Execute(LineEdits.SplitPercent(doc, line.Id, true, 50));
        var a = doc.FindLine(line.Id)!;
        var b = doc.Lines.Single(l => l.Id != line.Id);
        var joined = doc.LinePolyline(a).Concat(doc.LinePolyline(b).Skip(1)).ToArray();
        Assert.InRange(LineParts.Deviation(joined, original), 0, LineParts.CutToleranceMm); // 0.27: medio milímetro
        Assert.InRange(doc.LineLength(a), Polyline.Length(original) / 2 - LineParts.CutToleranceMm, Polyline.Length(original) / 2 + LineParts.CutToleranceMm);
    }

    [Fact]
    public void Corte_en_un_vertice_no_crea_punto()
    {
        var line = Line(new(0, 0), new(50, 0), new(50, 50));
        stack.Execute(LineEdits.ToggleCorner(doc, line.Id, line.PointIds[1]));
        var points = doc.Points.Count;
        stack.Execute(LineEdits.Split(doc, line.Id, true, 50));
        Assert.Equal(points, doc.Points.Count);
        Assert.Equal(2, doc.Lines.Count);
        Assert.All(doc.Lines, l => Assert.Equal(LineKind.Straight, l.Kind));
    }

    [Fact]
    public void SplitAtPoint_con_punto_que_no_esta_en_la_linea()
    {
        var line = Line(new(0, 0), new(100, 0));
        var p = new AddPointCommand(new Vec2(50, 5));
        stack.Execute(p);
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.SplitAtPoint(doc, line.Id, p.CreatedId)));
        Assert.Contains("no está sobre la línea", e.Message);
        var q = new AddPointCommand(new Vec2(40, 0));
        stack.Execute(q);
        stack.Execute(LineEdits.SplitAtPoint(doc, line.Id, q.CreatedId));
        Assert.Contains(doc.Lines, l => l.EndPointId == q.CreatedId);
        Assert.Contains(doc.Lines, l => l.StartPointId == q.CreatedId);
    }

    [Fact]
    public void Distancia_fuera_de_la_linea_se_rechaza()
    {
        var line = Line(new(0, 0), new(100, 0));
        Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.Split(doc, line.Id, true, 100)));
        Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.Split(doc, line.Id, true, 0)));
        Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.SplitPercent(doc, line.Id, true, 100)));
    }

    [Fact]
    public void Corte_en_contorno_de_pieza_actualiza_la_pieza()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var create = new CreatePieceCommand(doc.Lines.Select(l => l.Id).ToArray());
        stack.Execute(create);
        var bottom = Bottom();
        stack.Execute(new AddNotchCommand(create.CreatedId, bottom.Id, 80));
        var area = Polygon.SignedArea(doc.PieceSewLine(doc.Pieces[0]));
        var notch = doc.NotchGeometry(doc.Pieces[0], doc.Pieces[0].Notches[0]);
        stack.Execute(LineEdits.Split(doc, bottom.Id, true, 30));
        var piece = doc.Pieces[0];
        Assert.Equal(5, piece.Edges.Count);
        Assert.Equal(area, Polygon.SignedArea(doc.PieceSewLine(piece)), 6);
        var after = doc.NotchGeometry(piece, piece.Notches[0]);
        Assert.True(after.Outer.NearlyEquals(notch.Outer, 1e-6));
    }

    [Fact]
    public void Linea_de_dos_piezas_actualiza_las_dos()
    {
        stack.Execute(Construct.Rectangle(new Vec2(0, 0), 100, 50));
        var first = doc.Lines.ToArray();
        var shared = first.First(l => doc.LineVertices(l).All(p => Math.Abs(p.X - 100) < 1e-9));
        var low = Math.Abs(doc.FindPoint(shared.StartPointId)!.Position.Y) < 1e-9 ? shared.StartPointId : shared.EndPointId;
        var high = low == shared.StartPointId ? shared.EndPointId : shared.StartPointId;
        var c = new AddGeometryCommand([new(200, 0), new(200, 50)],
            [(LineKind.Straight, [VertexRef.Existing(low), VertexRef.New(0)]),
             (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
             (LineKind.Straight, [VertexRef.New(1), VertexRef.Existing(high)])], "x");
        stack.Execute(c);
        stack.Execute(new CreatePieceCommand(first.Select(l => l.Id).ToArray()));
        stack.Execute(new CreatePieceCommand([shared.Id, .. c.CreatedLineIds]));
        stack.Execute(LineEdits.Split(doc, shared.Id, true, 20));
        Assert.Equal(2, doc.Pieces.Count);
        Assert.All(doc.Pieces, p => Assert.Equal(5, p.Edges.Count));
    }

    [Fact]
    public void Punto_nuevo_recibe_la_regla_repartida()
    {
        var line = Line(new(0, 0), new(100, 0));
        var steps = doc.Sizes.StepCount;
        stack.Execute(new SetGradeCommand(line.StartPointId, Enumerable.Repeat(new Vec2(0, 0), steps).ToArray()));
        stack.Execute(new SetGradeCommand(line.EndPointId, Enumerable.Repeat(new Vec2(10, 0), steps).ToArray()));
        stack.Execute(LineEdits.Split(doc, line.Id, true, 25));
        var mid = doc.FindPoint(doc.FindLine(line.Id)!.EndPointId)!;
        Assert.All(mid.Grade!, g => Assert.True(g.NearlyEquals(new Vec2(2.5, 0))));
    }

    [Fact]
    public void RemovePoint_de_un_extremo_avisa()
    {
        var line = Line(new(0, 0), new(50, 30), new(100, 0));
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(LineEdits.RemovePoint(doc, line.Id, line.StartPointId)));
        Assert.Contains("extremo", e.Message);
    }

    [Fact]
    public void RemovePoint_deja_recta_y_borra_el_punto_suelto()
    {
        var line = Line(new(0, 0), new(50, 30), new(100, 0));
        var mid = line.PointIds[1];
        stack.Execute(LineEdits.RemovePoint(doc, line.Id, mid));
        Assert.Equal(LineKind.Straight, doc.FindLine(line.Id)!.Kind);
        Assert.Null(doc.FindPoint(mid));
    }

    [Fact]
    public void ToggleCorner_dos_veces_vuelve_a_la_original()
    {
        var line = Line(new(0, 0), new(50, 30), new(100, 0));
        stack.Execute(LineEdits.ToggleCorner(doc, line.Id, line.PointIds[1]));
        Assert.True(doc.FindLine(line.Id)!.IsCorner(1));
        stack.Execute(LineEdits.ToggleCorner(doc, line.Id, line.PointIds[1]));
        Assert.Equal(line, doc.FindLine(line.Id));
    }

    [Fact]
    public void InsertPoint_en_recta_no_cambia_la_forma()
    {
        var line = Line(new(0, 0), new(100, 0));
        stack.Execute(LineEdits.InsertPoint(doc, line.Id, 40));
        var l = doc.FindLine(line.Id)!;
        Assert.Equal(3, l.PointIds.Count);
        Assert.True(l.IsCorner(1));
        Assert.Equal(100, doc.LineLength(l), 9);
        Assert.Equal(3, doc.LinePolyline(l).Count);
    }

    [Fact]
    public void InsertPoint_en_curva_conserva_la_forma()
    {
        var line = Line(new(0, 0), new(30, 40), new(80, 10), new(130, 50), new(180, 0));
        var original = doc.LinePolyline(line).ToArray();
        stack.Execute(LineEdits.InsertPoint(doc, line.Id, 60));
        Assert.InRange(LineParts.Deviation(doc.LinePolyline(doc.FindLine(line.Id)!), original), 0, 0.1);
    }
}
