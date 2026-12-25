using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Cómo se sabe el tamaño real de lo que sale en la foto.</summary>
public abstract record PhotoScale
{
    private PhotoScale() { }

    /// <summary>Con un folio al lado. <c>Corners</c>: sus esquinas puestas a mano (píxeles de la foto); null para buscarlo.</summary>
    public sealed record Sheet(PaperSize Size, IReadOnlyList<Vec2>? Corners = null) : PhotoScale;

    /// <summary>Con la distancia entre dos puntos de la foto. Vale si está hecha recta, desde arriba.</summary>
    public sealed record Known(Vec2 A, Vec2 B, double Millimetres) : PhotoScale;

    /// <summary>Un escaneo: sus puntos por pulgada.</summary>
    public sealed record Scan(double Dpi) : PhotoScale;
}

/// <summary>
/// Pieza de papel encontrada: su borde en mm (Y hacia arriba, tal como se ve en la foto), los piquetes cortados en él y los sitios donde se
/// ha quitado un bulto (conviene mirarlos). <c>CutOff</c>: se sale de la foto.
/// </summary>
public sealed record PhotoPiece(IReadOnlyList<Vec2> Outline, bool CutOff, IReadOnlyList<Vec2> Notches, IReadOnlyList<Vec2> Smoothed)
{
    /// <summary>Con dos fotos: de los píxeles de la segunda a los mm de esta pieza.</summary>
    public PhotoPlane? InSecond { get; init; }

    /// <summary>Rayas de lápiz que llegan hasta el borde (1.1.0): puede que marquen un piquete.</summary>
    public IReadOnlyList<Vec2> Strokes { get; init; } = [];

    /// <summary>Con dos fotos: cada sitio del borde y lo que se separa de él el de la primera foto.</summary>
    public IReadOnlyList<(Vec2 At, Vec2 Shift)> Drift { get; init; } = [];
}

/// <summary>Lo leído de una foto: las piezas, cómo pasar de la foto a mm y las esquinas del folio (píxeles).</summary>
public sealed record PhotoReading(IReadOnlyList<PhotoPiece> Pieces, PhotoPlane Plane, IReadOnlyList<Vec2>? SheetCorners);

/// <summary>De la foto a las piezas en su tamaño real (0.50).</summary>
public static class PhotoReader
{
    public const string NoSheet = "No encuentro el folio en la foto. Tiene que verse entero, plano, separado de las piezas y sin nada encima. También puedes marcar tú sus esquinas, o decir una medida que sepas.";

    public static PhotoReading Read(PhotoImage photo, PhotoScale scale, CameraGuess camera)
    {
        Check(photo);
        var papers = PaperFinder.Find(photo);
        switch (scale)
        {
            case PhotoScale.Known known:
                var distance = known.A.DistanceTo(known.B);
                if (distance < 20) throw new ArgumentException("Los dos puntos están muy juntos: elige una medida más larga.");
                if (!(known.Millimetres is >= 5 and <= 10_000)) throw new ArgumentException("Escribe cuánto miden esos dos puntos, entre 0,5 cm y 10 m.");
                return Flat(photo, papers, known.Millimetres / distance);
            case PhotoScale.Scan scan:
                if (!(scan.Dpi is >= 30 and <= 4800)) throw new ArgumentException("La resolución del escaneo tiene que estar entre 30 y 4800 puntos por pulgada.");
                return Flat(photo, papers, 25.4 / scan.Dpi);
            case PhotoScale.Sheet sheet:
                var view = Seen(photo, papers, sheet, camera);
                var plane = PlaneOf(photo, view);
                return new PhotoReading([.. view.Pieces.Select(p => Cleaned(p, plane)).Where(IsPiece)], plane, view.Corners);
            default: throw new ArgumentException("Falta decir cómo se sabe el tamaño.");
        }
    }

    /// <summary>
    /// Dos fotos de las mismas piezas, cada una con el folio en otro sitio. Se calculan juntas, y con lo que no casa entre las dos se corrige la
    /// cámara. Las medidas y el dibujo son los de la primera.
    /// </summary>
    public static PhotoReading ReadPair(PhotoImage first, PhotoImage second, PhotoScale.Sheet scale, CameraGuess camera, IReadOnlyList<Vec2>? secondCorners = null)
    {
        Check(first);
        Check(second);
        var a = Seen(first, PaperFinder.Find(first), scale, camera);
        var b = Seen(second, PaperFinder.Find(second), new PhotoScale.Sheet(scale.Size, secondCorners), camera);
        var (planeA, planeB) = (PlaneOf(first, a), PlaneOf(second, b));

        // Qué pieza de una es cada pieza de la otra.
        var pairs = new List<(PaperOutline A, PaperOutline B, Affine2 Move)>();
        var free = b.Pieces.ToList();
        foreach (var p in a.Pieces)
        {
            Vec2[] mine = [.. p.Outline.Select(planeA.ToMm)];
            var size = Math.Sqrt(Math.Abs(Polygon.SignedArea(mine)));
            var found = free.Select(q => (Paper: q, Fit: RigidFit.Best([.. q.Outline.Select(planeB.ToMm)], mine))).OrderBy(x => x.Fit.Gap).FirstOrDefault();
            if (found.Paper is null || found.Fit.Gap > 0.025 * size) continue;
            pairs.Add((p, found.Paper, found.Fit.Move));
            free.Remove(found.Paper);
        }
        if (pairs.Count == 0) throw new ArgumentException("En la segunda foto no sale la misma pieza que en la primera.");

        var x = Together(first, second, a, b, pairs, camera);
        var views = (A: a with { X = [x[0], .. x[1..7]] }, B: b with { X = [x[0] + Math.Log((double)SideOf(second) / SideOf(first)), .. x[7..13]] });
        (planeA, planeB) = (PlaneOf(first, views.A), PlaneOf(second, views.B));

        var pieces = new List<PhotoPiece>();
        foreach (var p in a.Pieces)
        {
            var piece = Cleaned(p, planeA);
            var k = pairs.FindIndex(q => ReferenceEquals(q.A, p));
            if (k >= 0)
            {
                var theirs = Cleaned(pairs[k].B, planeB).Outline;
                var move = RigidFit.Onto(theirs, piece.Outline);
                var middle = Middle(piece.Outline, [.. theirs.Select(move.Apply)]);
                // Un piquete que solo se ve en una de las dos también cuenta.
                Vec2[] more = [.. Cleaned(pairs[k].B, planeB).Notches.Select(move.Apply).Where(q => !piece.Notches.Any(o => o.DistanceTo(q) < SameNotchMm))];
                piece = piece with { Outline = middle, Notches = [.. piece.Notches, .. more], InSecond = planeB.Then(move), Drift = [.. middle.Zip(piece.Outline, (m, own) => (m, own - m))] };
            }
            pieces.Add(piece);
        }
        return new PhotoReading([.. pieces.Where(IsPiece)], planeA, a.Corners);
    }

    private static PhotoPiece Cleaned(PaperOutline paper, PhotoPlane plane)
    {
        var clean = OutlineCleaner.Clean([.. paper.Outline.Select(plane.ToMm)]);
        // Los del borde ya limpio son los que se vieron cortados en el papel, más los que asoman al limpiarlo.
        Vec2[] cut = [.. paper.Notches.Select(plane.ToMm).Select(p => Polyline.Closest([.. clean.Outline, clean.Outline[0]], p).Point)];
        return new PhotoPiece(clean.Outline, paper.CutOff, [.. cut, .. clean.Notches.Where(p => !cut.Any(o => o.DistanceTo(p) < SameNotchMm))],
            [.. clean.Smoothed.Where(p => !cut.Any(o => o.DistanceTo(p) < 8))]) { Strokes = [.. paper.Strokes.Select(plane.ToMm)] };
    }

    private const double SameNotchMm = 5;

    /// <summary>El canto de una mesa o una regla: una tira estrecha que entra por un lado de la foto (1.1.0). Cortada no sirve de pieza.</summary>
    private static bool IsPiece(PhotoPiece piece) => !piece.CutOff || 2 * Math.Abs(Polygon.SignedArea(piece.Outline)) / Polygon.Perimeter(piece.Outline) > 45;

    /// <summary>El contorno a medio camino entre los dos; donde se separan mucho, el de la primera.</summary>
    private static Vec2[] Middle(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        Vec2[] ring = [.. b, b[0]];
        var n = a.Count;
        var result = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var hit = Polyline.Closest(ring, a[i]);
            result[i] = hit.Distance < 2.5 ? (a[i] + hit.Point) * 0.5 : a[i];
        }
        return result;
    }

    // ── Una foto ──────────────────────────────────────────────────────────

    /// <summary>Lo que se ve en una foto con folio: sus esquinas, las piezas y la cámara resuelta (ln focal, giro y sitio, en píxeles de trabajo).</summary>
    private sealed record View(IReadOnlyList<Vec2> Corners, IReadOnlyList<PaperOutline> Pieces, Vec2[] Sheet, double[] X);

    private static double SideOf(PhotoImage photo) => Math.Max(photo.Width, photo.Height);

    private static Vec2 Centered(PhotoImage photo, Vec2 original) => photo.FromOriginal(original) - new Vec2((photo.Width - 1) / 2.0, (photo.Height - 1) / 2.0);

    private static View Seen(PhotoImage photo, IReadOnlyList<PaperOutline> papers, PhotoScale.Sheet scale, CameraGuess camera)
    {
        var side = SideOf(photo);
        (Vec2[] Corners, double[] X, double Cost) Best(IReadOnlyList<Vec2> quad)
        {
            // El primer lado puede ser el largo o el corto: el que mejor case.
            var sheet = SheetView.Corners(scale.Size);
            return new[] { 0, 1 }.Select(turn =>
            {
                Vec2[] corners = [.. Enumerable.Range(0, 4).Select(i => quad[(i + turn) % 4])];
                var got = SheetView.Solve([.. corners.Select(c => Centered(photo, c))], sheet, camera, side);
                return (corners, got.X, got.Cost);
            }).MinBy(t => t.Cost);
        }

        if (scale.Corners is { } hand)
        {
            if (hand.Count != 4) throw new ArgumentException("El folio tiene cuatro esquinas.");
            var center = (hand[0] + hand[1] + hand[2] + hand[3]) * 0.25;
            Vec2[] quad = [.. hand.OrderBy(p => Math.Atan2(p.Y - center.Y, p.X - center.X))];
            if (Math.Abs(Polygon.SignedArea(quad)) * photo.Factor * photo.Factor < 900) throw new ArgumentException("Las esquinas del folio están muy juntas.");
            var best = Best(quad);
            if (best.X.Length == 0) throw new ArgumentException("Esas esquinas no pueden ser las de un folio.");
            return new View(best.Corners, [.. papers.Where(p => !Polygon.Contains(quad, Polygon.Centroid(p.Outline)))], SheetView.Corners(scale.Size), best.X);
        }

        // De los papeles con cuatro lados rectos, el que por su forma puede ser un folio.
        var options = papers.Where(p => !p.CutOff).Select(p => (Paper: p, Quad: SheetView.Quad(p.Outline))).Where(o => o.Quad is not null)
            .Select(o => (o.Paper, Best: Best(o.Quad!))).Where(o => o.Best.X.Length > 0).OrderBy(o => o.Best.Cost).ToList();
        if (options.Count == 0 || options[0].Best.Cost > 60) throw new ArgumentException(NoSheet);
        var sheetPaper = options[0];
        return new View(sheetPaper.Best.Corners, [.. papers.Where(p => !ReferenceEquals(p, sheetPaper.Paper))], SheetView.Corners(scale.Size), sheetPaper.Best.X);
    }

    /// <summary>De píxeles de la foto original a mm, con la foto derecha: su centro en el (0, 0) y lo que está a la derecha, a la derecha.</summary>
    private static PhotoPlane PlaneOf(PhotoImage photo, View view)
    {
        var toSheet = PhotoPlane.Inverse(SheetView.Projection(Math.Exp(view.X[0]), view.X.AsSpan(1, 6)));
        var f = photo.Factor;
        // Original → trabajo → centrado.
        double[] center = [f, 0, (0.5 * f) - 0.5 - ((photo.Width - 1) / 2.0), 0, f, (0.5 * f) - 0.5 - ((photo.Height - 1) / 2.0), 0, 0, 1];
        double[] up = [1, 0, 0, 0, -1, 0, 0, 0, 1];
        var plane = new PhotoPlane(PhotoPlane.Multiply(up, PhotoPlane.Multiply(toSheet, center)));
        var middle = new Vec2((photo.OriginalWidth - 1) / 2.0, (photo.OriginalHeight - 1) / 2.0);
        var at = plane.ToMm(middle);
        var right = plane.ToMm(middle + new Vec2(photo.OriginalWidth * 0.05, 0)) - at;
        return plane.Then(Affine2.Translation(at * -1)).Then(Affine2.Rotation(Vec2.Zero, -Math.Atan2(right.Y, right.X)));
    }

    private static PhotoReading Flat(PhotoImage photo, IReadOnlyList<PaperOutline> papers, double mmPerPixel)
    {
        var plane = PhotoPlane.Scaled(mmPerPixel, new Vec2((photo.OriginalWidth - 1) / 2.0, (photo.OriginalHeight - 1) / 2.0));
        return new PhotoReading([.. papers.Select(p => Cleaned(p, plane)).Where(IsPiece)], plane, null);
    }

    private static void Check(PhotoImage photo)
    {
        if (Math.Max(photo.OriginalWidth, photo.OriginalHeight) < PhotoImage.SmallestSide || Math.Min(photo.Width, photo.Height) < 100)
            throw new ArgumentException("La foto es muy pequeña para sacar un patrón. Usa la original del móvil, sin reducir.");
    }

    // ── Dos fotos ─────────────────────────────────────────────────────────

    /// <summary>
    /// Ajusta a la vez la cámara, desde dónde se hizo cada foto y cómo está puesta cada pieza en la segunda respecto a la primera:
    /// los folios tienen que quedar en su sitio y los contornos, uno encima del otro.
    /// </summary>
    private static double[] Together(PhotoImage first, PhotoImage second, View a, View b, IReadOnlyList<(PaperOutline A, PaperOutline B, Affine2 Move)> pairs, CameraGuess camera)
    {
        var (sideA, sideB) = (SideOf(first), SideOf(second));
        var zoom = Math.Log(sideB / sideA);
        var known = Math.Log(camera.Ratio * sideA);
        Vec2[] cornersA = [.. a.Corners.Select(c => Centered(first, c))], cornersB = [.. b.Corners.Select(c => Centered(second, c))];
        var ringsA = pairs.Select(p => PaperFinder.Even([.. p.A.Outline.Select(c => Centered(first, c))], 6)).ToArray();
        var pointsB = pairs.Select(p =>
        {
            Vec2[] ring = [.. p.B.Outline.Select(c => Centered(second, c))];
            return PaperFinder.Even(ring, Polygon.Perimeter(ring) / 120);
        }).ToArray();
        // La misma cuenta que PlaneOf pero en el sistema del folio (sin enderezar la foto): se pasa el movimiento de un sistema al otro.
        double[] start = [(a.X[0] + b.X[0] - zoom) / 2, .. a.X[1..], .. b.X[1..], .. pairs.SelectMany(p => Between(first, second, a, b, p.Move))];
        var x = start;
        for (var round = 0; round < 12; round++)
        {
            // Con lo que hay, a qué trozo del contorno de la primera toca cada punto de la segunda, y cuánto cuenta.
            var links = new List<(int Piece, Vec2 Point, int Edge, double Weight)>();
            var (toA, toB) = (Ground(x[0], x.AsSpan(1, 6)), Ground(x[0] + zoom, x.AsSpan(7, 6)));
            for (var k = 0; k < pairs.Count; k++)
            {
                var ring = ringsA[k].Select(p => PhotoPlane.Apply(toA, p)).ToArray();
                foreach (var p in pointsB[k])
                {
                    var q = Moved(x, 13 + (3 * k), PhotoPlane.Apply(toB, p));
                    var (edge, near) = (0, double.MaxValue);
                    for (var i = 0; i < ring.Length; i++)
                        if (Polyline.Closest([ring[i], ring[(i + 1) % ring.Length]], q).Distance is var d && d < near) (edge, near) = (i, d);
                    var scale = Math.Max(0.4, 4.0 / (round + 1));
                    links.Add((k, p, edge, 1 / Math.Sqrt(1 + Math.Pow(near / (2 * scale), 2))));
                }
            }
            var pixel = PhotoPlane.Apply(toA, new Vec2(1, 0)).DistanceTo(PhotoPlane.Apply(toA, Vec2.Zero));
            double[] Residuals(double[] v)
            {
                var r = new List<double>(17 + links.Count) { (v[0] - known) / camera.Spread };
                var (pa, pb) = (SheetView.Projection(Math.Exp(v[0]), v.AsSpan(1, 6)), SheetView.Projection(Math.Exp(v[0] + zoom), v.AsSpan(7, 6)));
                for (var i = 0; i < 4; i++)
                {
                    var (da, db) = (PhotoPlane.Apply(pa, a.Sheet[i]) - cornersA[i], PhotoPlane.Apply(pb, b.Sheet[i]) - cornersB[i]);
                    r.AddRange([da.X / SheetView.CornerNoise, da.Y / SheetView.CornerNoise, db.X / SheetView.CornerNoise, db.Y / SheetView.CornerNoise]);
                }
                var (ga, gb) = (PhotoPlane.Inverse(pa), PhotoPlane.Inverse(pb));
                foreach (var (k, p, edge, weight) in links)
                {
                    var (e0, e1) = (PhotoPlane.Apply(ga, ringsA[k][edge]), PhotoPlane.Apply(ga, ringsA[k][(edge + 1) % ringsA[k].Length]));
                    var q = Moved(v, 13 + (3 * k), PhotoPlane.Apply(gb, p));
                    r.Add((e1 - e0).Normalized().Cross(q - e0) / (pixel * 1.6) * weight);
                }
                return [.. r];
            }
            var got = LeastSquares.Solve(x, Residuals, 8);
            var change = got.X.Zip(x, (p, q) => Math.Abs(p - q)).Max();
            x = got.X;
            if (change < 1e-5) break;
        }
        return x;
    }

    /// <summary>De píxeles centrados a mm del folio.</summary>
    private static double[] Ground(double focal, ReadOnlySpan<double> pose) => PhotoPlane.Inverse(SheetView.Projection(Math.Exp(focal), pose));

    private static Vec2 Moved(double[] x, int at, Vec2 p)
    {
        var (c, s) = (Math.Cos(x[at]), Math.Sin(x[at]));
        return new Vec2((c * p.X) - (s * p.Y) + x[at + 1], (s * p.X) + (c * p.Y) + x[at + 2]);
    }

    /// <summary>El movimiento que lleva la pieza del folio de la segunda foto al de la primera: ángulo y sitio.</summary>
    private static double[] Between(PhotoImage first, PhotoImage second, View a, View b, Affine2 move)
    {
        var (planeA, planeB) = (PlaneOf(first, a), PlaneOf(second, b));
        var (toA, toB) = (Ground(a.X[0], a.X.AsSpan(1, 6)), Ground(b.X[0], b.X.AsSpan(1, 6)));
        // Tres puntos cualesquiera del folio de la segunda, vistos en los dos sistemas.
        Vec2 Carried(Vec2 inB)
        {
            var pixel = second.ToOriginal(PhotoPlane.Apply(PhotoPlane.Inverse(toB), inB) + new Vec2((second.Width - 1) / 2.0, (second.Height - 1) / 2.0));
            var onA = planeA.ToPixel(move.Apply(planeB.ToMm(pixel)));
            return PhotoPlane.Apply(toA, Centered(first, onA));
        }
        var (o, u) = (Carried(Vec2.Zero), Carried(new Vec2(100, 0)));
        var angle = Math.Atan2(u.Y - o.Y, u.X - o.X);
        return [angle, o.X, o.Y];
    }
}
