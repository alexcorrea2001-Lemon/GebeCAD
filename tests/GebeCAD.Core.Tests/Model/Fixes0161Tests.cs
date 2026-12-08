using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Model;

/// <summary>0.16.1: el hilo no se queda fuera de la pieza, holgura sin línea de referencia, aviso de tela del pliegue.</summary>
public class Fixes0161Tests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public Fixes0161Tests() => stack = new UndoStack(doc);

    /// <summary>Rectángulo 100 × 200 con su pieza; el hilo por defecto va en x = 50, de y = 40 a y = 160.</summary>
    private int Piece()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 100, 200);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        return create.CreatedId;
    }

    private bool GrainInside(int pieceId)
    {
        var piece = doc.PieceOf(pieceId);
        var sew = doc.PieceSewLine(piece);
        return Polygon.Contains(sew, piece.GrainStart) && Polygon.Contains(sew, piece.GrainEnd);
    }

    private void NarrowTo20()
    {
        foreach (var id in doc.Points.Where(p => Math.Abs(p.Position.X - 100) < 1e-9).Select(p => p.Id).ToArray())
            stack.Execute(new MovePointCommand(id, new Vec2(-80, 0)));
    }

    [Fact]
    public void Al_estrechar_la_pieza_el_hilo_vuelve_dentro_con_el_mismo_angulo()
    {
        var id = Piece();
        var before = doc.PieceOf(id);
        NarrowTo20();
        Assert.True(GrainInside(id));
        var after = doc.PieceOf(id);
        var d0 = before.GrainEnd - before.GrainStart;
        var d1 = after.GrainEnd - after.GrainStart;
        Assert.Equal(Math.Atan2(d0.Y, d0.X), Math.Atan2(d1.Y, d1.X), 9);
    }

    [Fact]
    public void Deshacer_devuelve_el_hilo_a_su_sitio()
    {
        var id = Piece();
        var before = doc.PieceOf(id);
        NarrowTo20();
        stack.Undo();
        stack.Undo();
        Assert.Equal(before.GrainStart, doc.PieceOf(id).GrainStart);
        Assert.Equal(before.GrainEnd, doc.PieceOf(id).GrainEnd);
    }

    [Fact]
    public void Un_hilo_puesto_fuera_a_proposito_no_se_toca()
    {
        var id = Piece();
        stack.Execute(new SetGrainCommand(id, new Vec2(300, 0), new Vec2(300, 100)));
        Assert.Equal(new Vec2(300, 0), doc.PieceOf(id).GrainStart);
        NarrowTo20();
        Assert.Equal(new Vec2(300, 0), doc.PieceOf(id).GrainStart);
    }

    /// <summary>Rectángulo 200 × 300 y su costado derecho.</summary>
    private (int Piece, int Side) Body()
    {
        var rect = Construct.Rectangle(Vec2.Zero, 200, 300);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        var side = rect.CreatedLineIds.Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X - 200) < 1e-9));
        return (create.CreatedId, side);
    }

    private bool Has(Vec2 p) => doc.Points.Any(q => q.Position.NearlyEquals(p, 1e-6));

    [Fact]
    public void Holgura_igual_en_todo_el_costado_sin_linea_de_referencia()
    {
        var (piece, side) = Body();
        stack.Execute(Ease.Apply(doc, [new EasePiece(piece, null, [side], null, null)], 40, EaseMode.Uniform));
        Assert.True(Has(new Vec2(220, 0)));
        Assert.True(Has(new Vec2(220, 300)));
    }

    [Fact]
    public void Holgura_con_degradado_pide_la_linea_de_referencia()
    {
        var (piece, side) = Body();
        var e = Assert.Throws<ArgumentException>(() => Ease.Apply(doc, [new EasePiece(piece, null, [side], null, null)], 40, EaseMode.Gradual));
        Assert.Contains("línea de referencia", e.Message);
    }

    [Fact]
    public void Holgura_cero_avisa()
    {
        var (piece, side) = Body();
        var e = Assert.Throws<ArgumentException>(() => Ease.Apply(doc, [new EasePiece(piece, null, [side], null, null)], 0, EaseMode.Uniform));
        Assert.Equal("Escribe una holgura distinta de 0 (cm).", e.Message);
    }

    [Fact]
    public void Pieza_entera_con_un_solo_costado_recibe_toda_la_holgura()
    {
        var plan = Ease.Plan([new EasePiece(1, null, [0], null, null, WholeOnOneSide: true)], 40);
        Assert.Equal(40, plan[0].PerSideMm, 9);
        var (piece, side) = Body();
        stack.Execute(Ease.Apply(doc, [new EasePiece(piece, null, [side], null, null, WholeOnOneSide: true)], 40, EaseMode.Uniform));
        Assert.True(Has(new Vec2(240, 0)));
    }

    [Fact]
    public void Pieza_entera_con_todo_en_un_costado_no_admite_dos_costados()
    {
        var (piece, side) = Body();
        var left = doc.PieceOf(piece).Edges.Select(e => e.LineId)
            .Single(l => doc.LinePolyline(doc.LineOf(l)).All(p => Math.Abs(p.X) < 1e-9));
        Assert.Throws<ArgumentException>(() =>
            Ease.Apply(doc, [new EasePiece(piece, null, [side, left], null, null, WholeOnOneSide: true)], 40, EaseMode.Uniform));
    }

    [Fact]
    public void Pliegue_solo_marcar_no_anuncia_tela()
    {
        Assert.Equal(0, Pleats.AddedFabricMm(PleatKind.Knife, 100, markOnly: true));
        Assert.Equal(Pleats.Factor(PleatKind.Knife) * 100, Pleats.AddedFabricMm(PleatKind.Knife, 100, markOnly: false), 9);
    }
}
