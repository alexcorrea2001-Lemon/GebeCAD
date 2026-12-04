using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.16: fruncidos («recoger 40 cm en 25»).</summary>
public class GatherTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;
    private readonly int piece;

    /// <summary>Pieza 250 × 300; el fruncido va en el borde de abajo (y = 0), de 25 cm.</summary>
    public GatherTests()
    {
        stack = new UndoStack(doc);
        var rect = Construct.Rectangle(Vec2.Zero, 250, 300);
        stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds);
        stack.Execute(create);
        piece = create.CreatedId;
    }

    private PieceEntity Piece => doc.PieceOf(piece);

    private SequenceCommand Make(double gathered, double? final, int? target = null, bool fan = false, bool basting = false) =>
        Gathers.Create(doc, piece, new Vec2(0, 0), new Vec2(250, 0), gathered, final, target, null, fan, basting);

    private static string? NoteOf(SequenceCommand c) => c.Steps.OfType<ApplyEditCommand>().LastOrDefault()?.Batch?.Note;

    [Fact]
    public void Recoger_40_en_25()
    {
        stack.Execute(Make(400, 250));
        var gather = Assert.Single(Piece.Gathers);
        Assert.Equal(400, doc.GatherLength(Piece, gather), 6);
        Assert.Equal(250, gather.FinalMm);
        Assert.Equal(3, Piece.Notches.Count);
        var note = Assert.Single(Piece.Annotations);
        Assert.Equal("Fruncir de 40 a 25 cm", doc.AnnotationText(Piece, note));
    }

    [Fact]
    public void En_abanico_el_borde_opuesto_no_cambia()
    {
        var top = doc.Lines.Single(l => doc.LinePolyline(l).All(p => Math.Abs(p.Y - 300) < 1e-9));
        stack.Execute(Make(400, 250, fan: true));
        Assert.Equal(400, doc.GatherLength(Piece, Piece.Gathers[0]), 6);
        var topLength = Piece.Edges.Select(e => doc.LinePolyline(doc.LineOf(e.LineId)))
            .Where(poly => poly.All(p => p.Y > 250)).Sum(Polyline.Length);
        Assert.Equal(250, topLength, 6);
    }

    [Fact]
    public void Si_el_tramo_ya_mide_lo_pedido_solo_marca()
    {
        var edges = Piece.Edges.ToArray();
        var make = Make(200, 150);
        stack.Execute(make);
        Assert.Equal(edges, Piece.Edges);
        Assert.Single(Piece.Gathers);
        Assert.Contains("Sin tela añadida", NoteOf(make));
    }

    [Fact]
    public void Final_mayor_que_el_largo_a_fruncir_no_vale()
    {
        var e = Assert.Throws<ArgumentException>(() => stack.Execute(Make(250, 300)));
        Assert.Contains("El largo a fruncir tiene que ser mayor que la medida final", e.Message);
    }

    [Fact]
    public void Medida_final_de_otra_pieza_se_copia_y_avisa_si_cambia()
    {
        var band = Construct.Line((null, new Vec2(0, 500)), (null, new Vec2(250, 500)));
        stack.Execute(band);
        var line = band.CreatedLineIds[0];
        stack.Execute(Make(400, null, target: line));
        var gather = Piece.Gathers[0];
        Assert.Equal(250, gather.FinalMm, 6);
        Assert.Null(doc.GatherWarning(Piece, gather));

        stack.Execute(new MovePointCommand(doc.LineOf(line).EndPointId, new Vec2(30, 0)));
        Assert.Equal(250, Piece.Gathers[0].FinalMm, 6);
        Assert.Contains("La línea donde se cose mide 28", doc.GatherWarning(Piece, Piece.Gathers[0]));

        stack.Execute(Deletion.Of(doc, [line], []));
        Assert.Null(doc.GatherWarning(Piece, Piece.Gathers[0]));
    }

    [Fact]
    public void Lineas_de_hilvan_en_el_margen()
    {
        stack.Execute(Make(400, 250, basting: true));
        var gather = Piece.Gathers[0];
        Assert.Equal(2, gather.BastingLineIds.Count);
        Assert.All(gather.BastingLineIds, id => Assert.True(Piece.UsesInternal(id)));
    }

    [Fact]
    public void Se_deshace_de_una_vez()
    {
        var before = (doc.Lines.ToArray(), Piece);
        stack.Execute(Make(400, 250, basting: true));
        stack.Undo();
        Assert.Equal(before.Item1, doc.Lines.ToArray());
        Assert.Equal(before.Item2, Piece);
    }
}
