using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>1.1.0: patrones de papel usados, con dobleces, sombras, esquinas arrugadas, celo y piquetes.</summary>
public class WornPaperTests
{
    private static readonly Vec2 Place = new(-20, -230);

    private static readonly (Vec2 Mouth, Vec2 End)[] Cuts = [(new(16, -1), new(16, 6)), (new(130, -1), new(130, 5)), (new(256, 130), new(249.5, 130.3))];

    /// <summary>El delantero inventado, doblado en cuatro y con las esquinas tocadas.</summary>
    internal static PhotoSample Worn(bool cloth, bool cuts = false, bool scars = true)
    {
        var front = PhotoSample.Placed(PhotoSample.Front(), Place);
        return new PhotoSample { TiltX = 4, TiltY = -3, HeightMm = 900, Over = new Vec2(-20, 0), Cloth = cloth }
            .With(new PhotoSample.Paper(front.Outline, front.Pencil)
            {
                Creases = scars ? [(Place + new Vec2(0, 383), Place + new Vec2(262, 383), 0.24, 34), (Place + new Vec2(0, 170), Place + new Vec2(262, 170), 0.2, 26)] : [],
                Dents = scars ? [(Place + new Vec2(250, 0), 0.34, 26), (Place + new Vec2(262, 260), 0.3, 20)] : [],
                Tapes = scars ? [(Place + new Vec2(-5, 40), Place + new Vec2(16, 95))] : [],
                Cuts = cuts ? [.. Cuts.Select(c => (c.Mouth + Place, c.End + Place))] : [],
            })
            .WithSheet(new Vec2(-270, 0), 3);
    }

    private static PhotoSession Read(PhotoSample sample)
    {
        var session = new PhotoSession(PhotoTests.Shot(sample), new CameraGuess(1290.0 / 1600, 0.02));
        session.Read();
        Assert.Null(session.Problem);
        return session;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Los_dobleces_y_las_sombras_no_rompen_el_borde(bool cloth)
    {
        var piece = Assert.Single(Read(Worn(cloth)).Pieces);
        Assert.Equal(6, piece.Sides.Count);
        Assert.Empty(piece.Preview!.Refused);
        var errors = PhotoTests.Errors(PaperFinder.Even(piece.Preview.Cut, 2), PhotoSample.Front().Outline);
        Assert.True(errors[(int)(errors.Length * 0.97)] < 1.3 && errors[^1] < 2, $"{errors[(int)(errors.Length * 0.97)]:0.00} y {errors[^1]:0.00} mm");
        Assert.All(piece.Margins, m => Assert.Equal(10, m));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Los_piquetes_se_ponen_y_el_borde_pasa_recto(bool cloth, bool scars)
    {
        var piece = Assert.Single(Read(Worn(cloth, true, scars)).Pieces);
        Assert.Equal(6, piece.Sides.Count);
        Assert.Equal(Cuts.Length, piece.Notches.Count);
        // Los sitios de verdad, puestos donde ha salido la pieza.
        var fit = RigidFit.Onto([.. piece.Sides.SelectMany(s => s.Path)], PhotoSample.Front().Outline);
        foreach (var (mouth, _) in Cuts) Assert.Contains(piece.Notches, n => fit.Apply(n).DistanceTo(mouth) < 2.5);
        var errors = PhotoTests.Errors([.. piece.Sides.SelectMany(s => s.Path)], PhotoSample.Front().Outline);
        Assert.True(errors[^1] < 2.2, $"{errors[^1]:0.00} mm");
    }

    [Theory]
    [InlineData(4, -3)]
    [InlineData(5, -4.4)]
    [InlineData(0, 0.6)]
    public void Una_rayita_a_lapiz_se_propone_y_la_costura_que_llega_al_borde_no(double tiltX, double tiltY)
    {
        // En las esquinas, la costura de un lado sigue hasta el borde del otro: no es un piquete.
        var front = PhotoSample.Placed(PhotoSample.Front(), Place);
        PhotoSample With(params (Vec2, Vec2)[] more) => new PhotoSample { TiltX = tiltX, TiltY = tiltY, HeightMm = 820, Over = new Vec2(-20, 0) }.With(front.Outline, [.. front.Pencil, .. more]).WithSheet(new Vec2(-270, 0), 3);
        Assert.Empty(Assert.Single(Read(With()).Pieces).Marks);

        var piece = Assert.Single(Read(With((Place + new Vec2(1, 210), Place + new Vec2(6, 210)), (Place + new Vec2(6, 206), Place + new Vec2(6, 214)))).Pieces);
        var fit = RigidFit.Onto([.. piece.Sides.SelectMany(s => s.Path)], PhotoSample.Front().Outline);
        Assert.True(fit.Apply(Assert.Single(piece.Marks)).DistanceTo(new Vec2(0, 210)) < 2);
    }

    [Fact]
    public void La_costura_que_parece_un_corte_en_el_borde_tampoco_es_un_piquete()
    {
        var front = PhotoSample.Placed(PhotoSample.Front(), new Vec2(-110, -230));
        var piece = Assert.Single(Read(new PhotoSample { Width = 2000, Height = 1500, Focal = 1290 * 1.25, TiltX = 4, TiltY = -3.4, HeightMm = 820, Over = new Vec2(20, 0), Glare = (new Vec2(-142, 5), 38, 75) }
            .With(front.Outline, front.Pencil).WithSheet(new Vec2(-275, 0), 3)).Pieces);
        Assert.Empty(piece.Notches);
        Assert.Empty(piece.Marks);
    }

    [Fact]
    public void El_canto_de_la_mesa_y_las_manchas_del_suelo_no_son_piezas()
    {
        var front = PhotoSample.Placed(PhotoSample.Front(), Place);
        PhotoSample Over(bool cloth) => new PhotoSample
        {
            HeightMm = 900, Over = new Vec2(-20, 0), Cloth = cloth, TableEdge = cloth ? (-500, -470) : null,
            Stains = cloth ? [] : [(new Vec2(360, 180), 85), (new Vec2(-420, 260), 100)],
        }.With(front.Outline, front.Pencil).WithSheet(new Vec2(-270, 0), 3);
        Assert.Single(Read(Over(true)).Pieces);
        Assert.Single(Read(Over(false)).Pieces);
    }
}
