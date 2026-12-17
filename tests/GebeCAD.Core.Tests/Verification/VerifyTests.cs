using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Verification;

/// <summary>0.23 Verificar: perímetros, entre puntos, entre piquetes, casar costuras, caminar, terminado, limpiar y portapapeles.</summary>
public class VerifyTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int a;
    private readonly int b;

    public VerifyTests()
    {
        stack = new UndoStack(doc);
        a = Piece(Vec2.Zero, 200, 300, "Delantero");
        b = Piece(new Vec2(300, 0), 200, 300, "Espalda");
        var bottom = BottomOf(a);
        var start = doc.FindPoint(doc.LineOf(bottom).StartPointId)!.Position;
        stack.Execute(new AddNotchCommand(a, bottom, Math.Abs(50 - start.X)));
        stack.Execute(new AddNotchCommand(a, bottom, Math.Abs(150 - start.X)));
    }

    private int Piece(Vec2 at, double w, double h, string name)
    {
        var rect = Construct.Rectangle(at, w, h);
        stack.Execute(rect);
        var c = new CreatePieceCommand(rect.CreatedLineIds, name, 10);
        stack.Execute(c);
        return c.CreatedId;
    }

    private int BottomOf(int piece) => doc.PieceOf(piece).Edges.Select(e => doc.LineOf(e.LineId))
        .Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y) < 1e-9)).Id;

    [Fact]
    public void Perimetros_de_costura_y_de_corte()
    {
        var (sew, cut) = Contour.Perimeters(doc, doc.PieceOf(a));
        Assert.Equal(1000, sew, 6);
        Assert.Equal(1080, cut, 6);
    }

    [Fact]
    public void Entre_dos_puntos_por_los_dos_lados()
    {
        var (one, other) = Contour.Between(doc, doc.PieceOf(a), new Vec2(0, 0), new Vec2(200, 0));
        Assert.Equal([200.0, 800.0], new[] { one, other }.Order().Select(v => Math.Round(v, 6)));
    }

    [Fact]
    public void Distancia_entre_piquetes_seguidos()
    {
        var gaps = Contour.NotchGaps(doc, doc.PieceOf(a));
        Assert.Equal(2, gaps.Count);
        Assert.Equal([100.0, 900.0], gaps.Select(g => Math.Round(g.Distance, 6)).Order());
    }

    [Fact]
    public void Casar_dos_costuras_que_van_unidas()
    {
        var r = Contour.CompareSeams(doc, doc.PieceOf(a), new Vec2(200, 0), new Vec2(200, 300), doc.PieceOf(b), new Vec2(300, 0), new Vec2(300, 290));
        Assert.Equal(300, r.LengthA, 6);
        Assert.Equal(290, r.LengthB, 6);
        Assert.Equal(10, r.Difference, 6);
    }

    [Fact]
    public void Caminar_una_pieza_por_el_borde_de_la_otra()
    {
        var walk = Contour.Walk(doc, doc.PieceOf(a), new Vec2(200, 0), doc.PieceOf(b), new Vec2(300, 0), reverseB: true);
        foreach (var s in new[] { 0.0, 100, 250 })
        {
            var t = walk.At(s);
            Assert.True(t.Apply(walk.PointB(s)).NearlyEquals(walk.PointA(s), 1e-6));
            Assert.True(t.Apply(new Vec2(400, 150)).X > 200); // por fuera de la quieta
        }
        Assert.Equal(1000, walk.LengthA, 6);
        // Los piquetes del delantero, medidos desde el punto de salida hacia delante.
        Assert.Equal(2, walk.NotchesA.Count);
    }

    [Fact]
    public void Terminado_avisa_de_piezas_repetidas_sin_margen_o_con_el_hilo_fuera()
    {
        Assert.Empty(PieceCheck.Issues(doc));
        stack.Execute(new SetSeamCommand(b, null, 0));
        stack.Execute(new SetGrainCommand(b, new Vec2(900, 0), new Vec2(900, 100)));
        stack.Execute(PieceClipboard.Paste(doc, PieceClipboard.Copy(doc, [a]), Vec2.Zero));
        var issues = PieceCheck.Issues(doc);
        Assert.Contains(issues[b], i => i.Contains("margen"));
        Assert.Contains(issues[b], i => i.Contains("hilo"));
        Assert.Contains(issues[a], i => i.Contains("repetida"));
    }

    [Fact]
    public void Limpiar_quita_puntos_sueltos_y_se_deshace()
    {
        Assert.Null(Cleanup.Command(doc));
        stack.Execute(new AddPointCommand(new Vec2(1000, 1000)));
        stack.Execute(new AddPointCommand(new Vec2(1100, 1000)));
        var before = doc.Points.Count;
        var clean = Cleanup.Command(doc)!;
        stack.Execute(clean.Command);
        Assert.Equal(2, clean.Points);
        Assert.Equal(before - 2, doc.Points.Count);
        stack.Undo();
        Assert.Equal(before, doc.Points.Count);
    }

    [Fact]
    public void Copiar_y_pegar_una_pieza_con_sus_piquetes()
    {
        var text = PieceClipboard.Copy(doc, [a]);
        Assert.True(PieceClipboard.IsPieces(text));
        var (min, max) = PieceClipboard.Extent(text);
        Assert.True(min.NearlyEquals(new Vec2(-10, -10), 1e-6));
        Assert.True(max.NearlyEquals(new Vec2(210, 310), 1e-6));
        var lines = doc.Lines.Count;
        stack.Execute(PieceClipboard.Paste(doc, text, new Vec2(0, 500)));
        Assert.Equal(3, doc.Pieces.Count);
        var copy = doc.Pieces[^1];
        Assert.Equal("Delantero", copy.Name);
        Assert.Equal(2, copy.Notches.Count);
        Assert.Equal(lines + 4, doc.Lines.Count);
        Assert.Equal(Contour.Perimeters(doc, doc.PieceOf(a)).Sew, Contour.Perimeters(doc, copy).Sew, 6);
        Assert.True(doc.PieceSewLine(copy).Min(p => p.Y) >= 500 - 1e-6);
        stack.Undo();
        Assert.Equal(2, doc.Pieces.Count);
        Assert.False(PieceClipboard.IsPieces("hola"));
    }
}
