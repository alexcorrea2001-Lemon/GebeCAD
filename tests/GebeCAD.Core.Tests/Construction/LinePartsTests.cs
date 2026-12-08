using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class LinePartsTests
{
    private static PieceEntity Piece(params PieceEdge[] edges) =>
        new(50, "Delantero", edges, edges.Select((_, i) => 10.0 * (i + 1)).ToArray(), [], Vec2.Zero, new Vec2(0, 1));

    [Fact]
    public void InterpolateGrade_a_mitad_es_la_media()
    {
        var doc = new PatternDocument();
        var s = new UndoStack(doc);
        var a = new AddPointCommand(new Vec2(0, 0)); s.Execute(a);
        var b = new AddPointCommand(new Vec2(10, 0)); s.Execute(b);
        var pa = doc.FindPoint(a.CreatedId)!;
        var pb = doc.FindPoint(b.CreatedId)!;
        Assert.Null(LineParts.InterpolateGrade(pa, pb, 0.5));
        var steps = doc.Sizes.StepCount;
        s.Execute(new SetGradeCommand(pa.Id, Enumerable.Repeat(new Vec2(2, 4), steps).ToArray()));
        // 0.17 #18: el extremo sin regla cuenta como quieto; el punto de en medio mantiene la mitad del escalado.
        Assert.All(LineParts.InterpolateGrade(pa, pb, 0.5)!, v => Assert.Equal(new Vec2(1, 2), v));
        s.Execute(new SetGradeCommand(pb.Id, Enumerable.Repeat(new Vec2(6, 0), steps).ToArray()));
        var g = LineParts.InterpolateGrade(pa, pb, 0.5)!;
        Assert.All(g, v => Assert.True(v.NearlyEquals(new Vec2(4, 2))));
    }

    [Fact]
    public void Deviation_de_polilineas_iguales_es_cero_y_de_desplazadas_la_distancia()
    {
        Vec2[] a = [new(0, 0), new(10, 0)];
        Assert.Equal(0, LineParts.Deviation(a, a), 9);
        Assert.Equal(3, LineParts.Deviation(a, [new(0, 3), new(10, 3)]), 9);
    }

    [Fact]
    public void KeepShape_conserva_la_forma_de_media_curva()
    {
        var doc = new PatternDocument();
        var s = new UndoStack(doc);
        Vec2[] v = [new(0, 0), new(30, 40), new(80, 10), new(130, 50), new(180, 0)];
        s.Execute(new AddGeometryCommand(v, [(LineKind.Curve, v.Select((_, i) => VertexRef.New(i)).ToArray())], "c"));
        var line = doc.Lines[0];
        var poly = doc.LinePolyline(line);
        var cut = Polyline.Length(poly) * 0.4;
        var part = Polyline.Split(poly, cut).First;
        var batch = new EditBatch();
        var id = batch.NewId(doc);
        batch.AddedPoints.Add((id, part[^1], null));
        var ids = line.PointIds.Take(3).Where(p => Polyline.Closest(poly, doc.FindPoint(p)!.Position).Along < cut).Append(id).ToArray();
        var (kept, corners) = LineParts.KeepShape(doc, batch, ids, [], part);
        var shape = LineGeometry.Sample(kept.Select(k => batch.PositionOf(doc, k)).ToArray(), corners);
        Assert.InRange(LineParts.Deviation(shape, part), 0, 0.1);
        Assert.Equal(ids[0], kept[0]);
        Assert.Equal(id, kept[^1]);
    }

    [Fact]
    public void SplitEdge_reparte_piquetes_y_respeta_el_sentido()
    {
        var piece = Piece(new PieceEdge(1, false), new PieceEdge(2, true), new PieceEdge(3, false))
            .WithNotches([new Notch(2, 30), new Notch(2, 80), new Notch(1, 5)]);
        var r = LineParts.SplitEdge(piece, 2, 2, 9, 60);
        Assert.Equal([new PieceEdge(1, false), new PieceEdge(9, true), new PieceEdge(2, true), new PieceEdge(3, false)], r.Edges);
        Assert.Equal([10.0, 20, 20, 30], r.SeamMm);
        Assert.Contains(new Notch(2, 30), r.Notches);
        Assert.Contains(new Notch(9, 20), r.Notches);
        Assert.Contains(new Notch(1, 5), r.Notches);
    }

    [Fact]
    public void MergeEdges_une_y_avisa_si_las_costuras_difieren()
    {
        var piece = Piece(new PieceEdge(1, false), new PieceEdge(2, false), new PieceEdge(3, false), new PieceEdge(4, false))
            .WithNotches([new Notch(3, 10)]);
        var r = LineParts.MergeEdges(piece, [2, 3], 2, [100, 50], [false, false], out var differed);
        Assert.True(differed);
        Assert.Equal([new PieceEdge(1, false), new PieceEdge(2, false), new PieceEdge(4, false)], r.Edges);
        Assert.Equal([10.0, 20, 40], r.SeamMm);
        Assert.Equal([new Notch(2, 110)], r.Notches);
    }

    [Fact]
    public void MergeEdges_con_linea_invertida()
    {
        var piece = Piece(new PieceEdge(1, false), new PieceEdge(2, true), new PieceEdge(3, false))
            .WithNotches([new Notch(2, 10)]);
        // La línea nueva va como la 1; la 2 está dibujada al revés respecto a ella.
        var r = LineParts.MergeEdges(piece, [1, 2], 1, [100, 50], [false, true], out _);
        Assert.Equal([new PieceEdge(1, false), new PieceEdge(3, false)], r.Edges);
        Assert.Equal([new Notch(1, 140)], r.Notches);
    }

    [Fact]
    public void MergeEdges_por_la_costura_ultima_y_primera()
    {
        var piece = Piece(new PieceEdge(1, false), new PieceEdge(2, false), new PieceEdge(3, false));
        var r = LineParts.MergeEdges(piece, [3, 1], 3, [10, 10], [false, false], out _);
        Assert.Equal([new PieceEdge(2, false), new PieceEdge(3, false)], r.Edges);
    }

    [Fact]
    public void MergeEdges_rechaza_tramos_no_seguidos()
    {
        var piece = Piece(new PieceEdge(1, false), new PieceEdge(2, false), new PieceEdge(3, false), new PieceEdge(4, false));
        var e = Assert.Throws<ArgumentException>(() => LineParts.MergeEdges(piece, [1, 3], 1, [10, 10], [false, false], out _));
        Assert.Contains("Delantero", e.Message);
    }
}
