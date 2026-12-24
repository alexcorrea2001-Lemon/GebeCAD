using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Verification;

/// <summary>0.37: información de punto, línea y pieza, y pasar de uno a otro sin cerrar («Seguimiento»).</summary>
public class TrackingTests : LinesFixture
{
    private int At(double x, double y) => Doc.Points.First(p => p.Position.NearlyEquals(new Vec2(x, y), 0.01)).Id;

    private TrackPoint On(int piece, double x, double y) => Tracking.Points(Doc, piece, PointFilter.All).First(t => t.At.NearlyEquals(new Vec2(x, y), 0.01));

    private int Inner(int piece, Vec2 a, Vec2 b)
    {
        var line = Line([a, b]);
        Stack.Execute(new ApplyEditCommand("x", d =>
        {
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(d.PieceOf(piece).WithInternals([.. d.PieceOf(piece).Internals, new InternalLine(line, false)]));
            return batch;
        }));
        return line;
    }

    [Fact]
    public void Los_puntos_van_en_el_sentido_del_reloj_con_los_piquetes_en_su_sitio()
    {
        var (piece, lines) = Box();
        Stack.Execute(new AddNotchCommand(piece, lines[0], 40));
        Inner(piece, new(20, 50), new(80, 50));
        var all = Tracking.Points(Doc, piece, PointFilter.All);
        Assert.Equal(7, all.Count);
        var first = all.ToList().FindIndex(t => t.PointId == At(160, 0));
        var next = Enumerable.Range(1, 4).Select(i => all[(first + i) % 5].At).ToArray();
        // De abajo a la derecha, por el bajo hacia la izquierda, y luego hacia arriba.
        Near(new Vec2(40, 0), next[0]);
        Near(new Vec2(0, 0), next[1]);
        Near(new Vec2(0, 100), next[2]);
        Near(new Vec2(160, 100), next[3]);
        Assert.Equal(0, all[(first + 1) % 5].NotchIndex);
        Assert.Null(all[(first + 1) % 5].PointId);
        // Los de dentro, al final.
        Near(new Vec2(20, 50), all[5].At);
        Near(new Vec2(80, 50), all[6].At);
    }

    [Fact]
    public void Filtros_de_puntos()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.InsertPoint(Doc, lines[2], 50));
        Stack.Execute(new AddNotchCommand(piece, lines[0], 40));
        Stack.Execute(new AddNotchCommand(piece, lines[1], 0));
        Stack.Execute(new SetGradeCommand(At(0, 0), Enumerable.Repeat(new Vec2(1, 0), Doc.Sizes.StepCount).ToArray()));
        Assert.Equal(6, Tracking.Points(Doc, piece, PointFilter.All).Count);
        Assert.Equal(At(0, 0), Assert.Single(Tracking.Points(Doc, piece, PointFilter.Graded)).PointId);
        Assert.Equal(4, Tracking.Points(Doc, piece, PointFilter.LineEnds).Count);
        Assert.Single(Tracking.Points(Doc, piece, PointFilter.Intermediate));
        // El piquete de la esquina y el punto de la esquina son el mismo sitio.
        var notches = Tracking.Points(Doc, piece, PointFilter.Notches);
        Assert.Equal(2, notches.Count);
        Assert.Contains(notches, t => t.PointId == At(160, 0) && t.NotchIndex == 1);
    }

    [Fact]
    public void Puntos_y_lineas_sueltos()
    {
        var (piece, _) = Box();
        Stack.Execute(new AddPointCommand(new Vec2(500, 500)));
        var free = Line([new(300, 0), new(400, 0)]);
        Assert.Equal(3, Tracking.Points(Doc, null, PointFilter.All).Count);
        Assert.Equal(At(500, 500), Assert.Single(Tracking.Points(Doc, null, PointFilter.Loose)).PointId);
        Assert.Equal([free], Tracking.Lines(Doc, null, LineFilter.All));
        Assert.Equal(4, Tracking.Lines(Doc, piece, LineFilter.All).Count);
    }

    [Fact]
    public void Lineas_en_orden_y_por_tipo()
    {
        var (piece, lines) = Box();
        var inner = Inner(piece, new(20, 50), new(80, 50));
        var all = Tracking.Lines(Doc, piece, LineFilter.All);
        Assert.Equal(inner, all[^1]);
        // Después del bajo, hacia la izquierda: el lado izquierdo.
        Assert.Equal(lines[3], all[(all.ToList().IndexOf(lines[0]) + 1) % 4]);
        Assert.Equal([inner], Tracking.Lines(Doc, piece, LineFilter.Internal));
        Assert.Equal(4, Tracking.Lines(Doc, piece, LineFilter.Contour).Count);
    }

    [Fact]
    public void Pasar_al_siguiente_da_la_vuelta()
    {
        Assert.Equal(2, Tracking.Step([1, 2, 3], 1, 1));
        Assert.Equal(1, Tracking.Step([1, 2, 3], 3, 1));
        Assert.Equal(3, Tracking.Step([1, 2, 3], 1, -1));
        Assert.Equal(1, Tracking.Step([1, 2, 3], 9, 1));
        Assert.Equal(0, Tracking.Step(Array.Empty<int>(), 9, 1));
    }

    [Fact]
    public void Leer_y_cambiar_un_punto_de_una_vez()
    {
        var (piece, _) = Box();
        Stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", Enumerable.Repeat(new Vec2(5, 0), Doc.Sizes.StepCount).ToArray())));
        var at = On(piece, 160, 0);
        var form = InfoEdits.Read(Doc, at);
        Assert.Equal(new PointForm(Doc.PointOf(At(160, 0)).Name, null, "", PointForm.NoRule, 0, 0, null), form);
        Assert.Null(InfoEdits.Point(Doc, at, form));

        Stack.Execute(InfoEdits.Point(Doc, at, form with { Name = "Bajo", Number = 12, Attributes = "z, n", Rule = 3, NotchType = 2, NotchAngle = 10 })!);
        var now = InfoEdits.Read(Doc, On(piece, 160, 0));
        Assert.Equal(new PointForm("Bajo", 12, "NZ", 3, 2, 10, null), now);
        Assert.Equal(5, Doc.PointOf(At(160, 0)).Grade![0].X);

        // Quitarlo todo.
        Stack.Execute(InfoEdits.Point(Doc, On(piece, 160, 0), now with { Number = null, Attributes = "", Rule = PointForm.NoRule, NotchType = 0 })!);
        Assert.Empty(Doc.PieceOf(piece).Notches);
        Assert.Null(Doc.PointOf(At(160, 0)).Grade);
        Assert.Equal(PointInfo.None, Doc.InfoOfPoint(At(160, 0)));
        Stack.Undo();
        Assert.Equal(now, InfoEdits.Read(Doc, On(piece, 160, 0)));
        Stack.Undo();
        Assert.Equal(form, InfoEdits.Read(Doc, On(piece, 160, 0)));
    }

    [Fact]
    public void Escalado_propio_esquina_y_piquete_suelto()
    {
        var (piece, lines) = Box();
        Stack.Execute(LineEdits.InsertPoint(Doc, lines[0], 50));
        Stack.Execute(new SetGradeCommand(At(50, 0), Enumerable.Repeat(new Vec2(1, 0), Doc.Sizes.StepCount).ToArray()));
        var form = InfoEdits.Read(Doc, On(piece, 50, 0));
        Assert.Equal(PointForm.OwnRule, form.Rule);
        Assert.True(form.Corner);
        Stack.Execute(InfoEdits.Point(Doc, On(piece, 50, 0), form with { Corner = false })!);
        Assert.False(InfoEdits.Read(Doc, On(piece, 50, 0)).Corner);
        Assert.NotNull(Doc.PointOf(At(50, 0)).Grade);
        Assert.Throws<ArgumentException>(() => InfoEdits.Point(Doc, On(piece, 0, 0), InfoEdits.Read(Doc, On(piece, 0, 0)) with { Rule = PointForm.OwnRule }));

        Stack.Execute(new AddNotchCommand(piece, lines[2], 30));
        var notch = Tracking.Points(Doc, piece, PointFilter.Notches).Single();
        var read = InfoEdits.Read(Doc, notch);
        Assert.Equal("", read.Name);
        Assert.Equal(1, read.NotchType);
        Stack.Execute(InfoEdits.Point(Doc, notch, read with { NotchType = 3 })!);
        Assert.Equal(3, Doc.PieceOf(piece).Notches[0].Type);
        Stack.Execute(InfoEdits.Point(Doc, notch, read with { NotchType = 0 })!);
        Assert.Empty(Doc.PieceOf(piece).Notches);
    }

    [Fact]
    public void El_numero_de_punto_no_se_repite_en_la_pieza()
    {
        var (piece, _) = Box();
        Stack.Execute(InfoEdits.Point(Doc, On(piece, 0, 0), InfoEdits.Read(Doc, On(piece, 0, 0)) with { Number = 7 })!);
        Assert.Throws<ArgumentException>(() => InfoEdits.Point(Doc, On(piece, 160, 0), InfoEdits.Read(Doc, On(piece, 160, 0)) with { Number = 7 }));
        Assert.Throws<ArgumentException>(() => InfoEdits.Point(Doc, On(piece, 160, 0), InfoEdits.Read(Doc, On(piece, 160, 0)) with { Number = 0 }));
        Assert.Throws<ArgumentException>(() => InfoEdits.Point(Doc, On(piece, 160, 0), InfoEdits.Read(Doc, On(piece, 160, 0)) with { Attributes = "C" }));
    }

    [Fact]
    public void Copiar_numeros_de_punto()
    {
        var (piece, _) = Box();
        var rect = Construct.Rectangle(new Vec2(300, 0), 120, 90);
        Stack.Execute(rect);
        var other = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(other);
        foreach (var (x, n) in new[] { (0.0, 1), (160.0, 2) })
            Stack.Execute(InfoEdits.Point(Doc, On(piece, x, 0), InfoEdits.Read(Doc, On(piece, x, 0)) with { Number = n })!);
        Stack.Execute(InfoEdits.CopyNumber(Doc, At(0, 0), At(420, 90)));
        Assert.Equal(1, Doc.InfoOfPoint(At(420, 90)).Number);
        // Al copiarlos todos, el 1 pasa a la esquina que le toca.
        Stack.Execute(InfoEdits.CopyNumbers(Doc, piece, At(0, 0), other.CreatedId, At(300, 0)));
        Assert.Equal(1, Doc.InfoOfPoint(At(300, 0)).Number);
        Assert.Equal(2, Doc.InfoOfPoint(At(420, 0)).Number);
        Assert.Null(Doc.InfoOfPoint(At(420, 90)).Number);
        // Copiar uno que ya está en la otra pieza lo cambia de sitio.
        Stack.Execute(InfoEdits.CopyNumber(Doc, At(0, 0), At(300, 90)));
        Assert.Null(Doc.InfoOfPoint(At(300, 0)).Number);
        Assert.Throws<ArgumentException>(() => InfoEdits.CopyNumber(Doc, At(0, 100), At(300, 0)));
    }

    [Fact]
    public void Leer_y_cambiar_una_linea()
    {
        var (piece, lines) = Box();
        var inner = Inner(piece, new(20, 50), new(80, 50));
        var form = InfoEdits.ReadLine(Doc, inner);
        Assert.Equal(new LineForm("", "I", null, false), form);
        Stack.Execute(InfoEdits.Line(Doc, inner, form with { Name = "Pliegue", Label = "s", Fold = true })!);
        Assert.Equal(new LineForm("Pliegue", "S", null, true), InfoEdits.ReadLine(Doc, inner));
        Stack.Undo();
        Assert.Equal(form, InfoEdits.ReadLine(Doc, inner));
        Assert.Throws<ArgumentException>(() => InfoEdits.Line(Doc, inner, form with { Label = "SS" }));

        var edge = InfoEdits.ReadLine(Doc, lines[0]);
        Assert.Equal(new LineForm("", null, 10, null), edge);
        Stack.Execute(InfoEdits.Line(Doc, lines[0], edge with { Name = "BAJO", SeamMm = 30 })!);
        Assert.Equal(new LineForm("BAJO", null, 30, null), InfoEdits.ReadLine(Doc, lines[0]));
        Assert.Null(InfoEdits.Line(Doc, lines[0], InfoEdits.ReadLine(Doc, lines[0])));
        Assert.Equal(10, Doc.PieceOf(piece).SeamMm[1]);
    }

    [Fact]
    public void Leer_y_cambiar_una_pieza()
    {
        var (piece, _) = Box();
        var form = InfoEdits.ReadPiece(Doc, piece);
        Assert.Equal(new PieceForm("Pieza", "", ""), form);
        Stack.Execute(InfoEdits.Piece(Doc, piece, new PieceForm("Delantero", "CUERPO", "Delantero derecho con pinza"))!);
        Assert.Equal(new PieceForm("Delantero", "CUERPO", "Delantero derecho con pinza"), InfoEdits.ReadPiece(Doc, piece));
        Stack.Undo();
        Assert.Equal(form, InfoEdits.ReadPiece(Doc, piece));
        Assert.Throws<ArgumentException>(() => InfoEdits.Piece(Doc, piece, form with { Name = " " }));
        Assert.Throws<ArgumentException>(() => InfoEdits.Piece(Doc, piece, form with { Category = new string('x', PieceInfo.MaxCategory + 1) }));
    }

    [Fact]
    public void Los_datos_se_guardan_y_van_con_la_pieza()
    {
        var (piece, _) = Box();
        var inner = Inner(piece, new(20, 50), new(80, 50));
        Stack.Execute(InfoEdits.Point(Doc, On(piece, 0, 0), InfoEdits.Read(Doc, On(piece, 0, 0)) with { Number = 7, Attributes = "Z" })!);
        Stack.Execute(InfoEdits.Line(Doc, inner, InfoEdits.ReadLine(Doc, inner) with { Label = "H" })!);
        Stack.Execute(InfoEdits.Piece(Doc, piece, new PieceForm("Pieza", "CUERPO", "d"))!);
        var back = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(new PointInfo(7, "Z"), back.InfoOfPoint(At(0, 0)));
        Assert.Equal("H", back.LineOf(inner).Label);
        Assert.Equal(new PieceInfo("CUERPO", "d"), back.InfoOfPiece(piece) with { Touched = null });
        Assert.Equal(new PointInfo(7, "Z"), Doc.ForSize(0).InfoOfPoint(At(0, 0)));

        // Copiar y pegar la pieza se lleva sus datos.
        Stack.Execute(PieceClipboard.Paste(Doc, PieceClipboard.Copy(Doc, [piece]), new Vec2(500, 0)));
        var copy = Doc.Pieces[^1];
        Assert.NotEqual(piece, copy.Id);
        Assert.Equal(new PieceInfo("CUERPO", "d"), Doc.InfoOfPiece(copy.Id) with { Touched = null });
        Assert.Equal(new PointInfo(7, "Z"), Doc.InfoOfPoint(At(500, 0)));
        Assert.Equal("H", Doc.LineOf(copy.Internals[0].LineId).Label);

        // Y al mover una pieza que comparte sus líneas con otra, también.
        Stack.Execute(PieceMoves.Move(Doc, piece, new Vec2(0, 1000)));
        Assert.Equal(new PointInfo(7, "Z"), Doc.InfoOfPoint(At(0, 1000)));
    }

    [Fact]
    public void Datos_que_se_ven_en_el_dibujo()
    {
        var (piece, lines) = Box();
        var inner = Inner(piece, new(20, 50), new(80, 50));
        Stack.Execute(InfoEdits.Point(Doc, On(piece, 0, 0), InfoEdits.Read(Doc, On(piece, 0, 0)) with { Number = 7, Attributes = "Z", NotchType = 2 })!);
        Stack.Execute(InfoEdits.Line(Doc, lines[0], InfoEdits.ReadLine(Doc, lines[0]) with { Name = "BAJO" })!);
        Assert.Empty(InfoLabels.Of(Doc, InfoShow.None));
        Assert.Equal("nº 7", Assert.Single(InfoLabels.Of(Doc, InfoShow.Numbers)).Text);
        Assert.Equal("nº 7 · piq. 2 · Z", Assert.Single(InfoLabels.Of(Doc, InfoShow.Numbers | InfoShow.Notches | InfoShow.Attributes)).Text);
        var name = Assert.Single(InfoLabels.Of(Doc, InfoShow.LineNames));
        Assert.Equal("BAJO", name.Text);
        Near(new Vec2(80, 0), name.At);
        Assert.Equal("I", Assert.Single(InfoLabels.Of(Doc, InfoShow.LineLabels)).Text);
        Assert.Equal(6, Tracking.PointCount(Doc, piece));
        Assert.Equal("nº 7 · piq. 2 · Z", InfoLabels.Describe(Doc, On(piece, 0, 0), InfoShow.Numbers | InfoShow.Rules | InfoShow.Notches | InfoShow.Attributes));
        Assert.NotEqual(0, inner);
    }
}
