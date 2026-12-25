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

    /// <summary>Rayitas a lápiz que parecen marcar un piquete (1.1.0). No se ponen si no se aceptan.</summary>
    public IReadOnlyList<Vec2> Marks { get; internal set; } = [];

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

    // ---------- Arreglar a mano (1.1.0) ----------

    /// <summary>Los puntos de la costura de ese lado tal como se van a crear, con sus dos esquinas; vacío si es la punta de una esquina.</summary>
    public IReadOnlyList<Vec2> PointsOf(int side) => Preview?.Sides[side].Points ?? [];

    /// <summary>El lado que hay más cerca de ahí: vale su borde y vale su costura. La punta de una esquina no tiene costura.</summary>
    public (int Side, double Distance) NearestSide(Vec2 at) => Enumerable.Range(0, Sides.Count).Select(i =>
    {
        var edge = Polyline.Closest(Sides[i].Points, at).Distance;
        return (Side: i, Distance: Preview?.Sides[i].Path is { Count: > 0 } sew ? Math.Min(edge, Polyline.Closest(sew, at).Distance) : edge);
    }).MinBy(s => s.Distance);

    /// <summary>El lado con costura que llega a donde empieza ese.</summary>
    private int Before(int side)
    {
        for (var k = 1; k < Sides.Count; k++)
            if ((side + Sides.Count - k) % Sides.Count is var i && PointsOf(i).Count > 0) return i;
        return side;
    }

    /// <summary>Mueve un punto de la costura: 0 es la esquina donde empieza el lado, y se mueve también en el anterior.</summary>
    public void MovePoint(int side, int point, Vec2 to)
    {
        var mine = PointsOf(side);
        if (point < 0 || point >= mine.Count) throw new ArgumentException("Ese punto ya no está.");
        if (!to.IsWithinLimits) throw new ArgumentException("El punto queda demasiado lejos.");
        if (point == mine.Count - 1)
        {
            var next = Enumerable.Range(1, Sides.Count - 1).Select(k => (side + k) % Sides.Count).First(i => PointsOf(i).Count > 0);
            (side, point, mine) = (next, 0, PointsOf(next));
        }
        var moved = new Dictionary<int, Vec2[]> { [side] = [.. mine.Select((p, i) => i == point ? to : p)] };
        if (point == 0 && Before(side) is var before && before != side) moved[before] = [.. PointsOf(before).SkipLast(1), to];
        foreach (var points in moved.Values)
            for (var i = 1; i < points.Length; i++)
                if (points[i].DistanceTo(points[i - 1]) < 1) throw new ArgumentException("Ese punto queda encima de otro.");
        Sides = [.. Sides.Select((s, i) => moved.TryGetValue(i, out var points) ? s with { Drawn = points, IsStraight = points.Length == 2 } : s)];
    }

    /// <summary>Quita un punto de la curva de ese lado.</summary>
    public void RemovePoint(int side, int point)
    {
        var points = PointsOf(side);
        if (point <= 0 || point >= points.Count - 1) throw new ArgumentException("Las esquinas se quitan con «Quitar una esquina».");
        Vec2[] left = [.. points.Where((_, i) => i != point)];
        Sides = [.. Sides.Select((s, i) => i == side ? s with { Drawn = left, IsStraight = left.Length == 2 } : s)];
    }

    /// <summary>Deja seguido lo que hay entre dos sitios del borde. Devuelve qué número tiene el lado que queda.</summary>
    public int Bridge((int Side, Vec2 At) a, (int Side, Vec2 At) b)
    {
        var (before, folded) = (Sides, FoldSide is { } f ? Sides[f] : null);
        var (made, index) = OutlineSides.Bridge(Sides, a, b);
        // Cada lado que queda sigue con su margen; el nuevo, con el del más largo de los que une.
        var old = before.ToList();
        var gone = Enumerable.Range(0, old.Count).Where(i => !made.Contains(old[i])).ToArray();
        var margin = margins[gone.MaxBy(i => old[i].LengthMm)];
        margins = [.. made.Select((s, i) => i == index ? margin : margins[old.IndexOf(s)])];
        Sides = made;
        FoldSide = folded is not null && made.ToList().IndexOf(folded) is var at and >= 0 ? at : null;
        return index;
    }

    /// <summary>Ese lado es la punta de una esquina, o deja de serlo.</summary>
    public void SetTip(int side, bool tip)
    {
        if (tip && Sides.Count(s => !s.IsTip) <= 3) throw new ArgumentException("La pieza necesita al menos tres lados.");
        Sides = [.. Sides.Select((s, i) => i == side ? s with { IsTip = tip, Drawn = null } : s)];
        if (tip && FoldSide == side) FoldSide = null;
    }

    /// <summary>Un clic en el borde: pone un piquete, o quita el que haya ahí. En una rayita propuesta, la acepta. Devuelve si queda puesto.</summary>
    public bool ToggleNotch(Vec2 at, double reachMm)
    {
        if (Notches.Count > 0 && Notches.MinBy(p => p.DistanceTo(at)) is var near && near.DistanceTo(at) <= reachMm)
        {
            Notches = [.. Notches.Where(p => p != near)];
            return false;
        }
        if (Marks.Count > 0 && Marks.MinBy(p => p.DistanceTo(at)) is var mark && mark.DistanceTo(at) <= reachMm)
        {
            (Notches, Marks) = ([.. Notches, mark], [.. Marks.Where(p => p != mark)]);
            return true;
        }
        var edge = Sides.Select(s => Polyline.Closest(s.Path, at)).MinBy(h => h.Distance).Point;
        Notches = [.. Notches, edge];
        return true;
    }

    /// <summary>Pone como piquetes todas las rayitas propuestas.</summary>
    public void AcceptMarks() => (Notches, Marks) = ([.. Notches, .. Marks], []);

    /// <summary>Descarta las rayitas propuestas.</summary>
    public void DropMarks() => Marks = [];

    /// <summary>La costura de ese lado vuelve a ser la que se lee en la foto.</summary>
    public void Forget(int side) => Sides = [.. Sides.Select((s, i) => i == side && s.Drawn is not null ? s with { Drawn = null, IsStraight = OutlineSides.LooksStraight(s) } : s)];

    /// <summary>Cómo está la pieza ahora, para poder volver. El nombre no cuenta: escribirlo no es un cambio que se deshaga.</summary>
    internal Action Remember()
    {
        var (s, m, n, k, z, f, g, i) = (Sides, margins.ToArray(), Notches, Marks, Smoothed, FoldSide, Grain, Included);
        return () =>
        {
            (Sides, margins, Notches, Marks, Smoothed, Grain, Included) = (s, [.. m], n, k, z, g, i);
            FoldSide = f;
        };
    }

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
            // Si la costura se ha puesto a mano, se queda donde está y es el corte el que se mueve (1.1.0).
            Sides = [.. Sides.Select((s, k) => k == i && s.Drawn is null ? s with { Seam = null } : s)];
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
        [.. SeamInside.Plan(Sides, [.. margins.Select((m, i) => i == FoldSide ? 0 : m)]).Paths.SelectMany(p => p?.Skip(1) ?? [])];

    internal void Scale(double factor)
    {
        Sides = [.. Sides.Select(s => s.Scaled(factor))];
        (Notches, Marks, Smoothed) = ([.. Notches.Select(p => p * factor)], [.. Marks.Select(p => p * factor)], [.. Smoothed.Select(p => p * factor)]);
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

    /// <summary>Las esquinas del folio en esa otra foto, si se han puesto a mano (1.1.1).</summary>
    public IReadOnlyList<Vec2>? SecondCorners { get; set; }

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

    private readonly Stack<Action> undo = new(), redo = new();

    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    /// <summary>Hace un cambio en las piezas que se puede deshacer. Si falla, se queda todo como estaba.</summary>
    public void Do(Action change)
    {
        var back = Remember();
        try
        {
            change();
        }
        catch
        {
            back();
            throw;
        }
        undo.Push(back);
        redo.Clear();
    }

    public void Undo() => Swap(undo, redo);

    public void Redo() => Swap(redo, undo);

    private void Swap(Stack<Action> from, Stack<Action> to)
    {
        if (from.Count == 0) return;
        to.Push(Remember());
        from.Pop()();
    }

    private Action Remember()
    {
        var (plane, drift) = (Plane, Drift);
        Action[] pieces = [.. Pieces.Select(p => p.Remember())];
        return () =>
        {
            (Plane, Drift) = (plane, drift);
            foreach (var back in pieces) back();
        };
    }

    /// <summary>Lee la foto con lo que se ha dicho. Tarda unos segundos: no hay que llamarlo desde la ventana directamente.</summary>
    public void Read()
    {
        (Problem, UsesBoth, Drift) = (null, false, null);
        undo.Clear();
        redo.Clear();
        PhotoReading? read = null;
        if (Scale is PhotoScale.Sheet sheet && Second is { } second)
            try
            {
                read = PhotoReader.ReadPair(Photo, second, sheet, camera, SecondCorners);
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
            var usual = MarginFinder.Proposed(margins);
            var strokes = p.Strokes.Select(m => sides.Select(s => Polyline.Closest(s.Path, m)).MinBy(h => h.Distance).Point).Where(m => usual is not null && !MarkFinder.FollowsSeam(sides, usual, m));
            Vec2[] marks = usual is null ? [] : [.. MarkFinder.Of(Photo, read.Plane, sides, usual).Concat(strokes).Where(m => !p.Notches.Any(q => q.DistanceTo(m) < 6))];
            marks = [.. marks.Where((m, k) => !marks.Take(k).Any(q => q.DistanceTo(m) < 6))];
            return new DigitizedPiece($"Pieza {i + 1}", sides, usual, p) { Marks = marks };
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

    /// <summary>Esta foto no se puede leer: se dice, y no salen piezas de ella.</summary>
    internal void Fail(string why) => (Problem, HasScale, UsesBoth, Drift, Plane, SheetCorners, Pieces) = (why, false, false, null, Provisional(Photo), null, []);

    /// <summary>La otra foto no servía: lo leído es solo de esta, y no hay nada que avisar.</summary>
    internal void ForgetSecond()
    {
        (Second, SecondCorners) = (null, null);
        if (HasScale) Problem = null;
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
