using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.46: la misma pieza dibujada suelta en varias tallas se junta en una sola, escalada.</summary>
public class NestPiecesTests
{
    private readonly PatternDocument doc = new(new SizeTable(["38", "40", "42", "44"], 1));
    private readonly UndoStack stack;

    public NestPiecesTests() => stack = new UndoStack(doc);

    /// <summary>Un delantero con sisa curva, a la medida y en el sitio que se diga.</summary>
    private int Draw(string name, double w, double h, Vec2 at, double armhole = 0, double notch = 0.4, double turn = 0)
    {
        Vec2[] pts = [new(0, 0), new(w, 0), new(w, h * 0.6), new(w * 0.8 - armhole, h * 0.75), new(w * 0.75, h), new(0, h * 0.95)];
        var spin = Affine2.Rotation(Vec2.Zero, turn * Math.PI / 180);
        var g = new AddGeometryCommand([.. pts.Select(p => spin.Apply(p) + at)],
        [
            (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]), (LineKind.Straight, [VertexRef.New(1), VertexRef.New(2)]),
            (LineKind.Curve, [VertexRef.New(2), VertexRef.New(3), VertexRef.New(4)]), (LineKind.Straight, [VertexRef.New(4), VertexRef.New(5)]),
            (LineKind.Straight, [VertexRef.New(5), VertexRef.New(0)]),
        ], "C");
        stack.Execute(g);
        var create = new CreatePieceCommand(g.CreatedLineIds, name, 10);
        stack.Execute(create);
        stack.Execute(new AddNotchCommand(create.CreatedId, g.CreatedLineIds[1], h * 0.6 * notch));
        stack.Execute(new AddDrillCommand(create.CreatedId, spin.Apply(new Vec2(w / 2, h / 2)) + at, 3));
        if (turn != 0)
        {
            var grain = doc.PieceOf(create.CreatedId);
            var c = (grain.GrainStart + grain.GrainEnd) * 0.5;
            stack.Execute(new SetGrainCommand(create.CreatedId, c, c + spin.Linear(new Vec2(50, 0))));
        }
        return create.CreatedId;
    }

    private Vec2[] SewOf(int piece, int size)
    {
        var d = doc.ForSize(size);
        var sew = d.PieceSewLine(d.PieceOf(piece));
        var c = new Vec2(sew.Min(p => p.X), sew.Min(p => p.Y));
        return [.. sew.Select(p => p - c)];
    }

    private static double Apart(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b) => LineParts.Deviation([.. a, a[0]], [.. b, b[0]]);

    [Fact]
    public void Tres_piezas_sueltas_se_juntan_en_una_con_sus_tallas()
    {
        var small = Draw("Delantero 38", 240, 480, new Vec2(-400, 0));
        var main = Draw("Delantero 40", 250, 500, new Vec2(0, 0));
        var big = Draw("Delantero 42", 265, 515, new Vec2(400, 30), armhole: 6);
        var (s, b) = (SewOf(small, 1), SewOf(big, 1));
        var plan = NestPieces.Make(doc, main, [new(0, small), new(2, big)], new Vec2(0, 0), removeOthers: true);
        stack.Execute(plan.Command);
        Assert.Empty(plan.Warnings);
        var piece = Assert.Single(doc.Pieces);
        Assert.Equal(main, piece.Id);
        Assert.InRange(Apart(s, SewOf(main, 0)), 0, 0.6);
        Assert.InRange(Apart(b, SewOf(main, 2)), 0, 0.6);
        // La base no cambia, y de las sueltas no queda nada.
        Assert.Equal(5, piece.Edges.Count);
        Assert.All(doc.Lines, l => Assert.Contains(piece.Edges, e => e.LineId == l.Id));
        Assert.All(doc.Points, p => Assert.Contains(doc.Lines, l => l.PointIds.Contains(p.Id)));
        stack.Undo();
        Assert.Equal(3, doc.Pieces.Count);
    }

    [Fact]
    public void Las_tallas_que_no_se_dan_siguen_con_el_mismo_salto_o_se_reparten()
    {
        var small = Draw("38", 240, 480, new Vec2(-400, 0));
        var main = Draw("40", 250, 500, new Vec2(0, 0));
        stack.Execute(NestPieces.Make(doc, main, [new(0, small)], new Vec2(0.5, 0.5), removeOthers: false).Command);
        Assert.Equal([240, 250, 260, 270], Enumerable.Range(0, 4).Select(k => Math.Round(SewOf(main, k).Max(p => p.X), 6)));
        Assert.Equal(2, doc.Pieces.Count);
        stack.Undo();
        var big = Draw("44", 280, 500, new Vec2(400, 0));
        stack.Execute(NestPieces.Make(doc, main, [new(0, small), new(3, big)], new Vec2(0.5, 0.5), removeOthers: false).Command);
        Assert.Equal(265, SewOf(main, 2).Max(p => p.X), 6);
    }

    [Fact]
    public void Si_una_esta_girada_se_endereza_por_su_hilo()
    {
        var main = Draw("40", 250, 500, new Vec2(0, 0));
        var big = Draw("42", 260, 520, new Vec2(900, 0), turn: 30);
        stack.Execute(NestPieces.Make(doc, main, [new(2, big)], new Vec2(0, 0), removeOthers: true).Command);
        Assert.Equal(260, SewOf(main, 2).Max(p => p.X), 4);
        Assert.Equal(520, SewOf(main, 2).Max(p => p.Y), 4);
    }

    [Fact]
    public void El_piquete_y_el_taladro_van_donde_estan_en_cada_pieza()
    {
        var main = Draw("40", 250, 500, new Vec2(0, 0), notch: 0.4);
        var big = Draw("42", 260, 520, new Vec2(400, 0), notch: 0.5);
        stack.Execute(NestPieces.Make(doc, main, [new(2, big)], new Vec2(0, 0), removeOthers: true).Command);
        var sized = doc.ForSize(2);
        Assert.Equal(520 * 0.6 * 0.5, sized.PieceOf(main).Notches[0].AlongMm, 3);
        Assert.True(sized.PieceOf(main).Drills[0].Position.NearlyEquals(new Vec2(130, 260), 1e-3));
    }

    [Fact]
    public void Una_pieza_que_no_es_la_misma_se_avisa()
    {
        var main = Draw("40", 250, 500, new Vec2(0, 0));
        var g = new AddGeometryCommand([new(900, 0), new(1160, 0), new(1160, 520), new(1040, 640), new(900, 520)], [.. Enumerable.Range(0, 5).Select(i => (LineKind.Straight, (IReadOnlyList<VertexRef>)[VertexRef.New(i), VertexRef.New((i + 1) % 5)]))], "C");
        stack.Execute(g);
        var create = new CreatePieceCommand(g.CreatedLineIds, "Otra", 10);
        stack.Execute(create);
        Assert.Contains("42", Assert.Single(NestPieces.Make(doc, main, [new(2, create.CreatedId)], default, true).Warnings));
    }

    [Fact]
    public void Lo_que_no_vale_lo_dice()
    {
        var main = Draw("40", 250, 500, new Vec2(0, 0));
        var big = Draw("42", 260, 520, new Vec2(400, 0));
        Assert.Throws<ArgumentException>(() => NestPieces.Make(doc, main, [], default, true));
        Assert.Throws<ArgumentException>(() => NestPieces.Make(doc, main, [new(1, big)], default, true)); // la 40 ya es la base
        Assert.Throws<ArgumentException>(() => NestPieces.Make(doc, main, [new(2, big), new(2, big)], default, true));
        Assert.Throws<ArgumentException>(() => NestPieces.Make(doc, main, [new(2, main)], default, true));
    }

    // ── Adivinar qué pieza es cada talla ─────────────────────────────────

    [Fact]
    public void Por_el_nombre()
    {
        var big = Draw("Delantero T42", 260, 520, new Vec2(400, 0));
        var main = Draw("Delantero T40", 250, 500, new Vec2(0, 0));
        Draw("Espalda T38", 240, 480, new Vec2(-900, 0));
        var small = Draw("Delantero 38", 240, 480, new Vec2(-400, 0));
        Assert.Equal([new NestPart(0, small), new NestPart(2, big)], NestPieces.Suggest(doc, main).OrderBy(p => p.Size));
    }

    [Fact]
    public void Sin_talla_en_el_nombre_por_el_tamano()
    {
        var xl = Draw("Pieza 4", 270, 530, new Vec2(800, 0));
        var main = Draw("Pieza 2", 250, 500, new Vec2(0, 0));
        var big = Draw("Pieza 3", 260, 515, new Vec2(400, 0));
        var small = Draw("Pieza 1", 240, 485, new Vec2(-400, 0));
        Draw("Presilla", 30, 60, new Vec2(-800, 0));
        Assert.Equal([new NestPart(0, small), new NestPart(2, big), new NestPart(3, xl)], NestPieces.Suggest(doc, main).OrderBy(p => p.Size));
    }
}
