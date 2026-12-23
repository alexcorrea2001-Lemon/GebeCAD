using GebeCAD.Core.Commands;
using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: lo que hace la ventana «Digitalizar foto», sin la ventana.</summary>
public class PhotoSessionTests
{
    private static PhotoSession Read(PhotoSample sample)
    {
        var session = new PhotoSession(PhotoTests.Shot(sample), new CameraGuess(1290.0 / 1600, 0.02));
        session.Read();
        return session;
    }

    [Fact]
    public void Lee_la_foto_y_deja_la_pieza_lista()
    {
        var s = Read(PhotoTests.Scene());
        Assert.Null(s.Problem);
        var piece = Assert.Single(s.Pieces);
        Assert.Equal(7, piece.Sides.Count);
        Assert.True(piece.MarginSeen);
        Assert.Equal(25, piece.Margins[piece.Sides.ToList().FindIndex(x => Math.Abs(x.LengthMm - 140) < 3)]);
        Assert.Equal(6, piece.Margins.Count(m => m == 10));
        var stack = new UndoStack(new PatternDocument());
        stack.Execute(PhotoPattern.Create(s.Requests()));
        Assert.Equal(7, stack.Document.Pieces.Single().Edges.Count);
    }

    [Fact]
    public void Ajustar_a_una_medida_real_cambia_toda_la_foto()
    {
        var s = Read(PhotoTests.Scene());
        var piece = s.Pieces[0];
        var side = piece.Sides.ToList().FindIndex(x => Math.Abs(x.LengthMm - 460) < 4);
        var (before, other) = (piece.Sides[side].LengthMm, piece.Sides[(side + 1) % 7].LengthMm);
        var corner = s.Plane.ToPixel(piece.Sides[side].Points[0]);
        s.Adjust(piece, side, before * 1.02);
        Assert.Equal(before * 1.02, piece.Sides[side].LengthMm, 6);
        Assert.Equal(other * 1.02, piece.Sides[(side + 1) % 7].LengthMm, 6);
        // El margen no crece, y la foto sigue debajo de la pieza.
        Assert.Contains(10.0, piece.Margins);
        Assert.True(s.Plane.ToPixel(piece.Sides[side].Points[0]).DistanceTo(corner) < 1e-6);
        Assert.Throws<ArgumentException>(() => s.Adjust(piece, side, before * 2));
    }

    [Fact]
    public void Sin_folio_dice_lo_que_pasa_y_ensena_la_foto()
    {
        var piece = PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-200, -70));
        var s = Read(new PhotoSample { HeightMm = 800, Over = new Vec2(60, 20) }.With(piece.Outline, piece.Pencil));
        Assert.Contains("folio", s.Problem);
        Assert.Empty(s.Pieces);
        Assert.True(s.Plane.ToMm(new Vec2(1600, 0)).X > 0);
        Assert.False(s.HasScale);
    }

    [Fact]
    public void La_segunda_foto_si_no_vale_no_estropea_la_primera()
    {
        var front = PhotoSample.Placed(PhotoSample.Front(), new Vec2(-110, -230));
        var s = new PhotoSession(PhotoTests.Shot(PhotoTests.Scene()), new CameraGuess(1290.0 / 1600, 0.02))
        {
            Second = PhotoTests.Shot(new PhotoSample { HeightMm = 800, Over = new Vec2(20, 0) }.With(front.Outline).WithSheet(new Vec2(-275, 0))),
        };
        s.Read();
        Assert.Contains("misma pieza", s.Problem);
        Assert.Single(s.Pieces);
        Assert.False(s.UsesBoth);
        s.Second = PhotoTests.Shot(PhotoTests.Scene(-5, 7, 4, turn: -38));
        s.Read();
        Assert.Null(s.Problem);
        Assert.True(s.UsesBoth);
    }

    [Fact]
    public void Se_cambian_los_lados_con_su_margen_y_su_doblez()
    {
        var s = Read(PhotoTests.Scene());
        var piece = s.Pieces[0];
        piece.SetMargin(2, 15, false);
        piece.FoldSide = 4;
        piece.Join(0);
        Assert.Equal(6, piece.Sides.Count);
        Assert.Equal(6, piece.Margins.Count);
        Assert.Equal(15, piece.Margins[1]);
        Assert.Equal(3, piece.FoldSide);
        piece.Split(0, piece.Sides[0].Points[0] + ((piece.Sides[0].Points[^1] - piece.Sides[0].Points[0]) * 0.5));
        Assert.Equal(7, piece.Margins.Count);
        Assert.Equal(4, piece.FoldSide);
        // El doblez tiene que ser recto: si el lado se junta con otro, deja de serlo.
        piece.Join(4);
        Assert.Null(piece.FoldSide);
        piece.SetMargin(0, 20, true);
        Assert.All(piece.Margins, m => Assert.Equal(20, m));
        Assert.Throws<ArgumentException>(() => piece.SetMargin(0, -5, true));
    }

    [Fact]
    public void Ensena_por_donde_ira_la_costura()
    {
        var piece = Read(PhotoTests.Scene()).Pieces[0];
        var stack = new UndoStack(new PatternDocument());
        stack.Execute(PhotoPattern.Create([new PhotoPieceRequest("A", piece.Sides, piece.Margins)]));
        var made = stack.Document.Pieces.Single();
        Assert.Equal(Math.Abs(Polygon.SignedArea(stack.Document.PieceSewLine(made))), Math.Abs(Polygon.SignedArea(piece.SewingLine())), 5.0);
    }

    [Fact]
    public void La_foto_enderezada_ensena_cada_sitio_donde_toca()
    {
        // Un cuadro blanco en una foto negra.
        var data = new byte[400 * 300 * 3];
        for (var y = 100; y < 150; y++) for (var x = 200; x < 260; x++) for (var c = 0; c < 3; c++) data[(((y * 400) + x) * 3) + c] = 255;
        var plane = PhotoPlane.Scaled(0.5, new Vec2(0, 0));
        var warp = PhotoWarp.Straight(data, 400, 300, plane, new Vec2(90, -90), new Vec2(140, -40), 2);
        Assert.Equal((100, 100), (warp.Width, warp.Height));
        byte At(double mmX, double mmY) => warp.Bgra[((int)((-40 - mmY) * 2) * 100 * 4) + ((int)((mmX - 90) * 2) * 4)];
        Assert.Equal(255, At(115, -60));
        Assert.Equal(0, At(95, -60));
        Assert.Equal(0, At(115, -85));
        // Fuera de la foto no hay nada.
        Assert.Equal(0, PhotoWarp.Straight(data, 400, 300, plane, new Vec2(-50, 10), new Vec2(-40, 20), 2).Bgra[3]);
    }
}
