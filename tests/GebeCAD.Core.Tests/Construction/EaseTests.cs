using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: holgura total repartida entre piezas, desplazando el costado con degradado.</summary>
public class EaseTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public EaseTests() => stack = new UndoStack(doc);

    /// <summary>Rectángulo 200 × 300 desde <paramref name="x0"/>; devuelve la pieza, su costado derecho y una línea de pecho en y = 200.</summary>
    private (int Piece, int Side, int Chest) Body(double x0)
    {
        var rect = Construct.Rectangle(new Vec2(x0, 0), 200, 300);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        var side = rect.CreatedLineIds.Single(id => doc.LinePolyline(doc.LineOf(id)).All(p => Math.Abs(p.X - (x0 + 200)) < 1e-9));
        var chest = Construct.Line((null, new Vec2(x0 - 10, 200)), (null, new Vec2(x0 + 210, 200)));
        stack.Execute(chest);
        return (create.CreatedId, side, chest.CreatedLineIds[0]);
    }

    private bool Has(Vec2 p) => doc.Points.Any(q => q.Position.NearlyEquals(p, 1e-6));

    [Fact]
    public void Reparto_a_partes_iguales_con_porcentaje_y_forzado()
    {
        EasePiece P(int id, double? pct = null, double? forced = null) => new(id, 0, [0], pct, forced);
        var even = Ease.Plan([P(1), P(2)], 80);
        Assert.Equal([20.0, 20.0], even.Select(s => s.PerSideMm));
        var shifted = Ease.Plan([P(1, 60), P(2)], 80);
        Assert.Equal(24, shifted[0].PerSideMm, 9);
        Assert.Equal(16, shifted[1].PerSideMm, 9);
        var forced = Ease.Plan([P(1), P(2, forced: 15)], 80);
        Assert.Equal(15, forced[1].PerSideMm, 9);
        Assert.True(forced[1].Forced);
        Assert.Throws<ArgumentException>(() => Ease.Plan([P(1, 70), P(2, 50)], 80));
    }

    [Fact]
    public void Degradado_mueve_el_pecho_y_deja_fijos_los_extremos()
    {
        var (piece, side, chest) = Body(0);
        stack.Execute(Ease.Apply(doc, [new EasePiece(piece, chest, [side], null, null)], 40, EaseMode.Gradual));
        Assert.True(Has(new Vec2(220, 200)));
        Assert.True(Has(new Vec2(200, 0)));
        Assert.True(Has(new Vec2(200, 300)));
    }

    [Fact]
    public void Uniforme_mueve_todo_el_costado()
    {
        var (piece, side, chest) = Body(0);
        stack.Execute(Ease.Apply(doc, [new EasePiece(piece, chest, [side], null, null)], 40, EaseMode.Uniform));
        Assert.True(Has(new Vec2(220, 0)));
        Assert.True(Has(new Vec2(220, 300)));
    }

    [Fact]
    public void Por_tramo_solo_entre_dos_sitios()
    {
        var (piece, side, chest) = Body(0);
        stack.Execute(Ease.Apply(doc, [new EasePiece(piece, chest, [side], null, null)], 40, EaseMode.Span, (new Vec2(200, 100), new Vec2(200, 250))));
        Assert.True(Has(new Vec2(220, 100)));
        Assert.True(Has(new Vec2(220, 250)));
        Assert.True(Has(new Vec2(200, 0)));
        Assert.True(Has(new Vec2(200, 300)));
    }

    [Fact]
    public void Holgura_negativa_entra_hacia_dentro()
    {
        var (piece, side, chest) = Body(0);
        stack.Execute(Ease.Apply(doc, [new EasePiece(piece, chest, [side], null, null)], -40, EaseMode.Gradual));
        Assert.True(Has(new Vec2(180, 200)));
    }

    [Fact]
    public void Delantero_y_espalda_de_una_vez()
    {
        var front = Body(0);
        var back = Body(500);
        var ease = Ease.Apply(doc, [new EasePiece(front.Piece, front.Chest, [front.Side], null, null), new EasePiece(back.Piece, back.Chest, [back.Side], null, null)], 80, EaseMode.Gradual);
        stack.Execute(ease);
        Assert.True(Has(new Vec2(220, 200)));
        Assert.True(Has(new Vec2(720, 200)));
        stack.Undo();
        Assert.False(Has(new Vec2(220, 200)));
        Assert.False(Has(new Vec2(720, 200)));
    }

    [Fact]
    public void Medio_patron_es_el_de_un_solo_costado()
    {
        var (piece, side, _) = Body(0);
        var left = doc.PieceOf(piece).Edges.Select(e => e.LineId).Single(id => doc.LinePolyline(doc.LineOf(id)).All(p => Math.Abs(p.X) < 1e-9));
        Assert.True(Ease.IsHalfPattern(doc, doc.PieceOf(piece), [side]));
        Assert.False(Ease.IsHalfPattern(doc, doc.PieceOf(piece), [side, left]));
    }

    [Fact]
    public void Errores()
    {
        var (piece, side, chest) = Body(0);
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Ease.Apply(doc, [new EasePiece(piece, chest, [side], null, null)], 0, EaseMode.Gradual)));
        Assert.Contains("Escribe una holgura distinta de 0", e.Message);
        var far = Construct.Line((null, new Vec2(-10, 500)), (null, new Vec2(210, 500)));
        stack.Execute(far);
        e = Assert.Throws<ArgumentException>(() => stack.Execute(Ease.Apply(doc, [new EasePiece(piece, far.CreatedLineIds[0], [side], null, null)], 40, EaseMode.Gradual)));
        Assert.Contains("La línea de referencia no corta el costado", e.Message);
    }
}
