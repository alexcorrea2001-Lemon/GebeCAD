using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: antes de crear la pieza se ve justo lo que se va a crear, encima de la foto.</summary>
public class PhotoPreviewTests
{
    private static PhotoSession Session()
    {
        var placed = PhotoSample.Placed(PhotoSample.Front(), new Vec2(-110, -230));
        var sample = new PhotoSample { Width = 2200, Height = 1650, Focal = 1290 * 1.375, HeightMm = 800, Over = new Vec2(20, 0) }.With(placed.Outline, placed.Pencil).WithSheet(new Vec2(-275, 0), 3);
        var session = new PhotoSession(PhotoTests.Shot(sample), new CameraGuess(1290.0 / 1600, 0.01));
        session.Read();
        return session;
    }

    [Fact]
    public void Lo_que_se_ve_es_lo_que_se_crea()
    {
        var session = Session();
        var piece = session.Pieces[0];
        var preview = piece.Preview!;
        Assert.Equal(piece.Sides.Count, preview.Sides.Count);

        var stack = new UndoStack(new PatternDocument());
        stack.Execute(PhotoPattern.Create(session.Requests()));
        var doc = stack.Document;
        Assert.Equal(doc.Points.Count, preview.PointCount);
        var made = doc.Pieces.Single();
        Assert.Equal(Math.Abs(Polygon.SignedArea(doc.PieceCutLine(made))), Math.Abs(Polygon.SignedArea(preview.Cut)), 1.0);
        Assert.Equal(made.Edges.Select(e => doc.LineLength(doc.LineOf(e.LineId))).Order().Select(l => Math.Round(l, 3)), preview.Sides.Select(s => s.LengthMm).Order().Select(l => Math.Round(l, 3)));
        // Está donde la pieza en la foto, sin mover.
        for (var i = 0; i < piece.Sides.Count; i++)
        {
            Assert.True(preview.Sides[i].Path[0].DistanceTo(piece.Sides[i].Points[0]) < 45);
            Assert.True(preview.Sides[i].Points.All(p => Polyline.Closest(preview.Sides[i].Path, p).Distance < 0.01));
        }
    }

    [Fact]
    public void Se_rehace_al_cambiar_algo_y_dice_cuando_no_cabe()
    {
        var piece = Session().Pieces[0];
        var before = piece.Preview!;
        Assert.Same(before, piece.Preview);
        piece.SetMargin(0, 25, true);
        Assert.True(Math.Abs(Polygon.SignedArea(piece.Preview!.Sew)) < Math.Abs(Polygon.SignedArea(before.Sew)) - 1000);
        var side = Enumerable.Range(0, piece.Sides.Count).First(i => !piece.Sides[i].IsStraight);
        piece.SetStraight(side, true);
        Assert.Equal(2, piece.Preview!.Sides[side].Points.Count);
        // El lado del doblez va sin margen, y se ve solo la mitad.
        var fold = Enumerable.Range(0, piece.Sides.Count).First(i => i != side && piece.Sides[i].IsStraight);
        piece.FoldSide = fold;
        Assert.True(Polyline.Closest(piece.Sides[fold].Points, piece.Preview!.Sides[fold].Path[0]).Distance < 1);
        Assert.Empty(piece.Preview!.Refused);
        piece.SetMargin(0, 90, true);
        // 1.1.0: la pieza no se bloquea; dice qué lados se quedan sin margen.
        Assert.NotEmpty(piece.Preview!.Refused);
    }

    [Fact]
    public void Los_lados_sin_margen_se_dicen_juntos()
    {
        // 1.1.0: un aviso por margen, no uno por lado.
        string[] margins = ["1,50", "15,00", "15,00", "1,50", "15,00", "2,00"];
        Assert.Equal(
            [
                ("0", "En el lado 1 no caben 1,50 cm de margen: se queda sin él. Míralo antes de crear la pieza."),
                ("1 2 4", "En los lados 2, 3 y 5 no caben 15,00 cm de margen: se quedan sin él. Míralos antes de crear la pieza."),
            ],
            PhotoPreview.Refusals([4, 1, 0, 2], i => margins[i] + " cm").Select(r => (string.Join(" ", r.Sides), r.Says)));
        Assert.Empty(PhotoPreview.Refusals([], _ => ""));
    }
}
