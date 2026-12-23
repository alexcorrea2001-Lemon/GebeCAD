using GebeCAD.Core.Digitizing;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>0.50: con dos fotos, la que se enseña se corrige con la otra, para que el patrón caiga encima de la raya.</summary>
public class PhotoDriftTests
{
    private static Vec2[] Ring() => [.. Enumerable.Range(0, 80).Select(i => new Vec2(150 * Math.Cos(i * Math.PI / 40), 150 * Math.Sin(i * Math.PI / 40)))];

    [Fact]
    public void Corrige_junto_a_lo_medido_sin_saltos_y_lejos_no_toca_nada()
    {
        var drift = PhotoDrift.From([.. Ring().Select(p => (p, new Vec2(p.X > 0 ? 1 : 0.4, -0.5)))])!;
        Assert.True(drift.At(new Vec2(150, 0)).DistanceTo(new Vec2(1, -0.5)) < 0.1);
        Assert.True(drift.At(new Vec2(-150, 0)).DistanceTo(new Vec2(0.4, -0.5)) < 0.1);
        // Por dentro, entre lo de un lado y lo del otro.
        Assert.InRange(drift.At(Vec2.Zero).X, 0.3, 1);
        Assert.Equal(Vec2.Zero, drift.At(new Vec2(900, 0)));
        for (var x = -260.0; x < 260; x += 2)
            Assert.True(drift.At(new Vec2(x, 20)).DistanceTo(drift.At(new Vec2(x + 2, 20))) < 0.12);
        Assert.Null(PhotoDrift.From([]));
    }

    [Fact]
    public void La_foto_enderezada_sale_corregida()
    {
        // Una raya negra en x = 100,5 px (= 0,5 mm a la derecha de donde está de verdad).
        const int side = 201;
        var bgr = new byte[side * side * 3];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
                for (var c = 0; c < 3; c++) bgr[(((y * side) + x) * 3) + c] = (byte)(x is 110 or 111 ? 0 : 255);
        var plane = PhotoPlane.Scaled(1, new Vec2(100, 100));
        double Center(StraightPhoto photo)
        {
            double sum = 0, total = 0;
            for (var x = 0; x < photo.Width; x++) (sum, total) = (sum + (x * (255.0 - photo.Bgra[((40 * photo.Width) + x) * 4])), total + 255.0 - photo.Bgra[((40 * photo.Width) + x) * 4]);
            return photo.Min.X + (((sum / total) + 0.5) * (photo.Max.X - photo.Min.X) / photo.Width);
        }
        var (lo, hi) = (new Vec2(-40, -40), new Vec2(40, 40));
        Assert.Equal(10.5, Center(PhotoWarp.Straight(bgr, side, side, plane, lo, hi, 2)), 0.1);
        var drift = PhotoDrift.From([.. Enumerable.Range(-8, 17).Select(k => (new Vec2(8.5, k * 5), new Vec2(2, 0)))]);
        Assert.Equal(8.5, Center(PhotoWarp.Straight(bgr, side, side, plane, lo, hi, 2, drift)), 0.15);
    }
}
