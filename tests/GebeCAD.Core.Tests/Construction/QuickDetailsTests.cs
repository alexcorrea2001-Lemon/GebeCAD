using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.Core.Tests.Construction;

/// <summary>0.49: alargar hasta otra línea, recortar todas, copiar una pinza, taladros metidos y la regla en los bordes.</summary>
public class QuickDetailsTests : LinesFixture
{
    // ---------- Alargar hasta otra línea ----------

    [Fact]
    public void Una_recta_se_alarga_hasta_la_que_tiene_delante()
    {
        var line = Line([new(0, 0), new(100, 0)]);
        Line([new(180, -50), new(180, 80)]);
        Line([new(300, -50), new(300, 80)]);
        Stack.Execute(LineEdits.ExtendTo(Doc, line, atStart: false));
        Near(new(180, 0), End(line));
        Stack.Undo();
        Near(new(100, 0), End(line));
        Assert.Contains("camino", Assert.Throws<ArgumentException>(() => LineEdits.ExtendTo(Doc, line, atStart: true)).Message);
    }

    [Fact]
    public void Se_puede_decir_hasta_cual_y_tambien_acorta()
    {
        var line = Line([new(0, 0), new(100, 0)]);
        Line([new(180, -50), new(180, 80)]);
        var far = Line([new(300, -50), new(300, 80)]);
        var across = Line([new(40, -50), new(40, 80)]);
        var aside = Line([new(0, 50), new(90, 50)]);
        Stack.Execute(LineEdits.ExtendTo(Doc, line, false, far));
        Near(new(300, 0), End(line));
        Stack.Execute(LineEdits.ExtendTo(Doc, line, false, across));
        Near(new(40, 0), End(line));
        Assert.Throws<ArgumentException>(() => LineEdits.ExtendTo(Doc, line, false, aside));
    }

    [Fact]
    public void Una_curva_sigue_su_direccion_hasta_la_otra()
    {
        var curve = Line([new(0, 0), new(60, 30), new(120, 30)]);
        var wall = Line([new(200, -100), new(200, 200)]);
        Stack.Execute(LineEdits.ExtendTo(Doc, curve, false, wall));
        Assert.Equal(200, End(curve).X, 3);
    }

    // ---------- Recortar todas ----------

    private int Inside(int piece, params Vec2[] points)
    {
        var line = Line(points);
        Stack.Execute(new ApplyEditCommand("", d =>
        {
            var b = new EditBatch();
            b.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([.. d.PieceOf(piece).Internals, new(line, false)]));
            return b;
        }));
        return line;
    }

    [Fact]
    public void Recorta_de_una_vez_todo_lo_que_se_sale()
    {
        var (piece, _) = Box();
        var a = Inside(piece, new(-40, 30), new(100, 30));
        var b = Inside(piece, new(50, -20), new(50, 140));
        var c = Inside(piece, new(20, 60), new(80, 60));
        Stack.Execute(ContourSwap.ClipAll(Doc, piece));
        Near(new(0, 30), Start(a));
        Near(new(100, 30), End(a));
        Near(new(50, 0), Start(b));
        Near(new(50, 100), End(b));
        Assert.Equal(60, Length(c), 6);
        Stack.Undo();
        Near(new(-40, 30), Start(a));
        Stack.Redo();
        Assert.Throws<ArgumentException>(() => ContourSwap.ClipAll(Doc, piece));
    }

    // ---------- Pinzas ----------

    private DartShape Shape(int piece, int index = 0) => DartGeometry.Shape(Doc, Doc.PieceOf(piece), Doc.PieceOf(piece).Darts[index]);

    private (int First, int Second, int[] Lines) TwoPieces()
    {
        var (first, _) = Box();
        var rect = Construct.Rectangle(new Vec2(400, 0), 200, 150);
        Stack.Execute(rect);
        var create = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(create);
        return (first, create.CreatedId, [.. rect.CreatedLineIds]);
    }

    [Fact]
    public void Copiar_una_pinza_a_otra_pieza()
    {
        var (first, second, lines) = TwoPieces();
        var bottom = Doc.PieceOf(first).Edges[0].LineId;
        Stack.Execute(Darts.Create(Doc, first, bottom, new(80, 0), new(80, 60), 20, 60, 0, DartPress.TowardA, true, DartAxis.Square));
        Stack.Execute(Darts.Copy(Doc, first, 0, second, lines[1], new(600, 80), mirrored: false));
        var (from, to) = (Shape(first), Shape(second));
        Assert.Equal(from.MouthMm, to.MouthMm, 3);
        Assert.Equal(from.LengthMm, to.LengthMm, 3);
        Near(new(540, 80), to.Apex);
        Assert.Contains(Doc.PieceOf(second).Drills, d => d.Position.NearlyEquals(to.Apex, 0.01));
        Assert.Equal(2, Doc.PieceOf(second).Notches.Count);
        Stack.Undo();
        Assert.Empty(Doc.PieceOf(second).Darts);
        // Y en la misma pieza, en otro borde.
        Stack.Execute(Darts.Copy(Doc, first, 0, first, Doc.PieceOf(first).Edges.Select(e => e.LineId).First(id => Doc.LineVertices(Doc.LineOf(id)).All(v => v.X > 159)), new(160, 50), false));
        Assert.Equal(2, Doc.PieceOf(first).Darts.Count);
    }

    [Theory]
    [InlineData(false, 420)]
    [InlineData(true, 380)]
    public void Una_pinza_inclinada_se_copia_con_su_inclinacion_o_al_reves(bool mirrored, double apexX)
    {
        var (first, second, lines) = TwoPieces();
        var bottom = Doc.PieceOf(first).Edges[0].LineId;
        Stack.Execute(Darts.Create(Doc, first, bottom, new(80, 0), new(100, 60), 20, null, 0, DartPress.TowardA, false, DartAxis.Free));
        Stack.Execute(Darts.Copy(Doc, first, 0, second, lines[0], new(500, 0), mirrored));
        Near(new(apexX + 100, 60), Shape(second).Apex, 0.1);
        Assert.Empty(Doc.PieceOf(second).Drills);
    }

    [Fact]
    public void Taladros_metidos_hacia_dentro_de_la_pinza()
    {
        var (piece, lines) = Box();
        Stack.Execute(Darts.Create(Doc, piece, lines[0], new(80, 0), new(80, 60), 20, 60, 0, DartPress.TowardA, true, DartAxis.Square, new DartDrills(5, Legs: true)));
        var s = Shape(piece);
        var drills = Doc.PieceOf(piece).Drills;
        Assert.Equal(3, drills.Count);
        Assert.Contains(drills, d => d.Position.NearlyEquals(new Vec2(80, 55), 0.01));
        var center = (s.Apex + s.MouthA + s.MouthB) * (1.0 / 3);
        foreach (var corner in new[] { s.MouthA, s.MouthB })
            Assert.Contains(drills, d => Math.Abs(d.Position.DistanceTo(corner) - 5) < 0.01 && d.Position.DistanceTo(center) < corner.DistanceTo(center));
        Assert.Throws<ArgumentException>(() => Stack.Execute(Darts.Create(Doc, piece, lines[2], new(80, 100), new(80, 70), 10, 30, 0, DartPress.TowardA, true, DartAxis.Square, new DartDrills(60, false))));
    }

    [Fact]
    public void En_la_de_doble_punta_tambien()
    {
        var (piece, _) = Box();
        Stack.Execute(Darts.Diamond(Doc, piece, new(80, 50), 20, 30, 30, true, new Vec2(0, 1), insetMm: 4));
        var drills = Doc.PieceOf(piece).Drills.Select(d => d.Position).ToArray();
        Assert.Equal(4, drills.Length);
        Assert.Contains(drills, d => d.NearlyEquals(new Vec2(80, 76), 0.01));
        Assert.Contains(drills, d => d.NearlyEquals(new Vec2(86, 50), 0.01));
    }

    // ---------- Regla en los bordes ----------

    [Fact]
    public void La_regla_escribe_centimetros_redondos_y_sin_amontonarse()
    {
        foreach (var zoom in new[] { 0.02, 0.1, 0.37, 1, 3.78, 40 })
        {
            var ticks = RulerScale.Ticks(-123.4, zoom, 800, up: false, 10);
            var big = ticks.Where(t => t.Label is not null).ToArray();
            Assert.InRange(big.Length, 2, 17);
            Assert.All(big.Zip(big.Skip(1)), p => Assert.True(p.Second.Px - p.First.Px >= 45));
            Assert.All(ticks, t => Assert.InRange(t.Px, 0, 800));
            Assert.True(ticks.Count > big.Length);
        }
    }

    [Fact]
    public void La_regla_pone_cada_numero_en_su_sitio()
    {
        var ticks = RulerScale.Ticks(-100, 1, 400, up: false, 10);
        Assert.Equal(100, ticks.Single(t => t.Label == "0").Px, 6);
        Assert.Equal(200, ticks.Single(t => t.Label == "10").Px, 6);
        // Hacia arriba crece: el sitio de más abajo es el número más pequeño.
        var up = RulerScale.Ticks(300, 1, 400, up: true, 10);
        Assert.Equal(300, up.Single(t => t.Label == "0").Px, 6);
        Assert.Equal(200, up.Single(t => t.Label == "10").Px, 6);
        Assert.Contains(RulerScale.Ticks(0, 40, 400, false, 10), t => t.Label == "0,2");
    }
}
