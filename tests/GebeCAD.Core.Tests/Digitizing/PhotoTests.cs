using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: encontrar el papel en la foto, enderezarla con el folio y ponerla a su tamaño.</summary>
public class PhotoTests
{
    private const double SampleFocal = 1290.0 / 1600;

    /// <summary>La vista y el folio al lado, con la cámara un poco torcida y un reflejo entre los dos.</summary>
    internal static PhotoSample Scene(double tiltX = 5, double tiltY = -4, double roll = 2, double turn = 0)
    {
        var piece = PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-120, -70), turn);
        return new PhotoSample { TiltX = tiltX, TiltY = tiltY, Roll = roll, HeightMm = 800, Over = new Vec2(20, 0), Glare = (new Vec2(-142, 5), 38, 75) }
            .With(piece.Outline, piece.Pencil).WithSheet(new Vec2(-270, 0), 3);
    }

    internal static PhotoImage Shot(PhotoSample sample) => PhotoImage.FromBgr(sample.Width, sample.Height, sample.Render());

    /// <summary>Distancias del contorno encontrado al de verdad (mm), en el sitio en el que mejor casan.</summary>
    internal static double[] Errors(IReadOnlyList<Vec2> found, IReadOnlyList<Vec2> real)
    {
        var fit = RigidFit.Onto(found, real);
        Vec2[] ring = [.. real, real[0]];
        return [.. found.Select(p => Polyline.Closest(ring, fit.Apply(p)).Distance).Order()];
    }

    [Fact]
    public void Encuentra_el_papel_aunque_haya_rayas_vetas_y_reflejos()
    {
        var found = PaperFinder.Find(Shot(Scene()));
        Assert.Equal(2, found.Count);
        Assert.All(found, f => Assert.True(f.Outline.Count > 200));
    }

    [Fact]
    public void Con_el_folio_sale_a_su_tamano()
    {
        var read = PhotoReader.Read(Shot(Scene()), new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01));
        var piece = Assert.Single(read.Pieces);
        var errors = Errors(piece.Outline, PhotoSample.Facing().Outline);
        Assert.True(errors[errors.Length / 2] < 0.4, $"la mitad de los puntos se separa {errors[errors.Length / 2]:0.00} mm");
        Assert.True(errors[(int)(errors.Length * 0.98)] < 1.3, $"los peores se separan {errors[(int)(errors.Length * 0.98)]:0.00} mm");
        Assert.True(Math.Abs(Math.Abs(Polygon.SignedArea(piece.Outline)) / Math.Abs(Polygon.SignedArea(PhotoSample.Facing().Outline)) - 1) < 0.006);
    }

    [Fact]
    public void No_sale_del_reves()
    {
        var read = PhotoReader.Read(Shot(Scene()), new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01));
        // La Y va hacia arriba y la pieza está como se ve en la foto: el cuello, arriba a la derecha.
        var o = read.Pieces[0].Outline;
        var middle = Polygon.Centroid(o);
        var far = o.MaxBy(p => p.X + p.Y);
        Assert.True(far.X > middle.X + 100 && far.Y > middle.Y + 50, $"{far} {middle}");
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(14, 3, 10)]
    [InlineData(-6, 12, -25)]
    public void Endereza_la_foto_torcida(double tiltX, double tiltY, double roll)
    {
        var read = PhotoReader.Read(Shot(Scene(tiltX, tiltY, roll)), new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01));
        var errors = Errors(read.Pieces.Single().Outline, PhotoSample.Facing().Outline);
        Assert.True(errors[(int)(errors.Length * 0.95)] < 1.3, $"{errors[(int)(errors.Length * 0.95)]:0.00} mm");
    }

    [Fact]
    public void Dos_fotos_de_la_misma_pieza_mejoran_la_medida()
    {
        var one = Scene(6, -3, 0);
        var other = Scene(-5, 7, 4, turn: -38);
        var scale = new PhotoScale.Sheet(PaperSize.A4);
        // Sin saber casi nada de la cámara.
        var guess = new CameraGuess(0.72, 0.15);
        var both = PhotoReader.ReadPair(Shot(one), Shot(other), scale, guess);
        var errors = Errors(both.Pieces.Single().Outline, PhotoSample.Facing().Outline);
        Assert.True(errors[(int)(errors.Length * 0.95)] < 1.2, $"{errors[(int)(errors.Length * 0.95)]:0.00} mm");
    }

    [Fact]
    public void Dos_fotos_de_piezas_distintas_se_dice()
    {
        var front = PhotoSample.Placed(PhotoSample.Front(), new Vec2(-60, -200));
        var other = new PhotoSample { HeightMm = 800, Over = new Vec2(20, 20) }.With(front.Outline, front.Pencil).WithSheet(new Vec2(-250, 0));
        var e = Assert.Throws<ArgumentException>(() => PhotoReader.ReadPair(Shot(Scene()), Shot(other), new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01)));
        Assert.Contains("misma pieza", e.Message);
    }

    [Fact]
    public void Varias_piezas_en_la_foto()
    {
        var a = PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-120, 60));
        Vec2[] cuff = [new(-60, -200), new(200, -200), new(200, -90), new(-60, -90)];
        var scene = new PhotoSample { TiltX = 3, HeightMm = 820, Over = new Vec2(60, 20) }.With(a.Outline, a.Pencil).With(cuff).WithSheet(new Vec2(-270, 0));
        var read = PhotoReader.Read(Shot(scene), new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01));
        Assert.Equal(2, read.Pieces.Count);
        // El puño es un rectángulo, pero no se confunde con el folio.
        Assert.Contains(read.Pieces, p => Math.Abs(Math.Abs(Polygon.SignedArea(p.Outline)) - 260 * 110) < 400);
    }

    [Fact]
    public void Sin_folio_se_dice_que_falta()
    {
        var piece = PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-200, -70));
        var scene = new PhotoSample { HeightMm = 800, Over = new Vec2(60, 20) }.With(piece.Outline, piece.Pencil);
        var e = Assert.Throws<ArgumentException>(() => PhotoReader.Read(Shot(scene), new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01)));
        Assert.Contains("folio", e.Message);
    }

    [Fact]
    public void Con_las_esquinas_del_folio_puestas_a_mano()
    {
        var shot = Shot(Scene());
        var auto = PhotoReader.Read(shot, new PhotoScale.Sheet(PaperSize.A4), new CameraGuess(SampleFocal, 0.01));
        var corners = auto.SheetCorners!.Select(c => c + new Vec2(0.3, -0.2)).ToArray();
        var hand = PhotoReader.Read(shot, new PhotoScale.Sheet(PaperSize.A4, corners), new CameraGuess(SampleFocal, 0.01));
        Assert.Equal(auto.Pieces.Count, hand.Pieces.Count);
        Assert.Equal(1, Polygon.Perimeter(hand.Pieces[0].Outline) / Polygon.Perimeter(auto.Pieces[0].Outline), 0.01);
    }

    [Fact]
    public void Sin_folio_vale_una_medida_conocida()
    {
        // Foto hecha recta desde arriba: basta con decir cuánto hay entre dos puntos.
        var piece = PhotoSample.Placed(PhotoSample.Facing(), new Vec2(-200, -70));
        var scene = new PhotoSample { HeightMm = 800, Over = new Vec2(60, 20) }.With(piece.Outline, piece.Pencil);
        Vec2 Pixel(Vec2 world) => new((world.X - 60) / 800 * 1290 + 800 - 0.5, -(world.Y - 20) / 800 * 1290 + 600 - 0.5);
        var read = PhotoReader.Read(Shot(scene), new PhotoScale.Known(Pixel(piece.Outline[0]), Pixel(piece.Outline[6]), 140), new CameraGuess(SampleFocal, 0.01));
        var errors = Errors(read.Pieces.Single().Outline, PhotoSample.Facing().Outline);
        Assert.True(errors[(int)(errors.Length * 0.95)] < 0.8, $"{errors[(int)(errors.Length * 0.95)]:0.00} mm");
    }

    [Fact]
    public void Un_escaneo_sale_a_su_resolucion()
    {
        var read = PhotoReader.Read(Shot(Scene(0, 0, 0)), new PhotoScale.Scan(200), new CameraGuess(SampleFocal, 0.01));
        // 1600 píxeles a 200 puntos por pulgada son 20,3 cm.
        Assert.Equal(203.2, read.Plane.ToMm(new Vec2(1600, 0)).X - read.Plane.ToMm(new Vec2(0, 0)).X, 0.01);
    }

    [Fact]
    public void Una_foto_sin_papel_o_muy_pequena_se_dice()
    {
        Assert.Contains("pequeña", Assert.Throws<ArgumentException>(() => PhotoReader.Read(PhotoImage.FromBgr(200, 100, new byte[200 * 100 * 3]), new PhotoScale.Sheet(PaperSize.A4), CameraGuess.Phone)).Message);
        var empty = new PhotoSample { Width = 1000, Height = 750, Focal = 800 };
        Assert.ThrowsAny<ArgumentException>(() => PhotoReader.Read(Shot(empty), new PhotoScale.Sheet(PaperSize.A4), CameraGuess.Phone));
    }
}
