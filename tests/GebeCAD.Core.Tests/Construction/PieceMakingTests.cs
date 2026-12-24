using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.34: crear piezas por medidas, vista, extraer, partir, juntar, doblar y encoger o estirar.</summary>
public class PieceMakingTests : LinesFixture
{
    private static readonly PieceNaming Plain = new(null, false);

    private Vec2[] Sew(int id) => [.. Doc.PieceSewLine(Doc.PieceOf(id))];
    private double Width(int id) => Sew(id).Max(p => p.X) - Sew(id).Min(p => p.X);
    private double Height(int id) => Sew(id).Max(p => p.Y) - Sew(id).Min(p => p.Y);
    private PieceEntity Named(string name) => Doc.Pieces.Single(p => p.Name == name);

    private int Inner(int piece, params Vec2[] v)
    {
        var id = Line(v);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            var p = d.PieceOf(piece);
            b.ReplacedPieces.Add(p.WithInternals([.. p.Internals, new InternalLine(id, false)]));
            return b;
        }));
        return id;
    }

    // ---------- Por medidas ----------

    [Fact]
    public void Falda_de_capa_un_cuarto()
    {
        Stack.Execute(PieceMaking.Skirt(Doc, new Vec2(0, 0), 700, 600, true, new PieceNaming("Capa", true)));
        var p = Named("Capa");
        var r = 700 / (2 * Math.PI);
        Assert.Equal(Math.PI / 4 * ((r + 600) * (r + 600) - r * r), Area(p.Id), 500.0);
        Assert.Contains(p.Edges, e => Math.Abs(Length(e.LineId) - 175) < 0.3);
        Assert.Contains(p.Edges, e => Math.Abs(Length(e.LineId) - 600) < 1e-6);
        Assert.Single(Doc.MarkedPoints);
        // «Añadir al modelo»: se corta una, del primer tejido.
        Assert.Equal(1, Doc.Model.CutOf(p.Id)!.Quantity);
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMaking.Skirt(Doc, new Vec2(0, 0), 0, 600, false, Plain)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(-15)]
    public void Cuello_con_el_escote_exacto(double degrees)
    {
        Stack.Execute(PieceMaking.Collar(Doc, new Vec2(0, 0), 70, 80, 110, degrees, 1, false, Plain));
        var p = Doc.Pieces[0];
        Assert.Contains(p.Edges, e => Math.Abs(Length(e.LineId) - 190) < 0.3);
        Assert.Equal(2, p.Edges.Count(e => Math.Abs(Length(e.LineId) - 70) < 0.01));
        var notch = Assert.Single(p.Notches);
        Assert.Equal(80, notch.AlongMm, 0.1);
        Stack.Undo();
        Stack.Execute(PieceMaking.Collar(Doc, new Vec2(0, 0), 70, 80, 110, degrees, 1, true, Plain));
        p = Doc.Pieces[0];
        Assert.Equal(2, p.Notches.Count);
        Assert.Contains(p.Internals, i => i.Fold);
    }

    // ---------- Partir ----------

    [Fact]
    public void Partir_por_una_linea_de_dentro_que_no_llega_al_borde()
    {
        var (piece, _) = Box();
        var line = Inner(piece, new(60, 30), new(60, 70));
        var crossing = Inner(piece, new(20, 50), new(140, 50));
        Stack.Execute(PieceMaking.Split(Doc, piece, CutPath.Along(line), 10, false, "Uno", "Dos", false));
        Assert.Equal(6000, Area(Named("Uno").Id), 3);
        Assert.Equal(10000, Area(Named("Dos").Id), 3);
        Assert.Null(Doc.FindPiece(piece));
        // La interna que cruzaba el corte queda partida: un trozo en cada parte.
        Assert.Equal(40, Length(Assert.Single(Named("Uno").Internals).LineId), 3);
        Assert.Equal(80, Length(Assert.Single(Named("Dos").Internals).LineId), 3);
        Stack.Undo();
        Assert.Equal(120, Length(crossing), 6);
    }

    [Fact]
    public void Partir_por_puntos_y_conservar_la_original()
    {
        var (piece, _) = Box();
        Stack.Execute(PieceMaking.Split(Doc, piece, CutPath.Through([new(40, 0), new(60, 50), new(40, 100)]), 0, true, null, null, false));
        Assert.Equal(3, Doc.Pieces.Count);
        Assert.Equal(16000, Area(piece), 6);
        var parts = Doc.Pieces.Where(p => p.Id != piece).ToArray();
        Assert.Equal(16000, parts.Sum(p => Area(p.Id)), 3);
        Assert.All(parts, p => Assert.True(Sew(p.Id).Min(q => q.X) > 160));
        // Cada una con sus líneas: mover una no toca la original.
        Assert.DoesNotContain(parts.SelectMany(p => p.Edges), e => Doc.PieceOf(piece).UsesLine(e.LineId));
    }

    [Theory]
    [InlineData(SplitWay.Horizontal)]
    [InlineData(SplitWay.Vertical)]
    [InlineData(SplitWay.DiagonalUp)]
    [InlineData(SplitWay.DiagonalDown)]
    public void Partir_recto_por_un_punto(SplitWay way)
    {
        var (piece, _) = Box();
        Stack.Execute(PieceMaking.Split(Doc, piece, CutPath.At(new Vec2(60, 40), way), 0, false, "A", "B", false));
        Assert.Equal(16000, Area(Named("A").Id) + Area(Named("B").Id), 3);
        // A: la de arriba o la de la izquierda.
        var (a, b) = (PieceMoves.Center(Doc, Named("A").Id), PieceMoves.Center(Doc, Named("B").Id));
        Assert.True(way == SplitWay.Horizontal ? a.Y > b.Y : way == SplitWay.Vertical ? a.X < b.X : a.DistanceTo(b) > 1);
        if (way == SplitWay.Horizontal) Assert.Equal(9600, Area(Named("A").Id), 3);
        if (way == SplitWay.Vertical) Assert.Equal(6000, Area(Named("A").Id), 3);
    }

    [Fact]
    public void Partir_fuera_de_la_pieza_avisa()
    {
        var (piece, _) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMaking.Split(Doc, piece, CutPath.At(new Vec2(60, 400), SplitWay.Horizontal), 0, false, null, null, false)));
        Assert.Single(Doc.Pieces);
    }

    // ---------- Vista y extraer ----------

    [Fact]
    public void Vista_del_lado_elegido_sin_tocar_la_pieza()
    {
        var (piece, _) = Box();
        var line = Inner(piece, new(30, 20), new(30, 80));
        Stack.Execute(PieceMaking.Facing(Doc, piece, CutPath.Along(line), new Vec2(10, 50), 12, new PieceNaming("Vista", false)));
        Assert.Equal(16000, Area(piece), 6);
        Assert.Equal(60, Length(line), 6);
        var facing = Named("Vista");
        Assert.Equal(3000, Area(facing.Id), 3);
        Assert.Contains(12, facing.SeamMm);
        Assert.Equal(2, Doc.Pieces.Count);
        // La vista es estrecha: su hilo cabe dentro, con la misma dirección.
        Assert.True(KeepGrainInside.IsInside(Doc, facing));
        Assert.Equal(facing.GrainStart.Y, facing.GrainEnd.Y, 6);
        // No quedan líneas sueltas de la parte que no se quería.
        var used = Doc.Pieces.SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))).ToHashSet();
        Assert.All(Doc.Lines, l => Assert.Contains(l.Id, used));
    }

    [Fact]
    public void Extraer_una_o_varias_zonas()
    {
        var (piece, _) = Box();
        Inner(piece, new(60, 0), new(60, 100));
        Inner(piece, new(0, 40), new(160, 40));
        var small = Inner(piece, new(20, 60), new(40, 80));
        Stack.Execute(PieceMaking.Extract(Doc, piece, [new Vec2(30, 70)], true, 10, new PieceNaming("Una", false)));
        Assert.Equal(3600, Area(Named("Una").Id), 3);
        Assert.Equal(Length(small), Length(Assert.Single(Named("Una").Internals).LineId), 6);
        Stack.Execute(PieceMaking.Extract(Doc, piece, [new Vec2(30, 70), new Vec2(100, 70)], false, 10, new PieceNaming("Dos", false)));
        Assert.Equal(9600, Area(Named("Dos").Id), 3);
        Assert.Empty(Named("Dos").Internals);
        Assert.Equal(16000, Area(piece), 6);
        Assert.Equal(3, Doc.PieceOf(piece).Internals.Count);
        // Zonas que no se tocan por un lado: no forman una pieza.
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMaking.Extract(Doc, piece, [new Vec2(30, 70), new Vec2(100, 20)], false, 10, Plain)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMaking.Extract(Doc, piece, [new Vec2(500, 70)], false, 10, Plain)));
    }

    // ---------- Juntar ----------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Juntar_por_dos_lineas_aunque_esten_separadas(bool keepLine)
    {
        var (a, la) = Box();
        var rect = Construct.Rectangle(new Vec2(400, 300), 90, 100);
        Stack.Execute(rect);
        var other = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(other);
        // El lado derecho de la primera con el izquierdo de la otra (los dos miden 100).
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], other.CreatedId, rect.CreatedLineIds[3], false, keepLine, new PieceNaming("Junta", false)));
        var made = Assert.Single(Doc.Pieces);
        Assert.Equal("Junta", made.Name);
        Assert.Equal(25000, Area(made.Id), 2);
        Assert.Equal(keepLine ? 1 : 0, made.Internals.Count);
        // La segunda no se mueve: su orientación manda.
        Assert.Contains(Sew(made.Id), p => p.NearlyEquals(new Vec2(490, 300), 0.01));
        Stack.Undo();
        Assert.Equal(2, Doc.Pieces.Count);
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], other.CreatedId, rect.CreatedLineIds[3], true, keepLine, new PieceNaming("Junta", false)));
        Assert.Equal(3, Doc.Pieces.Count);
        Assert.Equal(16000, Area(a), 6);
        Assert.Equal(25000, Area(Named("Junta").Id), 2);
    }

    [Fact]
    public void Juntar_lados_de_distinto_largo_deja_el_escalon()
    {
        var (a, la) = Box();
        var rect = Construct.Rectangle(new Vec2(400, 300), 90, 60);
        Stack.Execute(rect);
        var other = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(other);
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], other.CreatedId, rect.CreatedLineIds[3], false, false, Plain));
        Assert.Equal(16000 + 5400, Area(Assert.Single(Doc.Pieces).Id), 2);
    }

    /// <summary>Dos piezas para unir: la caja (su lado derecho mide 100) y otra más allá, de 90 de ancho. Se escala lo que diga cada prueba.</summary>
    private (int A, int[] La, int B, int[] Lb) Pair(double height = 100)
    {
        var (a, la) = Box();
        var rect = Construct.Rectangle(new Vec2(400, 300), 90, height);
        Stack.Execute(rect);
        var other = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(other);
        return (a, la, other.CreatedId, [.. rect.CreatedLineIds]);
    }

    private void Grow(int point, double x, double y) => Stack.Execute(new SetGradeCommand(point, [.. Enumerable.Repeat(new Vec2(x, y), Doc.Sizes.StepCount)]));

    private double AreaAt(int size)
    {
        var sized = Doc.ForSize(size);
        return Math.Abs(Polygon.SignedArea(sized.PieceSewLine(sized.PieceOf(Assert.Single(Doc.Pieces).Id))));
    }

    [Theory]
    [InlineData(JoinGrading.SizeBySize, (165 + 90) * 110)]
    [InlineData(JoinGrading.Turned, (160 + 90) * 110)]
    public void Juntar_con_el_escalado_talla_a_talla_o_tal_como_estaba(JoinGrading grading, double expected)
    {
        var (a, la, b, lb) = Pair();
        // La caja crece 5 a la derecha y 10 a lo alto en cada talla; la otra, 10 a lo alto.
        Grow(Doc.LineOf(la[1]).StartPointId, 5, 0);
        Grow(Doc.LineOf(la[1]).EndPointId, 5, 10);
        Grow(Doc.LineOf(la[3]).StartPointId, 0, 10);
        Grow(Doc.LineOf(lb[1]).EndPointId, 0, 10);
        Grow(Doc.LineOf(lb[3]).StartPointId, 0, 10);
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], b, lb[3], false, false, Plain, new JoinOptions(grading)));
        Assert.Equal(25000, AreaAt(Doc.Sizes.BaseIndex), 3);
        Assert.Equal(expected, AreaAt(Doc.Sizes.BaseIndex + 1), 3);
    }

    [Theory]
    [InlineData(JoinRule.Still, 20)]
    [InlineData(JoinRule.Moved, 10)]
    [InlineData(JoinRule.Average, 15)]
    [InlineData(JoinRule.None, 0)]
    public void Se_elige_que_escalado_se_queda_en_la_union(JoinRule rule, double expected)
    {
        var (a, la, b, lb) = Pair();
        Grow(Doc.LineOf(la[1]).EndPointId, 0, 10);
        Grow(Doc.LineOf(lb[3]).StartPointId, 0, 20);
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], b, lb[3], false, false, Plain, new JoinOptions(JoinGrading.Turned, rule)));
        var top = Doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(400, 400), 0.01));
        Assert.Equal(expected, top.Grade?[0].Y ?? 0, 6);
        Stack.Undo();
        Assert.Equal(20, Doc.PointOf(Doc.LineOf(lb[3]).StartPointId).Grade![0].Y);
    }

    [Fact]
    public void Juntar_con_los_numeros_contados_desde_el_hilo_de_la_otra()
    {
        var (a, la, b, lb) = Pair();
        var corner = Doc.LineOf(la[3]).StartPointId; // arriba a la izquierda
        Grow(corner, 3, 10);
        Stack.Execute(new SetGrainCommand(b, new Vec2(440, 320), new Vec2(440, 380)));
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], b, lb[3], false, false, Plain, new JoinOptions(JoinGrading.OtherGrain)));
        // Su hilo iba a lo ancho y el de la otra va a lo alto: lo que era «a lo largo del hilo» lo sigue siendo.
        Near(new Vec2(-10, 3), Doc.PointOf(corner).Grade![0]);
    }

    [Fact]
    public void Juntar_casando_dos_sitios_deja_un_escalon_a_cada_lado()
    {
        var (a, la, b, lb) = Pair(60);
        // El medio del lado de la caja (50) con el medio del otro (30).
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], b, lb[3], false, true, Plain, new JoinOptions(FirstAlongMm: 50, SecondAlongMm: 30)));
        var made = Assert.Single(Doc.Pieces);
        Assert.Equal(16000 + 5400, Area(made.Id), 2);
        Assert.Contains(Sew(made.Id), p => p.NearlyEquals(new Vec2(400, 280), 0.01));
        Assert.Contains(Sew(made.Id), p => p.NearlyEquals(new Vec2(400, 380), 0.01));
        Assert.Equal(60, Length(Assert.Single(made.Internals).LineId), 4);
        // Con la primera más corta que la segunda, lo mismo.
        Stack.Undo();
        Stack.Execute(PieceMaking.Join(Doc, b, lb[3], a, la[1], false, false, Plain, new JoinOptions(FirstAlongMm: 10, SecondAlongMm: 20)));
        Assert.Equal(16000 + 5400, Area(Assert.Single(Doc.Pieces).Id), 2);
        Stack.Undo();
        Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMaking.Join(Doc, a, la[1], b, lb[3], false, false, Plain, new JoinOptions(FirstAlongMm: 0, SecondAlongMm: 0))));
        Assert.Equal(2, Doc.Pieces.Count);
    }

    // ---------- Doblar ----------

    [Fact]
    public void Doblar_por_una_linea_y_volver_a_desdoblar()
    {
        var (piece, _) = Box();
        var line = Inner(piece, new(80, 20), new(80, 80));
        var far = Inner(piece, new(120, 30), new(140, 30));
        Stack.Execute(PieceMaking.Fold(Doc, piece, CutPath.Along(line), new Vec2(10, 50), true, false, 0));
        var p = Assert.Single(Doc.Pieces);
        Assert.Equal(piece, p.Id);
        Assert.Equal("Pieza", p.Name);
        Assert.Equal(8000, Area(piece), 3);
        Assert.Contains(0, p.SeamMm);
        // La interna del otro lado pasa reflejada.
        Assert.Equal(20, Length(Assert.Single(p.Internals).LineId), 6);
        Assert.True(Sew(piece).Max(q => q.X) < 80.01);
        Assert.Null(Doc.FindLine(far));
        Stack.Undo();
        Stack.Execute(PieceMaking.Fold(Doc, piece, CutPath.Along(line), new Vec2(10, 50), false, true, 0));
        // 0.49: queda simétrica. Se trabaja esa mitad y sale entera.
        Assert.Equal(8000, Area(piece), 3);
        Assert.True(Doc.IsMirrored(Doc.PieceOf(piece)));
        Assert.Equal(16000, Math.Abs(Polygon.SignedArea(Doc.Whole.PieceSewLine(Doc.Whole.PieceOf(piece)))), 3);
        Stack.Execute(PieceMaking.OpenFold(Doc, piece));
        Assert.Equal(16000, Area(piece), 3);
        Assert.Single(Doc.PieceOf(piece).Internals, i => i.Fold);
        // Ya tiene lomo: se dobla por él sin decir la línea, y abrirla lo quita.
        var fold = PieceMaking.FoldLine(Doc.PieceOf(piece));
        Assert.NotNull(fold);
        Stack.Execute(PieceMaking.OpenFold(Doc, piece));
        Assert.Null(PieceMaking.FoldLine(Doc.PieceOf(piece)));
    }

    [Fact]
    public void Doblar_casando_dos_puntos()
    {
        var (piece, _) = Box();
        Stack.Execute(PieceMaking.Fold(Doc, piece, CutPath.Matching(new Vec2(0, 0), new Vec2(160, 0)), new Vec2(150, 50), false, false, 0));
        Assert.Equal(8000, Area(piece), 3);
        Assert.True(Sew(piece).Min(q => q.X) > 79.99);
    }

    // ---------- Encoger o estirar ----------

    [Fact]
    public void Encoger_en_porcentaje_y_en_medida_y_quitarlo()
    {
        var (piece, l) = Box();
        Stack.Execute(new AddNotchCommand(piece, l[0], 40));
        Stack.Execute(new AddDrillCommand(piece, new Vec2(40, 50), 3));
        Stack.Execute(Shrinkage.Percent(Doc, [piece], 10, -50));
        Assert.Equal(176, Width(piece), 6);
        Assert.Equal(50, Height(piece), 6);
        Assert.Equal(44, Doc.PieceOf(piece).Notches[0].AlongMm, 3);
        Near(new(80 + (40 - 80) * 1.1, 50), Doc.PieceOf(piece).Drills[0].Position);
        Assert.Equal(10, Doc.PieceOf(piece).SeamMm[0]);
        Assert.NotNull(Doc.ShrinkOf(piece));
        Stack.Execute(Shrinkage.Linear(Doc, [piece], 4, 10));
        Assert.Equal(180, Width(piece), 6);
        Assert.Equal(60, Height(piece), 6);
        // Girada, al quitarlo vuelve a su tamaño pero sigue girada.
        Stack.Execute(PieceMoves.Rotate(Doc, piece, 90, new Vec2(0, 0)));
        var again = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.NotNull(again.ShrinkOf(piece));
        Stack.Execute(Shrinkage.Remove(Doc, [piece]));
        Assert.Equal(100, Width(piece), 6);
        Assert.Equal(160, Height(piece), 6);
        Assert.Equal(40, Doc.PieceOf(piece).Notches[0].AlongMm, 3);
        Assert.Null(Doc.ShrinkOf(piece));
        Stack.Undo();
        Assert.NotNull(Doc.ShrinkOf(piece));
    }

    [Fact]
    public void Encoger_que_no_vale()
    {
        var (piece, _) = Box();
        Assert.Throws<ArgumentException>(() => Stack.Execute(Shrinkage.Percent(Doc, [piece], 0, 0)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Shrinkage.Percent(Doc, [piece], -100, 0)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Shrinkage.Linear(Doc, [piece], -160, 0)));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Shrinkage.Remove(Doc, [piece])));
    }

    /// <summary>Antes, al pinchar en una pieza que nada parte por dentro, el programa daba un error.</summary>
    [Fact]
    public void Extraer_de_una_pieza_sin_partir_lo_explica()
    {
        var draw = Construct.Rectangle(new Vec2(900, 0), 100, 80);
        Stack.Execute(draw);
        var create = new CreatePieceCommand(draw.CreatedLineIds, "Lisa");
        Stack.Execute(create);
        var zones = new PieceMaking.Zones(Doc, create.CreatedId);
        Assert.Null(zones.At(new Vec2(950, 40)));
        Assert.Contains("no hay zonas", zones.WhyNot(new Vec2(950, 40)));
        var e = Assert.Throws<ArgumentException>(() => Stack.Execute(PieceMaking.Extract(Doc, create.CreatedId, [new Vec2(950, 40)], true, 10, Plain)));
        Assert.Contains("no hay zonas", e.Message);
    }
}
