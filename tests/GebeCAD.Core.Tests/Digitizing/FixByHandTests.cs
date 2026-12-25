using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>1.1.0: lo que se arregla a mano en «Digitalizar foto», y las puntas de esquina.</summary>
public class FixByHandTests
{
    private static PhotoSession Read(PhotoSample sample)
    {
        var session = new PhotoSession(PhotoTests.Shot(sample), new CameraGuess(1290.0 / 1600, 0.02));
        session.Read();
        Assert.Null(session.Problem);
        return session;
    }

    private static PhotoSession Facing() => Read(PhotoTests.Scene());

    private static PatternDocument Made(PhotoSession session)
    {
        var stack = new UndoStack(new PatternDocument());
        stack.Execute(PhotoPattern.Create(session.Requests()));
        return stack.Document;
    }

    /// <summary>Un rectángulo con esa punta de papel en una esquina, y su raya de costura entera.</summary>
    private static PhotoSample Tipped(params Vec2[] tip)
    {
        Vec2[] cut = [new(0, 0), new(300, 0), .. tip, new(0, 200)];
        Vec2[] sew = [new(10, 10), new(290, 10), new(290, 190), new(10, 190)];
        var piece = PhotoSample.Placed((cut, [.. sew.Select((p, i) => (p, sew[(i + 1) % 4]))]), new Vec2(-60, -100));
        return new PhotoSample { HeightMm = 800, Over = new Vec2(20, 0) }.With(piece.Outline, piece.Pencil).WithSheet(new Vec2(-270, 0), 3);
    }

    [Fact]
    public void Una_esquina_rota_se_rehace_con_las_rayas()
    {
        // Falta un triángulo de 2 cm: el papel hace un lado de casi 3 cm que no es de la pieza.
        var piece = Assert.Single(Read(Tipped(new(300, 178), new(279, 200))).Pieces);
        Assert.Equal(5, piece.Sides.Count);
        var tip = Assert.Single(piece.Sides, s => s.IsTip);
        Assert.InRange(tip.LengthMm, 27, 33);
        Assert.Equal(300 * 200, Math.Abs(Polygon.SignedArea(piece.Preview!.Cut)), 700.0);
        Assert.Equal(4, piece.Preview.Sides.Count(s => s.Points.Count > 0));

        // 1.1.1: ese lado no tiene costura, y buscar qué lado hay bajo el ratón daba un error.
        var side = piece.Sides.ToList().IndexOf(tip);
        Assert.Equal(side, piece.NearestSide(Polyline.AtDistance(tip.Points, tip.LengthMm / 2).Point).Side);
        var bottom = Enumerable.Range(0, 5).MaxBy(i => piece.Preview.Sides[i].LengthMm);
        var sew = piece.Preview.Sides[bottom].Path;
        Assert.Equal((bottom, 0), (piece.NearestSide((sew[0] + sew[^1]) * 0.5).Side, Math.Round(piece.NearestSide((sew[0] + sew[^1]) * 0.5).Distance, 1)));
    }

    [Fact]
    public void Una_punta_en_espejo_sale_con_su_costura_y_su_forma()
    {
        // La punta sale hacia fuera, como en un bajo: 1,1 cm de lado con 1 cm de margen.
        var session = Read(Tipped(new(300, 190), new(304, 200)));
        var piece = Assert.Single(session.Pieces);
        Assert.Empty(piece.Preview!.Refused);
        Assert.Equal(280 * 180, Math.Abs(Polygon.SignedArea(piece.Preview.Sew)), 600.0);
        Assert.Equal(4, Made(session).Pieces.Single().Edges.Count);
    }

    [Fact]
    public void Mover_una_esquina_mueve_los_dos_lados_y_se_puede_deshacer()
    {
        var session = Facing();
        var piece = session.Pieces[0];
        var side = Enumerable.Range(0, piece.Sides.Count).MaxBy(i => piece.Sides[i].LengthMm);
        var (from, before) = (piece.PointsOf(side)[0], piece.Preview);
        session.Do(() => piece.MovePoint(side, 0, from + new Vec2(4, 3)));
        Assert.True(piece.PointsOf(side)[0].NearlyEquals(from + new Vec2(4, 3)));
        var previous = (side + piece.Sides.Count - 1) % piece.Sides.Count;
        Assert.True(piece.PointsOf(previous)[^1].NearlyEquals(from + new Vec2(4, 3)));
        // El margen no cambia: el corte va detrás.
        Assert.Equal(before!.Sides.Count, piece.Preview!.Sides.Count);
        var doc = Made(session);
        Assert.Equal(7, doc.Pieces.Single().Edges.Count);
        // Con otro margen, lo puesto a mano no se olvida.
        session.Do(() => piece.SetMargin(side, 20, false));
        Assert.True(piece.PointsOf(side)[0].NearlyEquals(from + new Vec2(4, 3)));
        session.Undo();
        session.Undo();
        Assert.True(piece.PointsOf(side)[0].NearlyEquals(from));
        Assert.False(session.CanUndo);
        session.Redo();
        Assert.True(piece.PointsOf(side)[0].NearlyEquals(from + new Vec2(4, 3)));
    }

    [Fact]
    public void Los_puntos_de_una_curva_se_mueven_y_se_quitan()
    {
        var front = PhotoSample.Placed(PhotoSample.Front(), new Vec2(-110, -230));
        var session = Read(new PhotoSample { HeightMm = 800, Over = new Vec2(20, 0) }.With(front.Outline, front.Pencil).WithSheet(new Vec2(-275, 0), 3));
        var piece = session.Pieces[0];
        var side = Enumerable.Range(0, piece.Sides.Count).First(i => piece.PointsOf(i).Count > 2);
        var (count, others) = (piece.PointsOf(side).Count, piece.PointsOf((side + 1) % piece.Sides.Count));
        var to = piece.PointsOf(side)[1] + new Vec2(2, 2);
        piece.MovePoint(side, 1, to);
        Assert.True(piece.PointsOf(side)[1].NearlyEquals(to));
        Assert.Equal(others[^1], piece.PointsOf((side + 1) % piece.Sides.Count)[^1]);
        piece.RemovePoint(side, 1);
        Assert.Equal(count - 1, piece.PointsOf(side).Count);
        Assert.Throws<ArgumentException>(() => piece.RemovePoint(side, 0));
        piece.SetStraight(side, true);
        Assert.Equal(2, piece.PointsOf(side).Count);
    }

    [Fact]
    public void Enderezar_un_trozo_malo_quita_las_esquinas_de_en_medio()
    {
        // Un mordisco de 3 cm en un lado largo, sin rayas de lápiz.
        Vec2[] cut = [new(0, 0), new(120, 0), new(126, 22), new(146, 24), new(150, 0), new(300, 0), new(300, 200), new(0, 200)];
        var piece = PhotoSample.Placed((cut, []), new Vec2(-60, -100));
        var session = Read(new PhotoSample { HeightMm = 800, Over = new Vec2(20, 0) }.With(piece.Outline, piece.Pencil).WithSheet(new Vec2(-270, 0), 3));
        var found = Assert.Single(session.Pieces);
        Assert.True(found.Sides.Count >= 8);
        var before = found.Sides.Count;
        // A un lado y a otro del mordisco, un poco apartado. El cero de la foto está en su centro.
        (int, Vec2) Near(Vec2 onCut)
        {
            var real = onCut + new Vec2(-80, -100);
            var side = Enumerable.Range(0, found.Sides.Count).MinBy(i => Polyline.Closest(found.Sides[i].Path, real).Distance);
            return (side, Polyline.Closest(found.Sides[side].Path, real).Point);
        }
        var index = 0;
        session.Do(() => index = found.Bridge(Near(new Vec2(95, 0)), Near(new Vec2(175, 0))));
        Assert.Equal(4, found.Sides.Count);
        Assert.Equal(4, found.Margins.Count);
        Assert.True(found.Sides[index].IsStraight);
        Assert.InRange(found.Sides[index].LengthMm, 297, 303);
        session.Undo();
        Assert.Equal(before, found.Sides.Count);
        Assert.Throws<ArgumentException>(() => found.Bridge(Near(new Vec2(60, 0)), Near(new Vec2(61, 0))));
    }

    [Fact]
    public void Los_piquetes_se_ponen_y_se_quitan_con_un_clic()
    {
        var session = Facing();
        var piece = session.Pieces[0];
        var at = piece.Sides[0].Points[0] + ((piece.Sides[0].Points[^1] - piece.Sides[0].Points[0]) * 0.4);
        Assert.True(piece.ToggleNotch(at + new Vec2(0.5, 0.5), 4));
        Assert.Single(piece.Notches);
        Assert.Single(Made(session).Pieces.Single().Notches);
        Assert.False(piece.ToggleNotch(at, 4));
        Assert.Empty(piece.Notches);
    }
}
