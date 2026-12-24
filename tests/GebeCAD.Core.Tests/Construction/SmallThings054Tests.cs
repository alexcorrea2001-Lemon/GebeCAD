using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Output;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.54: las pequeñas cosas.</summary>
public class SmallThings054Tests : LinesFixture
{
    private int Base => Doc.Sizes.BaseIndex;

    // ---------- Alargar por las dos puntas ----------

    [Fact]
    public void Alargar_por_las_dos_puntas()
    {
        var line = Line([new(0, 0), new(100, 0)]);
        Stack.Execute(LineEdits.ChangeLengthBoth(Doc, line, LengthMode.Add, 20));
        Near(new Vec2(-20, 0), Start(line));
        Near(new Vec2(120, 0), End(line));
        Stack.Execute(LineEdits.ChangeLengthBoth(Doc, line, LengthMode.Total, 100));
        Near(new Vec2(0, 0), Start(line));
        Near(new Vec2(100, 0), End(line));
        Assert.Throws<ArgumentException>(() => LineEdits.ChangeLengthBoth(Doc, line, LengthMode.Add, -50));
        Line([new(-30, -10), new(-30, 10)]);
        Line([new(140, -10), new(140, 10)]);
        Stack.Execute(LineEdits.ExtendBoth(Doc, line));
        Near(new Vec2(-30, 0), Start(line));
        Near(new Vec2(140, 0), End(line));
    }

    // ---------- Reglas ----------

    [Fact]
    public void Que_piezas_usan_una_regla_y_cambiarle_el_numero()
    {
        var (piece, lines) = Box();
        var a = Doc.LineOf(lines[0]).StartPointId;
        var b = Doc.LineOf(lines[0]).EndPointId;
        foreach (var n in new[] { 3, 5 }) Stack.Execute(new SaveGradeRuleCommand(new GradeRule(n, "", [.. Enumerable.Repeat(new Vec2(n, 0), Doc.Sizes.StepCount)])));
        Stack.Execute(GradeRules.Assign(Doc, [a, b], 3));
        var use = Assert.Single(GradeRules.UsersOf(Doc, 3));
        Assert.Equal((piece, 2), (use.Piece!.Id, use.Points));
        Assert.Empty(GradeRules.UsersOf(Doc, 5));
        Assert.Throws<ArgumentException>(() => Stack.Execute(new RenumberGradeRuleCommand(3, 5)));
        Stack.Execute(new RenumberGradeRuleCommand(3, 12));
        Assert.Equal(12, Doc.RuleNumberOf(a));
        Assert.Equal([5, 12], Doc.GradeRules.Select(r => r.Number));
        Stack.Undo();
        Assert.Equal(3, Doc.RuleNumberOf(b));
    }

    // ---------- Taladro en un lado ----------

    [Fact]
    public void Un_taladro_solo_en_una_mitad_de_la_pieza_simetrica()
    {
        var (piece, lines) = Box();
        Stack.Execute(PieceEdits.MakeMirrored(Doc, piece, lines[3], MirrorNotches.None));
        Stack.Execute(new AddDrillCommand(piece, new Vec2(60, 50), 3));
        Stack.Execute(new AddDrillCommand(piece, new Vec2(100, 50), 3, oneSide: true));
        Assert.Equal(3, Doc.Whole.PieceOf(piece).Drills.Count);
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(3, read.Whole.PieceOf(piece).Drills.Count);
        Stack.Execute(new SetDrillSideCommand(piece, 1, false));
        Assert.Equal(4, Doc.Whole.PieceOf(piece).Drills.Count);
    }

    // ---------- Sin costura y una talla suelta ----------

    [Fact]
    public void Copiar_una_pieza_sin_su_costura()
    {
        var (piece, _) = Box();
        Stack.Execute(PieceMaking.CopyWithoutSeam(Doc, piece));
        var copy = Doc.Pieces[^1];
        Assert.Equal("Pieza sin costura", copy.Name);
        Assert.Equal(180 * 120, Area(copy.Id), 3);
        Assert.All(copy.SeamMm, s => Assert.Equal(0, s));
        Assert.Equal(4, copy.Internals.Count);
        Assert.Equal(160 * 100, Area(piece), 6);
        Assert.True(Doc.PieceCutLine(copy).Min(p => p.X) > 170);
        Assert.Throws<ArgumentException>(() => PieceMaking.CopyWithoutSeam(Doc, copy.Id));
    }

    [Fact]
    public void Sacar_una_talla_como_pieza_suelta()
    {
        var (piece, lines) = Box();
        foreach (var end in new[] { Doc.LineOf(lines[1]).StartPointId, Doc.LineOf(lines[1]).EndPointId })
            Stack.Execute(new SetGradeCommand(end, [.. Enumerable.Repeat(new Vec2(10, 0), Doc.Sizes.StepCount)]));
        Stack.Execute(new AddNotchCommand(piece, lines[0], 80));
        Stack.Execute(PieceMaking.SizeAsPiece(Doc, piece, Base + 2));
        var alone = Doc.Pieces[^1];
        Assert.Equal($"Pieza {Doc.Sizes.Names[Base + 2]}", alone.Name);
        Assert.Equal(180 * 100, Area(alone.Id), 6);
        Assert.All(alone.Edges.SelectMany(e => Doc.LineOf(e.LineId).PointIds), id => Assert.Null(Doc.PointOf(id).Grade));
        Assert.Single(alone.Notches);
        Assert.Equal(160 * 100, Area(piece), 6);
        var small = Doc.ForSize(0);
        Assert.Equal(180 * 100, Math.Abs(Polygon.SignedArea(small.PieceSewLine(small.PieceOf(alone.Id)))), 6);
    }

    // ---------- La talla en el borde ----------

    [Fact]
    public void La_talla_sale_escrita_en_cada_lado_al_imprimir()
    {
        Box();
        var plain = PiecePlotting.Build(Doc, PiecePlot.Default, new DateTime(2026, 1, 1)).Sheet;
        var sheet = PiecePlotting.Build(Doc, PiecePlot.Default with { SizeOnEdge = true }, new DateTime(2026, 1, 1)).Sheet;
        var added = sheet.Texts.Count(t => t.Text.Length == 1) - plain.Texts.Count(t => t.Text.Length == 1);
        // Pegada por dentro a la línea de corte, no en medio del margen: con varias tallas juntas se ve de cuál es.
        Assert.Contains(sheet.Texts, t => t.Text.Length == 1 && Math.Abs(t.At.Y - (sheet.Paths.Where(p => p.Kind == PlotKind.Cut).SelectMany(p => p.Points).Min(p => p.Y) + 1.2 + t.HeightMm / 2)) < 0.01);
        // En los cuatro lados, las letras de cada talla que sale.
        Assert.True(added >= 4 * Doc.Sizes.BaseName.Length && added % (4 * Doc.Sizes.BaseName.Length) == 0, $"{added}");
    }

    // ---------- Holgura hasta una línea de dentro ----------

    private int Inner(int piece, params Vec2[] v)
    {
        var line = Line(v);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var b = new EditBatch();
            var p = d.PieceOf(piece);
            b.ReplacedPieces.Add(p.WithInternals([.. p.Internals, new InternalLine(line, false)]));
            return b;
        }));
        return line;
    }

    [Fact]
    public void Holgura_del_bajo_hasta_una_linea_de_dentro()
    {
        var (piece, lines) = Box();
        // La cadera no llega a los costados: se alarga hasta ellos.
        var hip = Inner(piece, new Vec2(20, 60), new Vec2(140, 60));
        var mark = Inner(piece, new Vec2(80, 30), new Vec2(80, 80));
        Stack.Execute(new AddNotchCommand(piece, lines[0], 80));
        Stack.Execute(Fullness.Along(Doc, piece, lines[0], hip, lines[3], 40, null, null));
        Assert.Equal(200, Length(lines[0]), 3);
        Near(new Vec2(0, 0), Start(lines[0]));
        Near(new Vec2(200, 0), End(lines[0]));
        // De la cadera para arriba, nada: el costado se parte donde la cruza.
        Assert.Equal(5, Doc.PieceOf(piece).Edges.Count);
        Assert.Equal(160 * 100 + 40 * 60 / 2, Area(piece), 3);
        Near(new Vec2(20, 60), Start(hip));
        Near(new Vec2(80 + 20 * 0.5, 30), Start(mark), 0.5);
        Near(new Vec2(80, 80), End(mark));
        Assert.Equal(100, Doc.PieceOf(piece).Notches[0].AlongMm, 3);
        Stack.Undo();
        Assert.Equal(160 * 100, Area(piece), 6);
        Assert.Equal(4, Doc.PieceOf(piece).Edges.Count);
    }

    [Fact]
    public void La_holgura_hasta_una_de_dentro_vale_hacia_el_otro_lado_y_desde_un_punto()
    {
        var (piece, lines) = Box();
        var hip = Inner(piece, new Vec2(0, 60), new Vec2(160, 60));
        Stack.Execute(Fullness.Along(Doc, piece, lines[0], hip, lines[1], -20, new Vec2(80, 0), null));
        Near(new Vec2(20, 0), Start(lines[0]));
        Near(new Vec2(160, 0), End(lines[0]));
        Assert.Equal(160 * 100 - 20 * 60 / 2, Area(piece), 3);
        Assert.Contains("uno de los dos lados", Assert.Throws<ArgumentException>(() => Fullness.Along(Doc, piece, lines[0], hip, lines[2], 10, null, null)).Message);
        var across = Inner(piece, new Vec2(80, 20), new Vec2(80, 80));
        Assert.Throws<ArgumentException>(() => Fullness.Along(Doc, piece, lines[0], across, lines[3], 10, null, null));
    }

    // ---------- Saltarse un trozo al caminar ----------

    [Fact]
    public void Saltarse_un_trozo_al_caminar()
    {
        var (a, la) = Box();
        Stack.Execute(new AddNotchCommand(a, la[0], 50));
        Stack.Execute(new AddNotchCommand(a, la[0], 100));
        Stack.Execute(PieceMaking.CopyWithoutSeam(Doc, a));
        var still = Doc.PieceOf(a);
        var walker = Doc.Pieces[^1];
        var corner = Doc.PieceSewLine(walker)[0];
        (Vec2, Vec2)[] skip = [(new Vec2(60, 0), new Vec2(40, 0))];
        var walk = Contour.Walk(Doc, still, new Vec2(0, 0), walker, corner, skipA: skip);
        Assert.Equal(520 - 20, walk.LengthA, 6);
        // Se pasa del 40 al 60 sin andar, y el piquete de en medio no cuenta.
        Near(new Vec2(39, 0), walk.PointA(39));
        Near(new Vec2(61, 0), walk.PointA(41));
        Assert.Equal([80.0], walk.NotchesA.Select(x => Math.Round(x, 6)));
        Assert.Equal(40, walk.ClosestA(new Vec2(50, 0)), 6);
        Assert.Equal(80, walk.ClosestA(new Vec2(100, 0)), 6);
        Assert.Single(walk.SkippedA);

        var side = new WalkSide([new CurvePart(la[0], false), new CurvePart(la[1], false)]) { Skips = [((la[0], new Vec2(150, 0)), (la[1], new Vec2(160, 30)))] };
        var route = SeamWalk.Side(Doc, side);
        Assert.Equal(260 - 40, route.Length, 6);
        Near(new Vec2(160, 35), route.At(155).Point);
        Assert.Equal([50.0, 100.0], route.Notches.Select(x => Math.Round(x, 6)));
    }
}
