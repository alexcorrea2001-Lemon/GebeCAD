using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Digitizing;

/// <summary>Pieza encontrada en la foto, con lo que el usuario cambia de ella antes de crearla.</summary>
public sealed class DigitizedPiece
{
    private List<double> margins;
    private IReadOnlyList<TracedSide> sides = [];
    private int? foldSide;
    private PhotoPreview? preview;
    private bool previewed;

    internal DigitizedPiece(string name, IReadOnlyList<TracedSide> sides, IReadOnlyList<double>? margins, PhotoPiece found)
    {
        (Name, Sides, Notches, Smoothed, CutOff) = (name, sides, found.Notches, found.Smoothed, found.CutOff);
        MarginSeen = margins is not null;
        this.margins = [.. margins ?? sides.Select(_ => 0.0)];
    }

    public string Name { get; set; }

    /// <summary>¿Se crea?</summary>
    public bool Included { get; set; } = true;

    /// <summary>Los lados del papel, en mm.</summary>
    public IReadOnlyList<TracedSide> Sides
    {
        get => sides;
        private set
        {
            sides = value;
            previewed = false;
        }
    }

    /// <summary>El margen que ya lleva cada lado (mm).</summary>
    public IReadOnlyList<double> Margins => margins;

    /// <summary>El margen se ha medido por la raya de lápiz. Si no, está a cero.</summary>
    public bool MarginSeen { get; }

    public IReadOnlyList<Vec2> Notches { get; private set; }

    /// <summary>Donde se ha quitado un bulto del borde.</summary>
    public IReadOnlyList<Vec2> Smoothed { get; private set; }

    /// <summary>La pieza se sale de la foto.</summary>
    public bool CutOff { get; }

    /// <summary>Lado del doblez, si es media pieza.</summary>
    public int? FoldSide
    {
        get => foldSide;
        set
        {
            foldSide = value;
            previewed = false;
        }
    }

    /// <summary>Cómo quedará al crearla; null si así no se puede (el margen no cabe).</summary>
    public PhotoPreview? Preview
    {
        get
        {
            if (previewed) return preview;
            previewed = true;
            try
            {
                return preview = PhotoPreview.Of(this);
            }
            catch (ArgumentException)
            {
                return preview = null;
            }
        }
    }

    public (Vec2 Start, Vec2 End)? Grain { get; set; }

    /// <summary>Cambia el margen de un lado o de todos.</summary>
    public void SetMargin(int side, double mm, bool all)
    {
        if (PieceEntity.ValidateSeam(mm) is { } error) throw new ArgumentException(error);
        for (var i = 0; i < margins.Count; i++)
        {
            if ((!all && i != side) || Math.Abs(margins[i] - mm) < 1e-9) continue;
            margins[i] = mm;
            previewed = false;
            // Con otro margen, la costura ya no es la raya: va a esa distancia del borde.
            Sides = [.. Sides.Select((s, k) => k == i ? s with { Seam = null } : s)];
        }
    }

    public void SetStraight(int side, bool straight)
    {
        Sides = [.. Sides.Select((s, i) => i == side ? s.AsStraight(straight) : s)];
        if (!straight && FoldSide == side) FoldSide = null;
    }

    /// <summary>Quita la esquina entre ese lado y el siguiente; se queda el margen del más largo. Devuelve qué número tiene el lado nuevo.</summary>
    public int Join(int side)
    {
        var next = (side + 1) % Sides.Count;
        var margin = Sides[side].LengthMm >= Sides[next].LengthMm ? margins[side] : margins[next];
        Sides = OutlineSides.Join(Sides, side);
        if (FoldSide is { } fold) FoldSide = fold == side || fold == next ? null : fold > next ? fold - 1 : fold;
        if (next == 0)
        {
            margins = [.. margins.Skip(1).Take(margins.Count - 2), margin];
            return Sides.Count - 1;
        }
        margins[side] = margin;
        margins.RemoveAt(next);
        previewed = false;
        return side;
    }

    /// <summary>Pone una esquina en ese lado.</summary>
    public void Split(int side, Vec2 near)
    {
        Sides = OutlineSides.Split(Sides, side, near);
        margins.Insert(side, margins[side]);
        previewed = false;
        if (FoldSide is { } fold && fold > side) FoldSide = fold + 1;
        else if (FoldSide == side) FoldSide = null;
    }

    /// <summary>Por dónde irá la costura con los márgenes puestos (contorno cerrado, para enseñarlo).</summary>
    public IReadOnlyList<Vec2> SewingLine() =>
        SeamInside.Paths(Sides, [.. margins.Select((m, i) => i == FoldSide ? 0 : m)]) is { } paths ? [.. paths.SelectMany(p => p.Skip(1))] : [];

    internal void Scale(double factor)
    {
        Sides = [.. Sides.Select(s => s.Scaled(factor))];
        (Notches, Smoothed) = ([.. Notches.Select(p => p * factor)], [.. Smoothed.Select(p => p * factor)]);
        if (Grain is { } g) Grain = (g.Start * factor, g.End * factor);
    }
}

/// <summary>Una digitalización en marcha (0.50): la foto o las dos fotos, cómo se sabe el tamaño y las piezas que han salido.</summary>
public sealed class PhotoSession
{
    private readonly CameraGuess camera;

    public PhotoSession(PhotoImage photo, CameraGuess? camera)
    {
        Photo = photo;
        this.camera = camera is { IsValid: true } known ? known : CameraGuess.Phone;
        Plane = Provisional(photo);
    }

    public PhotoImage Photo { get; }

    /// <summary>Otra foto de las mismas piezas, con el folio en otro sitio. Solo cuenta si el tamaño sale del folio.</summary>
    public PhotoImage? Second { get; set; }

    public PhotoScale? Scale { get; set; } = new PhotoScale.Sheet(PaperSize.A4);

    public PhotoPlane Plane { get; private set; }

    /// <summary>Con dos fotos, lo que hay que corregir la primera al enseñarla; null si no hace falta.</summary>
    public PhotoDrift? Drift { get; private set; }

    /// <summary>Las esquinas del folio (píxeles de la foto), si se ha encontrado o se han puesto.</summary>
    public IReadOnlyList<Vec2>? SheetCorners { get; private set; }

    public IReadOnlyList<DigitizedPiece> Pieces { get; private set; } = [];

    /// <summary>Qué ha ido mal, para decírselo al usuario; null si todo bien.</summary>
    public string? Problem { get; private set; }

    /// <summary>¿Se sabe el tamaño real?</summary>
    public bool HasScale { get; private set; }

    public bool UsesBoth { get; private set; }

    /// <summary>Lee la foto con lo que se ha dicho. Tarda unos segundos: no hay que llamarlo desde la ventana directamente.</summary>
    public void Read()
    {
        (Problem, UsesBoth, Drift) = (null, false, null);
        PhotoReading? read = null;
        if (Scale is PhotoScale.Sheet sheet && Second is { } second)
            try
            {
                read = PhotoReader.ReadPair(Photo, second, sheet, camera);
                UsesBoth = true;
            }
            catch (ArgumentException e)
            {
                Problem = e.Message == PhotoReader.NoSheet ? "En una de las dos fotos no encuentro el folio: se usa solo la primera." : $"{e.Message} Se usa solo la primera.";
            }
        try
        {
            if (Scale is not null) read ??= PhotoReader.Read(Photo, Scale, camera);
        }
        catch (ArgumentException e)
        {
            Problem = e.Message;
        }
        HasScale = read is not null;
        if (read is null)
        {
            (Plane, SheetCorners, Pieces) = (Provisional(Photo), null, []);
            return;
        }
        (Plane, SheetCorners) = (read.Plane, read.SheetCorners);
        var pins = new List<(Vec2 At, Vec2 Shift)>();
        Pieces = [.. read.Pieces.Select((p, i) =>
        {
            var (sides, margins) = SeamReader.Read(p.InSecond is { } other && Second is { } photo ? [(Photo, read.Plane), (photo, other)] : [(Photo, read.Plane)], OutlineSides.Of(p.Outline));
            if (p.InSecond is not null) pins.AddRange([.. Every(p.Drift, 8), .. SeamReader.Drift(Photo, read.Plane, sides)]);
            return new DigitizedPiece($"Pieza {i + 1}", sides, MarginFinder.Proposed(margins), p);
        })];
        Drift = PhotoDrift.From(pins);
        // Se deja hecho aquí, que esto no corre en la ventana.
        foreach (var piece in Pieces) _ = piece.Preview;

        // Bastan unos cuantos: uno cada pocos milímetros.
        static IEnumerable<(Vec2 At, Vec2 Shift)> Every(IReadOnlyList<(Vec2 At, Vec2 Shift)> all, double mm)
        {
            Vec2? last = null;
            foreach (var pin in all)
            {
                if (last is { } l && l.DistanceTo(pin.At) < mm) continue;
                last = pin.At;
                yield return pin;
            }
        }
    }

    /// <summary>De la foto tal como se enseña (enderezada y corregida) a los píxeles de la original, y al revés.</summary>
    public Vec2 ToPixel(Vec2 mm) => Plane.ToPixel(Drift is { } d ? mm + d.At(mm) : mm);

    public Vec2 ToMm(Vec2 pixel)
    {
        var mm = Plane.ToMm(pixel);
        return Drift is { } d ? mm - d.At(mm) : mm;
    }

    /// <summary>Se sabe lo que mide de verdad un lado: todo lo de la foto se ajusta a él.</summary>
    public void Adjust(DigitizedPiece piece, int side, double realMm)
    {
        var factor = PhotoPattern.Correction(piece.Sides[side].LengthMm, realMm);
        foreach (var p in Pieces) p.Scale(factor);
        Plane = Plane.Then(new Affine2(factor, 0, 0, factor, Vec2.Zero));
        Drift = Drift?.Scaled(factor);
    }

    public IReadOnlyList<PhotoPieceRequest> Requests() =>
        [.. Pieces.Where(p => p.Included).Select(p => new PhotoPieceRequest(p.Name, p.Sides, p.Margins) { FoldSide = p.FoldSide, Notches = p.Notches, Grain = p.Grain })];

    /// <summary>Mientras no se sabe el tamaño, la foto se enseña como si tuviera 60 cm de ancho.</summary>
    private static PhotoPlane Provisional(PhotoImage photo) =>
        PhotoPlane.Scaled(600.0 / photo.OriginalWidth, new Vec2((photo.OriginalWidth - 1) / 2.0, (photo.OriginalHeight - 1) / 2.0));
}
