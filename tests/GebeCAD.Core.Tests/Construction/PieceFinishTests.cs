using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

public class PieceFinishTests
{
    private readonly PatternDocument doc = new();
    private readonly UndoStack stack;

    public PieceFinishTests() => stack = new UndoStack(doc);

    private PieceEntity Rect(double x, double y, double w, double h, string name = "Delantero")
    {
        var before = doc.Lines.Select(l => l.Id).ToHashSet();
        stack.Execute(Construct.Rectangle(new Vec2(x, y), w, h));
        var create = new CreatePieceCommand(doc.Lines.Where(l => !before.Contains(l.Id)).Select(l => l.Id).ToArray(), name);
        stack.Execute(create);
        return doc.FindPiece(create.CreatedId)!;
    }

    private PieceEntity P(int id) => doc.FindPiece(id)!;

    // ---- Taladros ----

    [Fact]
    public void Taladro_dentro_de_la_pieza_y_deshacer()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        Assert.Equal([new Drill(new Vec2(30, 40), 3)], P(piece.Id).Drills);
        stack.Undo();
        Assert.Empty(P(piece.Id).Drills);
    }

    [Theory]
    [InlineData(200, 40, 3)]
    [InlineData(30, 40, 0)]
    [InlineData(30, 40, 60)]
    public void Taladro_fuera_o_con_diametro_raro_se_rechaza(double x, double y, double d)
    {
        var piece = Rect(0, 0, 100, 80);
        Assert.ThrowsAny<ArgumentException>(() => stack.Execute(new AddDrillCommand(piece.Id, new Vec2(x, y), d)));
        Assert.Empty(P(piece.Id).Drills);
    }

    [Fact]
    public void Taladro_se_mueve_y_se_quita()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(60, 40), 3));
        stack.Execute(new MoveDrillCommand(piece.Id, 0, new Vec2(20, 20)));
        Assert.True(P(piece.Id).Drills[0].Position.NearlyEquals(new Vec2(20, 20)));
        Assert.ThrowsAny<ArgumentException>(() => stack.Execute(new MoveDrillCommand(piece.Id, 0, new Vec2(500, 20))));
        stack.Execute(new RemoveDrillCommand(piece.Id, 0));
        Assert.Single(P(piece.Id).Drills);
        Assert.True(P(piece.Id).Drills[0].Position.NearlyEquals(new Vec2(60, 40)));
    }

    // ---- Anotaciones ----

    [Fact]
    public void Anotacion_con_comodines_de_pieza_y_talla()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddAnnotationCommand(piece.Id, new Vec2(50, 40), "{pieza} · T. {talla} · cortar 2", 10));
        var a = P(piece.Id).Annotations.Single();
        Assert.Equal($"Delantero · T. {doc.Sizes.BaseName} · cortar 2", doc.AnnotationText(P(piece.Id), a));
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("   ", 10)]
    [InlineData("Hola", 0.5)]
    [InlineData("Hola", 500)]
    public void Anotacion_vacia_o_de_tamano_raro_se_rechaza(string text, double height)
    {
        var piece = Rect(0, 0, 100, 80);
        Assert.ThrowsAny<ArgumentException>(() => stack.Execute(new AddAnnotationCommand(piece.Id, new Vec2(50, 40), text, height)));
    }

    [Fact]
    public void Anotacion_se_mueve_y_se_quita()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddAnnotationCommand(piece.Id, new Vec2(50, 40), "A", 10));
        stack.Execute(new MoveAnnotationCommand(piece.Id, 0, new Vec2(20, 60)));
        Assert.True(P(piece.Id).Annotations[0].Position.NearlyEquals(new Vec2(20, 60)));
        stack.Execute(new RemoveAnnotationCommand(piece.Id, 0));
        Assert.Empty(P(piece.Id).Annotations);
    }

    // ---- Viajan con la pieza ----

    [Fact]
    public void Mover_y_girar_la_pieza_lleva_taladros_y_anotaciones()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        stack.Execute(new AddAnnotationCommand(piece.Id, new Vec2(50, 40), "A", 10));
        stack.Execute(PieceMoves.Move(doc, piece.Id, new Vec2(10, 5)));
        Assert.True(P(piece.Id).Drills[0].Position.NearlyEquals(new Vec2(40, 45)));
        Assert.True(P(piece.Id).Annotations[0].Position.NearlyEquals(new Vec2(60, 45)));
        stack.Execute(PieceMoves.Rotate(doc, piece.Id, 90, new Vec2(60, 45)));
        Assert.True(P(piece.Id).Drills[0].Position.NearlyEquals(new Vec2(60, 25), 1e-6));
        Assert.Equal(90, P(piece.Id).Annotations[0].AngleDeg, 6);
    }

    [Fact]
    public void Invertir_la_pieza_refleja_el_taladro()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        stack.Execute(PieceMoves.Flip(doc, piece.Id, horizontal: true, vertical: false));
        var x = P(piece.Id).Drills[0].Position.X;
        Assert.Equal(70, x, 6);
    }

    [Fact]
    public void Pieza_espejo_copia_los_taladros_reflejados()
    {
        var piece = Rect(10, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        stack.Execute(new AddAnnotationCommand(piece.Id, new Vec2(50, 40), "A", 10));
        var axis = Construct.Line((null, new Vec2(0, -50)), (null, new Vec2(0, 300)));
        stack.Execute(axis);
        stack.Execute(PieceEdits.Mirror(doc, piece.Id, axis.CreatedLineIds[0]));
        var copy = doc.Pieces[^1];
        Assert.True(copy.Drills.Single().Position.NearlyEquals(new Vec2(-30, 40), 1e-6));
        Assert.True(copy.Annotations.Single().Position.NearlyEquals(new Vec2(-50, 40), 1e-6));
    }

    [Fact]
    public void Cortar_reparte_los_taladros_entre_las_dos_partes()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(20, 40), 3));
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(80, 40), 3));
        var cut = Construct.Line((null, new Vec2(50, -10)), (null, new Vec2(50, 90)));
        stack.Execute(cut);
        stack.Execute(PieceEdits.Cut(doc, piece.Id, cut.CreatedLineIds[0], 10));
        Assert.Equal(2, doc.Pieces.Count);
        Assert.All(doc.Pieces, p => Assert.Single(p.Drills));
        var all = doc.Pieces.SelectMany(p => p.Drills).Select(d => d.Position.X).OrderBy(x => x);
        Assert.Equal([20.0, 80.0], all);
    }

    [Fact]
    public void Unir_junta_los_taladros_de_las_dos()
    {
        var left = Rect(0, 0, 50, 80);
        stack.Execute(new AddDrillCommand(left.Id, new Vec2(20, 40), 3));
        var shared = doc.Lines.First(l => left.UsesLine(l.Id) && doc.LineVertices(l).All(p => Math.Abs(p.X - 50) < 1e-9));
        var v = doc.LineVertices(shared);
        var low = v[0].Y < v[1].Y ? shared.StartPointId : shared.EndPointId;
        var high = low == shared.StartPointId ? shared.EndPointId : shared.StartPointId;
        var c = new AddGeometryCommand([new(100, 0), new(100, 80)],
            [(LineKind.Straight, [VertexRef.Existing(low), VertexRef.New(0)]),
             (LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)]),
             (LineKind.Straight, [VertexRef.New(1), VertexRef.Existing(high)])], "x");
        stack.Execute(c);
        var right = new CreatePieceCommand([shared.Id, .. c.CreatedLineIds], "B");
        stack.Execute(right);
        stack.Execute(new AddDrillCommand(right.CreatedId, new Vec2(80, 40), 3));
        stack.Execute(PieceEdits.Join(doc, left.Id, right.CreatedId));
        Assert.Equal(2, P(left.Id).Drills.Count);
    }

    [Fact]
    public void Desdoblar_copia_el_taladro_al_otro_lado()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        var fold = piece.Edges.Select(e => doc.FindLine(e.LineId)!)
            .First(l => doc.LineVertices(l).All(v => Math.Abs(v.X) < 1e-9)).Id;
        stack.Execute(PieceEdits.Unfold(doc, piece.Id, fold));
        var xs = P(piece.Id).Drills.Select(d => Math.Round(d.Position.X, 6)).OrderBy(x => x);
        Assert.Equal([-30.0, 30.0], xs);
    }

    // ---- Archivo ----

    [Fact]
    public void Se_guardan_y_se_leen_taladros_anotaciones_y_piquete_en_angulo()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new AddDrillCommand(piece.Id, new Vec2(30, 40), 3));
        stack.Execute(new AddAnnotationCommand(piece.Id, new Vec2(50, 40), "{pieza} x2", 12, 30));
        stack.Execute(new AddNotchCommand(piece.Id, piece.Edges[0].LineId, 0, bisector: true));
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(doc));
        var p = back.FindPiece(piece.Id)!;
        Assert.Equal(P(piece.Id).Drills, p.Drills);
        Assert.Equal(P(piece.Id).Annotations, p.Annotations);
        Assert.True(p.Notches.Single().Bisector);
    }

    // ---- Piquete en la mitad del ángulo ----

    [Fact]
    public void Piquete_en_la_mitad_del_angulo_sale_en_diagonal_desde_la_esquina_del_corte()
    {
        var piece = Rect(0, 0, 100, 80);
        var bottom = piece.Edges.Select(e => doc.FindLine(e.LineId)!)
            .First(l => doc.LineVertices(l).All(v => Math.Abs(v.Y) < 1e-9));
        var atOrigin = doc.LineVertices(bottom)[0].NearlyEquals(Vec2.Zero) ? 0 : 100;
        stack.Execute(new AddNotchCommand(piece.Id, bottom.Id, atOrigin, bisector: true));
        var p = P(piece.Id);
        var (outer, inner) = doc.NotchGeometry(p, p.Notches[0]);
        Assert.True(outer.NearlyEquals(new Vec2(-10, -10), 1e-6), $"outer {outer}");
        var d = inner - outer;
        Assert.Equal(d.X, d.Y, 6);
        Assert.Equal(NotchType.Default[0].DepthMm, d.Length, 6);
    }

    [Fact]
    public void Piquete_en_la_mitad_del_angulo_fuera_de_una_esquina_se_rechaza()
    {
        var piece = Rect(0, 0, 100, 80);
        Assert.ThrowsAny<ArgumentException>(() => stack.Execute(new AddNotchCommand(piece.Id, piece.Edges[0].LineId, 30, bisector: true)));
    }

    // ---- Hilo al bies ----

    [Fact]
    public void Hilo_al_bies_queda_a_45_grados_con_el_mismo_centro_y_largo()
    {
        var piece = Rect(0, 0, 100, 80);
        stack.Execute(new SetGrainCommand(piece.Id, new Vec2(50, 10), new Vec2(50, 70)));
        stack.Execute(PieceEdits.BiasGrain(doc, piece.Id));
        var p = P(piece.Id);
        var d = p.GrainEnd - p.GrainStart;
        Assert.Equal(60, d.Length, 6);
        Assert.Equal(45, Math.Atan2(d.Y, d.X) * 180 / Math.PI, 6);
        Assert.True(((p.GrainStart + p.GrainEnd) * 0.5).NearlyEquals(new Vec2(50, 40), 1e-6));
    }

    // ---- Margen en un tramo ----

    [Fact]
    public void Margen_en_un_tramo_parte_la_linea_y_cambia_solo_el_medio()
    {
        var piece = Rect(0, 0, 100, 80);
        var bottom = piece.Edges.Select(e => doc.FindLine(e.LineId)!)
            .First(l => doc.LineVertices(l).All(v => Math.Abs(v.Y) < 1e-9));
        var startIsOrigin = doc.LineVertices(bottom)[0].NearlyEquals(Vec2.Zero);
        var (from, to) = startIsOrigin ? (30.0, 60.0) : (40.0, 70.0); // x de 30 a 60 en los dos casos
        stack.Execute(PieceEdits.SeamOnSpan(doc, piece.Id, bottom.Id, from, to, 25));
        var p = P(piece.Id);
        Assert.Equal(6, p.Edges.Count);
        Assert.Equal(1, p.SeamMm.Count(s => Math.Abs(s - 25) < 1e-9));
        var cut = doc.PieceCutLine(p);
        Assert.Contains(cut, v => v.NearlyEquals(new Vec2(45, -25), 15.01) && Math.Abs(v.Y + 25) < 1e-6);
        stack.Undo();
        Assert.Equal(4, P(piece.Id).Edges.Count);
    }

    [Fact]
    public void Margen_en_un_tramo_sin_largo_se_rechaza()
    {
        var piece = Rect(0, 0, 100, 80);
        Assert.ThrowsAny<ArgumentException>(() => PieceEdits.SeamOnSpan(doc, piece.Id, piece.Edges[0].LineId, 30, 30, 25));
    }
}
