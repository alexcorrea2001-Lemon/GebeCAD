using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GebeCAD.Core.Digitizing;

namespace GebeCAD.App;

/// <summary>Foto abierta del disco (0.50): sus colores ya derechos, en BGR seguido, y lo que el móvil apuntó de la cámara.</summary>
internal sealed record PhotoFile(string Name, int Width, int Height, byte[] Bgr, CameraGuess? Camera, double? Dpi)
{
    public const string Filter = "Fotos y escaneos|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp;*.heic;*.webp|Todos los archivos|*.*";

    /// <summary>Nada razonable pasa de aquí, y ocuparía demasiada memoria.</summary>
    private const long MostPixels = 120_000_000;

    private PhotoImage? image;

    /// <summary>La misma foto en gris, para buscar el papel.</summary>
    public PhotoImage Image => image ??= PhotoImage.FromBgr(Width, Height, Bgr);

    private BitmapSource? thumb;

    /// <summary>En pequeño, para reconocerla.</summary>
    public BitmapSource Thumb
    {
        get
        {
            if (thumb is not null) return thumb;
            var step = Math.Max(1, Math.Max(Width, Height) / 240);
            var (w, h) = (Width / step, Height / step);
            var small = new byte[w * h * 3];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    for (var c = 0; c < 3; c++)
                    {
                        // Cuatro muestras de cada cuadrito: basta para que no salga a puntos.
                        int At(int dx, int dy) => Bgr[((((y * step) + dy) * Width) + (x * step) + dx) * 3 + c];
                        var half = step / 2;
                        small[(((y * w) + x) * 3) + c] = (byte)((At(0, 0) + At(half, 0) + At(0, half) + At(half, half)) / 4);
                    }
            thumb = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, small, w * 3);
            thumb.Freeze();
            return thumb;
        }
    }

    /// <exception cref="ArgumentException">No se puede abrir; el mensaje dice por qué.</exception>
    public static PhotoFile Open(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > MostPixels) throw new ArgumentException($"«{name}» es demasiado grande.");
            var data = frame.Metadata as BitmapMetadata;
            // El móvil guarda la foto tumbada y apunta cómo hay que girarla.
            var turn = Number(data, "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "System.Photo.Orientation");
            var focal = Number(data, "/app1/ifd/exif/{ushort=41989}", "System.Photo.FocalLengthInFilm");
            BitmapSource source = new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0);
            var transform = turn switch
            {
                3 => (Transform)new RotateTransform(180),
                6 => new RotateTransform(90),
                8 => new RotateTransform(270),
                _ => null,
            };
            if (transform is not null) source = new TransformedBitmap(source, transform);
            var (w, h) = (source.PixelWidth, source.PixelHeight);
            var stride = ((w * 3) + 3) / 4 * 4;
            var rows = new byte[stride * h];
            source.CopyPixels(rows, stride, 0);
            var bgr = rows;
            if (stride != w * 3)
            {
                bgr = new byte[w * 3 * h];
                for (var y = 0; y < h; y++) Buffer.BlockCopy(rows, y * stride, bgr, y * w * 3, w * 3);
            }
            var camera = focal is { } mm ? CameraGuess.FromEquivalent(mm, w, h) : null;
            // Un escáner apunta su resolución; una foto pone 72 o 96, que no quieren decir nada.
            double? dpi = camera is null && frame.DpiX is >= 99 and <= 4800 ? Math.Round(frame.DpiX) : null;
            return new PhotoFile(name, w, h, bgr, camera, dpi);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            throw new ArgumentException($"Windows no sabe abrir «{name}». Si es una foto de iPhone (HEIC), pásala a JPG y vuelve a intentarlo.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ArgumentException($"No se puede leer «{name}»: {e.Message}");
        }
    }

    private static double? Number(BitmapMetadata? data, params string[] queries)
    {
        if (data is null) return null;
        foreach (var q in queries)
            try
            {
                if (data.GetQuery(q) is { } value) return Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException or InvalidCastException or FormatException or OverflowException or IOException)
            {
                // Esta foto no lleva ese dato, o lo lleva en otro sitio.
            }
        return null;
    }

    /// <summary>Un trozo de la foto, derecho y a escala; con dos fotos, corregido con la otra.</summary>
    public PhotoBackdrop Straight(PhotoSession session, Core.Geometry.Vec2 min, Core.Geometry.Vec2 max, double pixelsPerMm)
    {
        var photo = PhotoWarp.Straight(Bgr, Width, Height, session.Plane, min, max, pixelsPerMm, session.Drift);
        var bitmap = BitmapSource.Create(photo.Width, photo.Height, 96, 96, PixelFormats.Bgra32, null, photo.Bgra, photo.Width * 4);
        bitmap.Freeze();
        return new PhotoBackdrop(bitmap, photo.Min, photo.Max, Core.Geometry.Affine2.Identity);
    }
}

/// <summary>Foto derecha para dibujarla debajo del patrón: lo que ocupa (mm) y a dónde se ha llevado.</summary>
internal sealed record PhotoBackdrop(BitmapSource Image, Core.Geometry.Vec2 Min, Core.Geometry.Vec2 Max, Core.Geometry.Affine2 Move)
{
    /// <summary>La pinta con esa vista.</summary>
    public void Draw(DrawingContext dc, Core.View.ViewTransform view)
    {
        var (o, x, y) = (view.WorldToScreen(Move.Apply(new(Min.X, Max.Y))), view.WorldToScreen(Move.Apply(Max)), view.WorldToScreen(Move.Apply(Min)));
        var (w, h) = (Image.PixelWidth, Image.PixelHeight);
        var map = new MatrixTransform((x.X - o.X) / w, (x.Y - o.Y) / w, (y.X - o.X) / h, (y.Y - o.Y) / h, o.X, o.Y);
        map.Freeze();
        dc.PushTransform(map);
        dc.DrawImage(Image, new System.Windows.Rect(0, 0, w, h));
        dc.Pop();
    }
}
