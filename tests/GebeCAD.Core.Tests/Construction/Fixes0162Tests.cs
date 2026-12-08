using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16.2: arreglos de dibujo y uso.</summary>
public class Fixes0162Tests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public Fixes0162Tests() => stack = new UndoStack(doc);

    private int RectPiece()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "Pieza 1");
        stack.Execute(create);
        return create.CreatedId;
    }

    private int[] Orphans() => doc.Lines.Where(l => !doc.Pieces.Any(p => p.UsesLine(l.Id) || p.UsesInternal(l.Id))).Select(l => l.Id).ToArray();

    [Fact]
    public void Mover_la_pieza_espejo_no_deja_su_dibujo_atras()
    {
        var piece = RectPiece();
        var right = doc.PieceOf(piece).Edges.Select(e => e.LineId)
            .Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X - 100) < 1e-9));
        var original = doc.PieceSewLine(doc.PieceOf(piece)).ToArray();
        stack.Execute(PieceEdits.Mirror(doc, piece, right));
        var mirror = doc.Pieces.Single(p => p.Id != piece).Id;
        stack.Execute(PieceMoves.Move(doc, mirror, new Vec2(500, 0)));
        Assert.Empty(Orphans());
        Assert.Equal(original, doc.PieceSewLine(doc.PieceOf(piece)));
        Assert.All(doc.PieceSewLine(doc.PieceOf(mirror)), p => Assert.True(p.X >= 600 - 1e-6));
    }

    [Fact]
    public void Mover_la_pieza_espejo_se_deshace()
    {
        var piece = RectPiece();
        var right = doc.PieceOf(piece).Edges.Select(e => e.LineId)
            .Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X - 100) < 1e-9));
        stack.Execute(PieceEdits.Mirror(doc, piece, right));
        var mirror = doc.Pieces.Single(p => p.Id != piece).Id;
        var before = doc.PieceSewLine(doc.PieceOf(mirror)).ToArray();
        stack.Execute(PieceMoves.Move(doc, mirror, new Vec2(500, 0)));
        stack.Undo();
        Assert.Equal(before, doc.PieceSewLine(doc.PieceOf(mirror)));
    }

    /// <summary>Pieza 400 × 200 con dos pinzas seguidas en el borde de arriba (y = 200): una recta y otra inclinada.</summary>
    private (int Piece, Vec2 SecondApex) TwoDarts(DartPress press)
    {
        var rect = Construct.Rectangle(Vec2.Zero, 400, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "Pieza 1");
        stack.Execute(create);
        var piece = create.CreatedId;
        int TopAt(double x) => doc.PieceOf(piece).Edges.Select(e => e.LineId).First(l =>
        {
            var poly = doc.LinePolyline(doc.LineOf(l));
            return poly.All(p => Math.Abs(p.Y - 200) < 1e-6) && Polyline.Closest(poly, new Vec2(x, 200)).Distance < 1e-6;
        });
        stack.Execute(Darts.Create(doc, piece, TopAt(150), new Vec2(150, 200), new Vec2(150, 100), 40, null, 0, press, false));
        var apex2 = new Vec2(300, 120);
        stack.Execute(Darts.Create(doc, piece, TopAt(250), new Vec2(250, 200), apex2, 40, null, 0, press, false));
        Assert.Equal(2, doc.PieceOf(piece).Darts.Count);
        return (piece, apex2);
    }

    private static double DistanceTo(IReadOnlyList<Vec2> closedPolygon, Vec2 p) =>
        Polyline.Closest([.. closedPolygon, closedPolygon[0]], p).Distance;

    [Theory]
    [InlineData(DartPress.TowardA)]
    [InlineData(DartPress.TowardB)]
    public void Dos_pinzas_seguidas_hacen_tejado_las_dos(DartPress press)
    {
        var (piece, apex2) = TwoDarts(press);
        var cut = doc.PieceCutLine(doc.PieceOf(piece));
        // Con tejado el corte pasa por encima del borde; sin él bajaría por las patas hasta el ápice.
        Assert.True(DistanceTo(cut, apex2) > 50, $"el corte pasa a {DistanceTo(cut, apex2):0.0} mm del ápice de la segunda pinza");
        Assert.True(DistanceTo(cut, new Vec2(150, 100)) > 50);
    }

    [Fact]
    public void Crear_trazo_avisa_si_el_contorno_no_cierra()
    {
        var a = Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(100, 0)));
        stack.Execute(a);
        var b = Construct.Line((null, new Vec2(200, 50)), (null, new Vec2(300, 50)));
        stack.Execute(b);
        Assert.NotNull(CreatePieceCommand.ContourProblem(doc, [a.CreatedLineIds[0], b.CreatedLineIds[0]]));
        var rect = Construct.Rectangle(new Vec2(500, 0), 100, 100);
        stack.Execute(rect);
        Assert.Null(CreatePieceCommand.ContourProblem(doc, rect.CreatedLineIds));
    }

    private int PieceAt(Vec2 corner, double w, double h)
    {
        var rect = Construct.Rectangle(corner, w, h);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        return create.CreatedId;
    }

    [Fact]
    public void Unir_piezas_con_un_lado_que_coincide_aunque_no_sea_la_misma_linea()
    {
        var a = PieceAt(Vec2.Zero, 100, 100);
        var b = PieceAt(new Vec2(100.3, 0), 100, 100);
        stack.Execute(PieceEdits.Join(doc, a, b));
        Assert.Single(doc.Pieces);
        Assert.Equal(100 * 200.3, Math.Abs(Polygon.SignedArea(doc.PieceSewLine(doc.Pieces[0]))), 6); // B sigue llegando a x = 200,3
        stack.Undo();
        Assert.Equal(2, doc.Pieces.Count);
    }

    [Fact]
    public void Unir_piezas_separadas_explica_como_colocarlas()
    {
        var a = PieceAt(Vec2.Zero, 100, 100);
        var b = PieceAt(new Vec2(105, 0), 100, 100);
        var e = Assert.Throws<ArgumentException>(() => PieceEdits.Join(doc, a, b));
        Assert.Contains("Colocar y girar", e.Message);
    }
}
