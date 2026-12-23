using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Imagen enderezada, en BGRA seguido (transparente donde no llega la foto). <c>Min</c> y <c>Max</c>: lo que ocupa en mm; la primera fila es la de arriba.</summary>
public sealed record StraightPhoto(byte[] Bgra, int Width, int Height, Vec2 Min, Vec2 Max);

/// <summary>La foto vista justo desde arriba y a escala, para dibujarla debajo del patrón (0.50).</summary>
public static class PhotoWarp
{
    private const int LargestSide = 3000;

    /// <summary>El trozo de <paramref name="min"/> a <paramref name="max"/> (mm) con esos píxeles por mm, o menos si saldría enorme. <paramref name="drift"/>: lo que la tuerce el papel.</summary>
    public static StraightPhoto Straight(byte[] bgr, int width, int height, PhotoPlane plane, Vec2 min, Vec2 max, double pixelsPerMm, PhotoDrift? drift = null)
    {
        var size = max - min;
        if (!(size.X > 0 && size.Y > 0)) throw new ArgumentException("No hay nada que enseñar de la foto.");
        var scale = Math.Min(pixelsPerMm, LargestSide / Math.Max(size.X, size.Y));
        var (w, h) = (Math.Max(1, (int)Math.Round(size.X * scale)), Math.Max(1, (int)Math.Round(size.Y * scale)));
        var data = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                double b = 0, g = 0, r = 0;
                var seen = 0;
                // Cuatro muestras por píxel: al reducir, las rayas finas no se rompen.
                for (var s = 0; s < 4; s++)
                {
                    var mm = new Vec2(min.X + ((x + 0.25 + (s % 2 * 0.5)) * size.X / w), max.Y - ((y + 0.25 + (s / 2 * 0.5)) * size.Y / h));
                    if (drift is not null) mm += drift.At(mm);
                    if (!plane.Sees(mm)) continue;
                    var p = plane.ToPixel(mm);
                    if (!(p.X >= 0 && p.Y >= 0 && p.X < width - 1 && p.Y < height - 1)) continue;
                    var (i, j) = ((int)p.X, (int)p.Y);
                    var (u, v) = (p.X - i, p.Y - j);
                    var at = ((j * width) + i) * 3;
                    double Mix(int c) => (((bgr[at + c] * (1 - u)) + (bgr[at + 3 + c] * u)) * (1 - v)) + (((bgr[at + (width * 3) + c] * (1 - u)) + (bgr[at + (width * 3) + 3 + c] * u)) * v);
                    (b, g, r) = (b + Mix(0), g + Mix(1), r + Mix(2));
                    seen++;
                }
                if (seen == 0) continue;
                var k = ((y * w) + x) * 4;
                (data[k], data[k + 1], data[k + 2], data[k + 3]) = ((byte)Math.Round(b / seen), (byte)Math.Round(g / seen), (byte)Math.Round(r / seen), 255);
            }
        });
        return new StraightPhoto(data, w, h, min, max);
    }

    /// <summary>Lo que se ve en la foto, en mm; si está muy tumbada, sin lo que se pierde a lo lejos.</summary>
    public static (Vec2 Min, Vec2 Max) Extent(int width, int height, PhotoPlane plane)
    {
        var center = plane.ToMm(new Vec2(width / 2.0, height / 2.0));
        var near = plane.ToMm(new Vec2((width / 2.0) + (width * 0.05), height / 2.0)).DistanceTo(center) * 20;
        var points = new List<Vec2> { center };
        for (var k = 0; k <= 8; k++)
            foreach (var p in new[] { new Vec2(width * k / 8.0, 0), new Vec2(width * k / 8.0, height - 1), new Vec2(0, height * k / 8.0), new Vec2(width - 1, height * k / 8.0) })
            {
                var mm = plane.ToMm(p);
                if (!mm.IsFinite || !plane.Sees(mm)) continue;
                var d = mm - center;
                points.Add(center + new Vec2(Math.Clamp(d.X, -near, near), Math.Clamp(d.Y, -near, near)));
            }
        return (new Vec2(points.Min(p => p.X), points.Min(p => p.Y)), new Vec2(points.Max(p => p.X), points.Max(p => p.Y)));
    }
}
