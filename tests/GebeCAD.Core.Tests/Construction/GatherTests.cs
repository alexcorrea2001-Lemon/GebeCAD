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

    [Fact]
    public void La_nota_va_paralela_al_borde_fruncido()
    {
        // #37: en un costado vertical la nota «Fruncir de…» va a lo largo del costado, dentro de la pieza.
        stack.Execute(Gathers.Create(doc, piece, new Vec2(250, 0), new Vec2(250, 300), 400, 300, null, null, false, false));
        var note = Assert.Single(Piece.Annotations);
        Assert.Equal(90, Math.Abs(note.AngleDeg), 6);
        Assert.True(Polygon.Contains(doc.PieceSewLine(Piece), note.Position));
    }

    [Fact]
    public void La_nota_del_fruncido_no_quita_el_nombre_de_la_pieza()
    {
        // #37: la nota automática no es un texto propio; el nombre de la pieza se sigue viendo.
        Assert.True(Piece.ShowsAutoName);
        stack.Execute(Make(400, 250));
        Assert.True(Piece.ShowsAutoName);
        Assert.True(Piece.Annotations[0].IsAutomatic);
        stack.Execute(new AddAnnotationCommand(piece, new Vec2(100, 150), "{pieza}", 10));
        Assert.False(Piece.ShowsAutoName);
    }

    [Fact]
    public void Fruncido_en_abanico_largo_no_da_la_vuelta_por_las_esquinas()
    {
        // #35: en abanico, si el tramo abierto pasa a medir más que el resto del contorno, el fruncido (y su
        // hilván) se iban por el otro lado de la pieza, por las esquinas. Tienen que seguir en el borde fruncido.
        var d = new PatternDocument();
        var s = new UndoStack(d);
        var ab = Construct.Line((null, new Vec2(0, 0)), (null, new Vec2(400, 0)));
        s.Execute(ab);
        var (a, b) = (d.LineOf(ab.CreatedLineIds[0]).StartPointId, d.LineOf(ab.CreatedLineIds[0]).EndPointId);
        var bc = Construct.Line((b, new Vec2(400, 0)), (null, new Vec2(200, 150)));
        s.Execute(bc);
        var c = d.LineOf(bc.CreatedLineIds[0]).EndPointId;
        var ca = Construct.Line((c, new Vec2(200, 150)), (a, new Vec2(0, 0)));
        s.Execute(ca);
        var create = new CreatePieceCommand([ab.CreatedLineIds[0], bc.CreatedLineIds[0], ca.CreatedLineIds[0]]);
        s.Execute(create);

        s.Execute(Gathers.Create(d, create.CreatedId, new Vec2(0, 0), new Vec2(400, 0), 550, 400, null, null, true, true));
        var piece = d.PieceOf(create.CreatedId);
        var gather = Assert.Single(piece.Gathers);
        Assert.Equal(550, d.GatherLength(piece, gather), 3);
        // El hilván va pegado al tramo fruncido (a 3 y 6 mm), no por los otros lados.
        var polys = d.PieceEdgePolylines(piece);
        var path = Gathers.GatherPath(d, piece, gather).SelectMany(i => polys[i]).ToArray();
        Assert.Equal(2, gather.BastingLineIds.Count);
        Assert.All(gather.BastingLineIds, id => Assert.All(d.LinePolyline(d.LineOf(id)),
            p => Assert.True(Polyline.Closest(path, p).Distance < 10, $"Hilván lejos del tramo en {p}")));
    }
}
