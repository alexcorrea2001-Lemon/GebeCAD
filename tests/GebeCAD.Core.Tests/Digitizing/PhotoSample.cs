using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Tests.Digitizing;

/// <summary>
/// Fotos de mentira para probar la digitalización (0.50): patrones de papel y un folio en un suelo de madera, vistos por una cámara
/// de la que se sabe todo. Así las medidas buenas son exactas. Medidas en mm, con la Y hacia arriba.
/// </summary>
public sealed class PhotoSample
{
    public int Width { get; init; } = 1600;
    public int Height { get; init; } = 1200;

    /// <summary>Distancia focal en píxeles, para el ancho de la foto.</summary>
    public double Focal { get; init; } = 1290;
    public Vec2 Over { get; init; }
    public double HeightMm { get; init; } = 800;
    public double TiltX { get; init; }
    public double TiltY { get; init; }
    public double Roll { get; init; }

    /// <summary>Reflejo de una lámpara en el suelo: dónde, qué ancho y cuánta luz.</summary>
    public (Vec2 At, double RadiusMm, double Light)? Glare { get; init; }

    public List<Paper> Papers { get; } = [];

    /// <summary>Papel recortado, con sus rayas de lápiz.</summary>
    public sealed record Paper(IReadOnlyList<Vec2> Outline, IReadOnlyList<(Vec2 A, Vec2 B)> Pencil, double White = 224)
    {
        /// <summary>Dobleces: a la izquierda de la raya de A a B, una sombra que se aclara al alejarse esos mm.</summary>
        public IReadOnlyList<(Vec2 A, Vec2 B, double Dark, double WidthMm)> Creases { get; init; } = [];

        /// <summary>Esquinas arrugadas: una sombra redonda.</summary>
        public IReadOnlyList<(Vec2 At, double Dark, double RadiusMm)> Dents { get; init; } = [];

        /// <summary>Trozos de celo: un poco más oscuros y amarillos, con los cantos marcados.</summary>
        public IReadOnlyList<(Vec2 Min, Vec2 Max)> Tapes { get; init; } = [];

        /// <summary>Cortes de piquete: del borde hacia dentro.</summary>
        public IReadOnlyList<(Vec2 Mouth, Vec2 End)> Cuts { get; init; } = [];
    }

    /// <summary>Encima de una tela verde oscura en vez de un suelo de madera.</summary>
    public bool Cloth { get; init; }

    /// <summary>Canto de mesa: una tira clara y lisa de arriba abajo de la foto, entre esas dos X.</summary>
    public (double From, double To)? TableEdge { get; init; }

    /// <summary>Manchas claras y lisas del suelo, sin canto: se van apagando.</summary>
    public IReadOnlyList<(Vec2 At, double RadiusMm)> Stains { get; init; } = [];

    /// <summary>Un folio con su centro ahí y girado esos grados.</summary>
    public PhotoSample WithSheet(Vec2 center, double degrees = 0, double w = 210, double h = 297)
    {
        var turn = Affine2.Rotation(Vec2.Zero, degrees * Math.PI / 180);
        Papers.Add(new Paper([.. new Vec2[] { new(-w / 2, -h / 2), new(w / 2, -h / 2), new(w / 2, h / 2), new(-w / 2, h / 2) }.Select(p => turn.Apply(p) + center)], [], 234));
        return this;
    }

    public PhotoSample With(IReadOnlyList<Vec2> outline, params (Vec2, Vec2)[] pencil)
    {
        Papers.Add(new Paper(outline, pencil));
        return this;
    }

    public PhotoSample With(Paper paper)
    {
        Papers.Add(paper);
        return this;
    }

    private (double X, double Y, double Z) Ray(double u, double v)
    {
        var (x, y, z) = ((u - Width / 2.0 + 0.5) / Focal, -(v - Height / 2.0 + 0.5) / Focal, -1.0);
        var (cr, sr) = (Math.Cos(Roll * Math.PI / 180), Math.Sin(Roll * Math.PI / 180));
        (x, y) = (cr * x - sr * y, sr * x + cr * y);
        var (cx, sx) = (Math.Cos(TiltX * Math.PI / 180), Math.Sin(TiltX * Math.PI / 180));
        (y, z) = (cx * y - sx * z, sx * y + cx * z);
        var (cy, sy) = (Math.Cos(TiltY * Math.PI / 180), Math.Sin(TiltY * Math.PI / 180));
        (x, z) = (cy * x + sy * z, -sy * x + cy * z);
        return (x, y, z);
    }

    /// <summary>El sitio del suelo que se ve en ese píxel. En el centro de la foto se ve <see cref="Over"/>.</summary>
    public Vec2 Ground(double u, double v)
    {
        var ((x, y, z), (cx, cy, cz)) = (Ray(u, v), Ray((Width / 2.0) - 0.5, (Height / 2.0) - 0.5));
        return new Vec2(Over.X + ((cx / cz) - (x / z)) * HeightMm, Over.Y + ((cy / cz) - (y / z)) * HeightMm);
    }

    /// <summary>La foto, en BGR seguido.</summary>
    public byte[] Render()
    {
        var data = new byte[Width * Height * 3];
        var boxes = Papers.Select(p => (Min: new Vec2(p.Outline.Min(v => v.X), p.Outline.Min(v => v.Y)), Max: new Vec2(p.Outline.Max(v => v.X), p.Outline.Max(v => v.Y)))).ToArray();
        Parallel.For(0, Height, y =>
        {
            for (var x = 0; x < Width; x++)
            {
                var (light, green, yellow) = (0.0, 0.0, 0.0);
                for (var s = 0; s < 4; s++)
                {
                    var (l, tint) = Light(Ground(x + (s % 2) * 0.5 - 0.25, y + (s / 2) * 0.5 - 0.25), boxes);
                    light += l;
                    if (tint == Tint.Green) green += 0.25;
                    if (tint == Tint.Yellow) yellow += 0.25;
                }
                // Grano de la cámara, siempre el mismo.
                var value = Math.Clamp(light / 4 + (Noise(x * 7 + 3, y * 13 + 5) - 0.5) * 5, 0, 255);
                var i = (y * Width + x) * 3;
                (data[i], data[i + 1], data[i + 2]) = ((byte)(value * (0.96 - (0.05 * yellow) - (0.1 * green))), (byte)Math.Min(255, value * (1 + (0.2 * green))), (byte)Math.Min(255, value * (1.02 - (0.6 * green))));
            }
        });
        return data;
    }

    private enum Tint
    {
        Plain,
        Green,
        Yellow,
    }

    private (double Light, Tint Tint) Light(Vec2 at, (Vec2 Min, Vec2 Max)[] boxes)
    {
        for (var i = Papers.Count - 1; i >= 0; i--)
        {
            if (at.X < boxes[i].Min.X || at.Y < boxes[i].Min.Y || at.X > boxes[i].Max.X || at.Y > boxes[i].Max.Y || !Polygon.Contains(Papers[i].Outline, at)) continue;
            // Sombra suave de un lado a otro, y las rayas.
            var white = Papers[i].White - 16 * Smooth(at * (1 / 190.0));
            if (Papers[i].Cuts.Any(c => Polyline.Closest([c.Mouth, c.End], at).Distance < 0.9)) break;
            foreach (var (a, b, dark, width) in Papers[i].Creases)
                if ((b - a).Normalized().Cross(at - a) is var away && away >= 0 && away < width) white *= 1 - (dark * (1 - (away / width)));
            foreach (var (center, dark, radius) in Papers[i].Dents) white *= 1 - (dark * Math.Max(0, 1 - (at.DistanceTo(center) / radius)));
            var tint = Tint.Plain;
            foreach (var (min, max) in Papers[i].Tapes)
                if (at.X > min.X && at.X < max.X && at.Y > min.Y && at.Y < max.Y) (white, tint) = (white * (Math.Min(at.X - min.X, max.X - at.X) < 0.8 ? 0.8 : 0.93), Tint.Yellow);
            foreach (var (a, b) in Papers[i].Pencil)
                if (at.X > Math.Min(a.X, b.X) - 1 && at.X < Math.Max(a.X, b.X) + 1 && at.Y > Math.Min(a.Y, b.Y) - 1 && at.Y < Math.Max(a.Y, b.Y) + 1 && Polyline.Closest([a, b], at).Distance < 0.3)
                    return (white - 85, tint);
            return (white, tint);
        }
        if (TableEdge is { } table && at.X > table.From && at.X < table.To) return (205 - (8 * Smooth(at * (1 / 150.0))), Tint.Plain);
        if (Cloth) return (44 + (14 * Smooth(at * (1 / 120.0))) + (5 * Smooth(at)), Tint.Green);
        var wood = Wood(at);
        // La mancha deja la veta casi borrada en el centro, y hacia fuera vuelve poco a poco.
        foreach (var (center, radius) in Stains)
        {
            var near = Math.Clamp(1.6 - (1.6 * at.DistanceTo(center) / radius), 0, 1);
            wood = (wood * (1 - near)) + ((176 + ((wood - 150) * 0.05)) * near);
        }
        return (wood, Tint.Plain);
    }

    /// <summary>Tablas con veta de abajo arriba y juntas oscuras.</summary>
    private double Wood(Vec2 at)
    {
        var plank = Math.Floor(at.X / 190);
        var along = at.Y + 370 * Noise((int)plank, 91);
        if (at.X - plank * 190 < 1.6 || along - Math.Floor(along / 900) * 900 < 1.6) return 62;
        var grain = Smooth(new Vec2(at.X / 2.3 + plank * 31, at.Y / 90)) * 0.65 + Smooth(new Vec2(at.X / 0.9, at.Y / 45 + plank * 17)) * 0.35;
        var wood = 118 + 62 * grain + 14 * Noise((int)plank, 7);
        if (Glare is { } g)
        {
            var near = Math.Exp(-Math.Pow(at.DistanceTo(g.At) / g.RadiusMm, 2));
            wood += near * g.Light * (0.2 + 1.1 * grain) - near * 30 * (1 - grain);
        }
        return Math.Min(wood, 250);
    }

    private static double Smooth(Vec2 p)
    {
        var (x, y) = ((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
        var (u, v) = (p.X - x, p.Y - y);
        (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
        return (Noise(x, y) * (1 - u) + Noise(x + 1, y) * u) * (1 - v) + (Noise(x, y + 1) * (1 - u) + Noise(x + 1, y + 1) * u) * v;
    }

    private static double Noise(int x, int y)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 65535.0;
        }
    }

    // ── Patrones de ejemplo ───────────────────────────────────────────────

    /// <summary>
    /// Una vista: recta con un cuello que sale inclinado. Bajo de 140, largo de 460. Rayas de costura a 10 mm del borde, menos en el
    /// bajo (el lado de x = 0), que va a 25.
    /// </summary>
    public static (Vec2[] Outline, (Vec2, Vec2)[] Pencil) Facing()
    {
        Vec2[] cut = [new(0, 0), new(460, -15), new(452, 112), new(526, 136), new(511, 193), new(315, 140), new(0, 140)];
        return (cut, SeamLines(cut, [10, 10, 10, 10, 10, 10, 25]));
    }

    /// <summary>Un delantero con sisa y escote curvos.</summary>
    public static (Vec2[] Outline, (Vec2, Vec2)[] Pencil) Front()
    {
        Vec2[] corners = [new(0, 0), new(250, 0), new(262, 260), new(210, 430), new(90, 470), new(0, 380)];
        var armhole = CatmullRom.Sample([corners[2], new(218, 300), new(202, 360), corners[3]], 24);
        var neck = CatmullRom.Sample([corners[4], new(76, 420), new(44, 388), corners[5]], 24);
        Vec2[] cut = [corners[0], corners[1], .. armhole, .. neck];
        return (cut, [.. SeamLines(cut, [.. cut.Select(_ => 10.0)]), (new Vec2(60, 60), new Vec2(60, 330)), (new Vec2(130, 120), new Vec2(120, 200)), (new Vec2(130, 120), new Vec2(140, 200)),
            (new Vec2(120, 200), new Vec2(130, 290)), (new Vec2(140, 200), new Vec2(130, 290))]);
    }

    /// <summary>Raya de lápiz a esa distancia de cada lado, hacia dentro.</summary>
    private static (Vec2, Vec2)[] SeamLines(IReadOnlyList<Vec2> cut, double[] margins)
    {
        var n = cut.Count;
        var way = Polygon.SignedArea(cut) > 0 ? 1.0 : -1.0;
        var points = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var before = (i + n - 1) % n;
            var (ta, tb) = ((cut[i] - cut[before]).Normalized(), (cut[(i + 1) % n] - cut[i]).Normalized());
            var (pa, pb) = (cut[i] + new Vec2(-ta.Y, ta.X) * (way * margins[before]), cut[i] + new Vec2(-tb.Y, tb.X) * (way * margins[i]));
            var cross = ta.Cross(tb);
            points[i] = Math.Abs(cross) < 0.02 ? (pa + pb) * 0.5 : pa + ta * ((pb - pa).Cross(tb) / cross);
        }
        return [.. Enumerable.Range(0, n).Select(i => (points[i], points[(i + 1) % n]))];
    }

    /// <summary>
    /// Cortado a tijera: el borde tiembla hasta <paramref name="mm"/> a cada lado de donde debía ir. Las rayas de lápiz, trazadas con regla, no
    /// cambian: son las que mandan.
    /// </summary>
    public static (Vec2[] Outline, (Vec2, Vec2)[] Pencil) CutByHand((Vec2[] Outline, (Vec2, Vec2)[] Pencil) piece, double mm)
    {
        var ring = piece.Outline;
        var result = new List<Vec2>();
        var way = Polygon.SignedArea(ring) > 0 ? -1.0 : 1.0;
        for (var i = 0; i < ring.Length; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Length]);
            var steps = Math.Max(1, (int)(a.DistanceTo(b) / 9));
            var d = (b - a).Normalized();
            for (var k = 0; k < steps; k++)
            {
                var shake = (Smooth(new Vec2((k * 0.37) + (i * 11.3), 3.7 + i)) - 0.5) * 2 * mm;
                result.Add(a + ((b - a) * ((double)k / steps)) + (new Vec2(-d.Y, d.X) * (way * shake)));
            }
        }
        return ([.. result], piece.Pencil);
    }

    /// <summary>Lo que encierran las rayas de la costura (las primeras, una por lado).</summary>
    public static Vec2[] Seam((Vec2[] Outline, (Vec2 A, Vec2 B)[] Pencil) piece) => [.. piece.Pencil.Take(piece.Outline.Length).Select(l => l.A)];

    /// <summary>
    /// Centro de delantero con su quiebro de casi 3° en la cintura, bajo recto y una sisa que en la raya es redonda, pero que al cortar se quedó
    /// en esquina (como en un patrón de verdad).
    /// </summary>
    public static (Vec2[] Outline, (Vec2, Vec2)[] Pencil) Waisted()
    {
        Vec2[] bend = [new(300, 0), new(289, 130), new(286, 420)];
        Vec2[] round = CatmullRom.Sample([new(0, 250), new(60, 262), new(98, 292), new(112, 330), new(116, 420)], 10).ToArray();
        Vec2[] sew = [new(0, 0), .. bend, .. round.Reverse()];
        // El corte: 10 mm por fuera, pero la sisa con dos rectas.
        Vec2[] cut = [new(-10, -10), new(310.9, -10), new(299, 130.4), new(295.9, 430), new(106, 430), new(102, 332), new(88, 300), new(56, 272), new(-10, 259)];
        return (cut, [.. sew.Select((p, i) => (p, sew[(i + 1) % sew.Length]))]);
    }

    /// <summary>Los mismos puntos movidos y girados: así se puede poner la pieza en cualquier sitio de la foto.</summary>
    public static (Vec2[] Outline, (Vec2, Vec2)[] Pencil) Placed((Vec2[] Outline, (Vec2 A, Vec2 B)[] Pencil) piece, Vec2 at, double degrees = 0)
    {
        var turn = Affine2.Rotation(Vec2.Zero, degrees * Math.PI / 180);
        Vec2 To(Vec2 p) => turn.Apply(p) + at;
        return ([.. piece.Outline.Select(To)], [.. piece.Pencil.Select(l => (To(l.A), To(l.B)))]);
    }
}
