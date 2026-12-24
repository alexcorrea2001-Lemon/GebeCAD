using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.IO;
using GebeCAD.Core.Model;
using GebeCAD.Core.Tests.Construction;
using GebeCAD.Core.Verification;

namespace GebeCAD.Core.Tests.Grading;

/// <summary>0.54: más de una línea de hilo por pieza, y mover el punto de una sola talla.</summary>
public class GradeLinesTests : LinesFixture
{
    private int Base => Doc.Sizes.BaseIndex;

    private (int Piece, int Point, int Line) WithLine(Vec2 to)
    {
        var (piece, lines) = Box();
        var point = Doc.LineOf(lines[1]).EndPointId; // (160, 100)
        Stack.Execute(new SetGradeCommand(point, [.. Enumerable.Repeat(new Vec2(10, 2), Doc.Sizes.StepCount)]));
        Stack.Execute(GradeLines.Add(Doc, piece, new Vec2(50, 50), new Vec2(50, 50) + to));
        return (piece, point, Assert.Single(Doc.GradeLinesOf(Doc.PieceOf(piece))).Id);
    }

    [Fact]
    public void Un_punto_escala_con_otra_linea_de_hilo_con_los_mismos_numeros()
    {
        var (_, point, line) = WithLine(new Vec2(0, 40));
        Stack.Execute(GradeLines.Use(Doc, [point], line));
        // Lo que crecía a lo largo va ahora hacia arriba.
        Near(new Vec2(-2, 10), Doc.PointOf(point).Grade![0]);
        Near(new Vec2(10, 2), Doc.GradeNumbersOf(point)![0]);
        Near(new Vec2(158, 110), Doc.GradedPosition(Doc.PointOf(point), Base + 1));
        Stack.Execute(GradeLines.Use(Doc, [point], null));
        Near(new Vec2(10, 2), Doc.PointOf(point).Grade![0]);
    }

    [Fact]
    public void Al_girar_la_linea_el_punto_crece_hacia_donde_va_y_al_girar_la_pieza_no_cambian_los_numeros()
    {
        var (piece, point, line) = WithLine(new Vec2(40, 0));
        Stack.Execute(GradeLines.Use(Doc, [point], line));
        Stack.Execute(LineEdits.Rotate(Doc, line, true, 90));
        Near(new Vec2(-2, 10), Doc.PointOf(point).Grade![0]);
        Near(new Vec2(10, 2), Doc.GradeNumbersOf(point)![0]);
        Stack.Undo();
        Near(new Vec2(10, 2), Doc.PointOf(point).Grade![0]);
        Stack.Execute(PieceMoves.Rotate(Doc, piece, 30, new Vec2(0, 0)));
        Near(new Vec2(10, 2), Doc.GradeNumbersOf(point)![0]);
        // Al borrar la línea, sigue creciendo igual.
        var grown = Doc.PointOf(point).Grade![0];
        Stack.Execute(new DeleteLineCommand(line));
        Near(grown, Doc.PointOf(point).Grade![0]);
        Near(grown, Doc.GradeNumbersOf(point)![0]);
    }

    [Fact]
    public void Las_reglas_con_numero_se_ponen_con_su_hilo()
    {
        var (_, point, line) = WithLine(new Vec2(0, 40));
        Stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", [.. Enumerable.Repeat(new Vec2(5, 0), Doc.Sizes.StepCount)])));
        Stack.Execute(GradeLines.Use(Doc, [point], line));
        Stack.Execute(GradeRules.Assign(Doc, [point], 3));
        Near(new Vec2(0, 5), Doc.PointOf(point).Grade![0]);
        Assert.Empty(Doc.AlteredSizes(point));
        // Cambiar la regla lo mueve por su línea.
        Stack.Execute(new SaveGradeRuleCommand(new GradeRule(3, "Costado", [.. Enumerable.Repeat(new Vec2(7, 0), Doc.Sizes.StepCount)])));
        Near(new Vec2(0, 7), Doc.PointOf(point).Grade![0]);
    }

    [Fact]
    public void Se_guarda_y_al_copiar_la_pieza_la_copia_usa_su_propia_linea()
    {
        var (piece, point, line) = WithLine(new Vec2(0, 40));
        Stack.Execute(GradeLines.Use(Doc, [point], line));
        var read = GbcSerializer.Deserialize(GbcSerializer.Serialize(Doc));
        Assert.Equal(line, read.GradeLineOf(point)!.Id);
        Stack.Execute(PieceClipboard.Paste(Doc, PieceClipboard.Copy(Doc, [piece]), new Vec2(300, 0)));
        var copy = Doc.Points.Single(p => p.Position.NearlyEquals(new Vec2(460, 100), 0.01)).Id;
        Assert.Equal(line, Doc.GradeLineOf(point)!.Id);
        Assert.Equal(Assert.Single(Doc.GradeLinesOf(Doc.Pieces[^1])).Id, Doc.GradeLineOf(copy)!.Id);
    }

    [Fact]
    public void Al_unir_con_el_hilo_que_traia_queda_como_hilo_de_mas()
    {
        var (a, la) = Box();
        var rect = Construct.Rectangle(new Vec2(400, 300), 100, 90);
        Stack.Execute(rect);
        var b = new CreatePieceCommand(rect.CreatedLineIds, "Otra", 10);
        Stack.Execute(b);
        var corner = Doc.LineOf(la[3]).StartPointId;
        Stack.Execute(new SetGradeCommand(corner, [.. Enumerable.Repeat(new Vec2(3, 10), Doc.Sizes.StepCount)]));
        // Su lado derecho contra el de abajo de la otra: la caja gira 90°.
        Stack.Execute(PieceMaking.Join(Doc, a, la[1], b.CreatedId, rect.CreatedLineIds[0], false, false, new PieceNaming(null, false), new JoinOptions(JoinGrading.Turned)));
        Assert.Single(Doc.GradeLinesOf(Assert.Single(Doc.Pieces)));
        Near(new Vec2(3, 10), Doc.GradeNumbersOf(corner)![0]);
        Assert.False(Doc.PointOf(corner).Grade![0].NearlyEquals(new Vec2(3, 10), 0.01));
    }

    [Fact]
    public void Mover_el_punto_de_una_sola_talla()
    {
        var (_, lines) = Box();
        var point = Doc.LineOf(lines[1]).EndPointId;
        Vec2 In(int k) => Doc.GradedPosition(Doc.PointOf(point), k);
        Stack.Execute(new SetGradeCommand(point, [.. Enumerable.Repeat(new Vec2(10, 0), Doc.Sizes.StepCount)]));
        Stack.Execute(GradeLines.MoveSize(Doc, point, Base + 1, new Vec2(172, 103), beyond: false));
        Near(new Vec2(172, 103), In(Base + 1));
        Near(new Vec2(180, 100), In(Base + 2));
        Near(new Vec2(150, 100), In(Base - 1));
        Stack.Undo();
        Stack.Execute(GradeLines.MoveSize(Doc, point, Base - 1, new Vec2(145, 100), beyond: true));
        Near(new Vec2(145, 100), In(Base - 1));
        Near(new Vec2(135, 100), In(Base - 2));
        Near(new Vec2(170, 100), In(Base + 1));
        Assert.Throws<ArgumentException>(() => GradeLines.MoveSize(Doc, point, Base, new Vec2(1, 1), false));
        // Con un punto que no escalaba, también.
        var other = Doc.LineOf(lines[0]).StartPointId;
        Stack.Execute(GradeLines.MoveSize(Doc, other, Base + 1, new Vec2(-4, 0), false));
        Near(new Vec2(-4, 0), Doc.GradedPosition(Doc.PointOf(other), Base + 1));
        Near(new Vec2(0, 0), Doc.GradedPosition(Doc.PointOf(other), Base + 2));
    }
}
