using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Foto lista para buscar el papel (0.50): sus grises y, desde la 1.1.0, también sus colores. Las muy grandes se reducen: con eso sobra para medir y va deprisa.
/// <c>Factor</c>: cuántos de estos píxeles hacen uno de la foto original (1 o menos).
/// </summary>
public sealed class PhotoImage
{
    /// <summary>Lado largo con el que se trabaja.</summary>
    public const int WorkingSide = 2200;

    /// <summary>Por debajo de esto no hay detalle para sacar un patrón.</summary>
    public const int SmallestSide = 500;

    private PhotoImage(int width, int height, byte[] gray, (byte[] Blue, byte[] Green, byte[] Red) color, int originalWidth, int originalHeight)
    {
        (Width, Height, Gray, Color) = (width, height, gray, color);
        (OriginalWidth, OriginalHeight) = (originalWidth, originalHeight);
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Gray { get; }

    /// <summary>Cada color por separado, del mismo tamaño que <see cref="Gray"/>.</summary>
    internal (byte[] Blue, byte[] Green, byte[] Red) Color { get; }

    public int OriginalWidth { get; }
    public int OriginalHeight { get; }

    /// <summary>Los papeles ya encontrados en ella.</summary>
    internal IReadOnlyList<PaperOutline>? Papers { get; set; }

    public double Factor => (double)Width / OriginalWidth;

    /// <summary>De un píxel de la foto original a uno de esta (el centro del primero es el 0,0).</summary>
    public Vec2 FromOriginal(Vec2 p) => new((p.X + 0.5) * Factor - 0.5, (p.Y + 0.5) * Factor - 0.5);

    public Vec2 ToOriginal(Vec2 p) => new((p.X + 0.5) / Factor - 0.5, (p.Y + 0.5) / Factor - 0.5);

    /// <summary>Foto en color, tres bytes por píxel (azul, verde, rojo) sin relleno al final de cada fila.</summary>
    public static PhotoImage FromBgr(int width, int height, byte[] bgr)
    {
        if (width <= 0 || height <= 0 || bgr.Length < (long)width * height * 3) throw new ArgumentException("La foto está incompleta.");
        var gray = new byte[width * height];
        var color = (Blue: new byte[gray.Length], Green: new byte[gray.Length], Red: new byte[gray.Length]);
        Parallel.For(0, height, y =>
        {
            for (int x = 0, i = y * width; x < width; x++, i++)
            {
                (color.Blue[i], color.Green[i], color.Red[i]) = (bgr[i * 3], bgr[(i * 3) + 1], bgr[(i * 3) + 2]);
                gray[i] = (byte)((color.Blue[i] * 29 + color.Green[i] * 150 + color.Red[i] * 77 + 128) >> 8);
            }
        });
        var side = Math.Max(width, height);
        if (side <= WorkingSide) return new PhotoImage(width, height, gray, color, width, height);
        var factor = (double)WorkingSide / side;
        var (w, h) = ((int)Math.Round(width * factor), (int)Math.Round(height * factor));
        byte[] Small(byte[] from) => Shrunk(from, width, height, w, h);
        return new PhotoImage(w, h, Small(gray), (Small(color.Blue), Small(color.Green), Small(color.Red)), width, height);
    }

    /// <summary>Cada píxel nuevo es la media de lo que tapa del viejo.</summary>
    private static byte[] Shrunk(byte[] from, int width, int height, int w, int h)
    {
        var to = new byte[w * h];
        var (kx, ky) = ((double)width / w, (double)height / h);
        Parallel.For(0, h, y =>
        {
            var (y0, y1) = (y * ky, Math.Min(height, (y + 1) * ky));
            for (var x = 0; x < w; x++)
            {
                var (x0, x1) = (x * kx, Math.Min(width, (x + 1) * kx));
                double sum = 0, weight = 0;
                for (var j = (int)y0; j < y1; j++)
                {
                    var wy = Math.Min(j + 1, y1) - Math.Max(j, y0);
                    for (var i = (int)x0; i < x1; i++)
                    {
                        var k = wy * (Math.Min(i + 1, x1) - Math.Max(i, x0));
                        sum += k * from[(j * width) + i];
                        weight += k;
                    }
                }
                to[(y * w) + x] = (byte)Math.Round(sum / weight);
            }
        });
        return to;
    }

    /// <summary>Gris en un sitio entre píxeles.</summary>
    public double At(double x, double y)
    {
        x = Math.Clamp(x, 0, Width - 1.001);
        y = Math.Clamp(y, 0, Height - 1.001);
        var (i, j) = ((int)x, (int)y);
        var (u, v) = (x - i, y - j);
        var k = (j * Width) + i;
        return (((Gray[k] * (1 - u)) + (Gray[k + 1] * u)) * (1 - v)) + (((Gray[k + Width] * (1 - u)) + (Gray[k + Width + 1] * u)) * v);
    }
}
