using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Tamaño de un papel que se pone al lado de las piezas.</summary>
public readonly record struct PaperSize(string Name, double ShortMm, double LongMm)
{
    public static readonly PaperSize A4 = new("A4", 210, 297);
    public static readonly PaperSize A3 = new("A3", 297, 420);
    public static readonly PaperSize Letter = new("Carta", 215.9, 279.4);

    public static IReadOnlyList<PaperSize> All { get; } = [A4, A3, Letter];
}

/// <summary>
/// Lo que se sabe de la cámara: su distancia focal como parte del lado largo de la foto, y cuánto puede fallar (0,02 = 2 %). Cambia
/// de un móvil a otro, pero con el folio delante influye poco.
/// </summary>
public readonly record struct CameraGuess(double Ratio, double Spread)
{
    /// <summary>Un móvil cualquiera.</summary>
    public static readonly CameraGuess Phone = new(0.76, 0.08);

    /// <summary>De la «focal equivalente en 35 mm» que el móvil apunta en la foto (mide la diagonal: 43,3 mm).</summary>
    public static CameraGuess? FromEquivalent(double millimetres, int width, int height)
    {
        if (!(millimetres is >= 10 and <= 400) || width <= 0 || height <= 0) return null;
        var diagonal = Math.Sqrt(((double)width * width) + ((double)height * height));
        return new CameraGuess(millimetres / 43.27 * diagonal / Math.Max(width, height), 0.035);
    }

    public bool IsValid => double.IsFinite(Ratio) && Ratio is > 0.2 and < 20 && Spread is > 0 and < 1;
}

/// <summary>Paso de la foto al patrón: de píxeles de la foto original (Y hacia abajo) a mm del suelo (Y hacia arriba), y al revés.</summary>
public sealed class PhotoPlane
{
    private readonly double[] toMm;
    private readonly double[] toPixel;

    internal PhotoPlane(double[] toMm)
    {
        this.toMm = toMm;
        toPixel = Inverse(toMm);
    }

    public Vec2 ToMm(Vec2 pixel) => Apply(toMm, pixel);

    public Vec2 ToPixel(Vec2 mm) => Apply(toPixel, mm);

    /// <summary>¿Se ve ese sitio desde la cámara? (Con la foto muy tumbada, parte del plano queda detrás.)</summary>
    public bool Sees(Vec2 mm) => ((toPixel[6] * mm.X) + (toPixel[7] * mm.Y) + toPixel[8]) * Math.Sign(toPixel[8]) > 1e-9;

    /// <summary>La misma foto con otro cambio después: girar, mover o ajustar el tamaño.</summary>
    public PhotoPlane Then(Affine2 next) => new(Multiply([next.A, next.B, next.T.X, next.C, next.D, next.T.Y, 0, 0, 1], toMm));

    /// <summary>Foto recta: todos sus píxeles miden lo mismo, y <paramref name="origin"/> es el (0, 0).</summary>
    public static PhotoPlane Scaled(double mmPerPixel, Vec2 origin) =>
        new([mmPerPixel, 0, -mmPerPixel * origin.X, 0, -mmPerPixel, mmPerPixel * origin.Y, 0, 0, 1]);

    internal static Vec2 Apply(double[] m, Vec2 p)
    {
        var w = (m[6] * p.X) + (m[7] * p.Y) + m[8];
        return new Vec2(((m[0] * p.X) + (m[1] * p.Y) + m[2]) / w, ((m[3] * p.X) + (m[4] * p.Y) + m[5]) / w);
    }

    internal static double[] Multiply(double[] a, double[] b)
    {
        var m = new double[9];
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++) m[(i * 3) + j] = (a[i * 3] * b[j]) + (a[(i * 3) + 1] * b[3 + j]) + (a[(i * 3) + 2] * b[6 + j]);
        return m;
    }

    internal static double[] Inverse(double[] m)
    {
        double[] adjoint =
        [
            (m[4] * m[8]) - (m[5] * m[7]), (m[2] * m[7]) - (m[1] * m[8]), (m[1] * m[5]) - (m[2] * m[4]),
            (m[5] * m[6]) - (m[3] * m[8]), (m[0] * m[8]) - (m[2] * m[6]), (m[2] * m[3]) - (m[0] * m[5]),
            (m[3] * m[7]) - (m[4] * m[6]), (m[1] * m[6]) - (m[0] * m[7]), (m[0] * m[4]) - (m[1] * m[3]),
        ];
        var det = (m[0] * adjoint[0]) + (m[1] * adjoint[3]) + (m[2] * adjoint[6]);
        if (Math.Abs(det) < 1e-300) throw new ArgumentException("No se puede enderezar la foto con esas esquinas.");
        return [.. adjoint.Select(v => v / det)];
    }
}
