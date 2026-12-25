using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Una de las fotos que se están digitalizando a la vez (1.1.1), con lo que se ha leído de ella.</summary>
public sealed class PhotoEntry
{
    internal PhotoEntry(string name, PhotoImage photo, CameraGuess? camera, PhotoScale? scale) => (Name, Session, Scale) = (name, new PhotoSession(photo, camera), scale);

    public string Name { get; }

    public PhotoSession Session { get; }

    /// <summary>Cómo se sabe el tamaño en esta foto.</summary>
    public PhotoScale? Scale { get; set; }

    /// <summary>Otra foto de las mismas piezas: las medidas salen de las dos.</summary>
    public PhotoEntry? Helper { get; internal set; }

    /// <summary>La foto a la que ayuda esta. Sus piezas se crean desde aquella.</summary>
    public PhotoEntry? Helps { get; internal set; }

    /// <summary>Tiene piezas de esa otra foto, que ya no necesita ayuda: esas salen sin marcar.</summary>
    public PhotoEntry? Repeats { get; internal set; }

    /// <summary>El usuario ha dicho que son otras piezas: no se vuelve a juntar sola.</summary>
    internal bool Apart { get; set; }

    /// <summary>Qué pieza de la otra foto es cada una de estas.</summary>
    internal IReadOnlyList<(int Mine, int Theirs)> Same { get; set; } = [];

    /// <summary>Las piezas que se van a crear desde esta foto.</summary>
    public IReadOnlyList<DigitizedPiece> Wanted => Helps is null && Session.HasScale ? [.. Session.Pieces.Where(p => p.Included)] : [];

    /// <summary>La que ayuda enseña los nombres de la otra.</summary>
    public void TakeNames()
    {
        if (Helps is null) return;
        foreach (var (mine, theirs) in Same)
            if (mine < Session.Pieces.Count && theirs < Helps.Session.Pieces.Count) Session.Pieces[mine].Name = Helps.Session.Pieces[theirs].Name;
    }
}

/// <summary>
/// Varias fotos a la vez (1.1.1). Cada una pone sus piezas; si dos son de las mismas, se juntan solas para medir mejor. Todo lo que lee tarda: no hay que
/// llamarlo desde la ventana directamente.
/// </summary>
public sealed class PhotoBatch
{
    /// <summary>
    /// Lo que se separan de media los contornos de una misma pieza en dos fotos, como mucho. En las fotos de verdad sale por debajo de 1,7 mm, y el 0,8 % de
    /// su tamaño; dos piezas parecidas, como las dos mangas, pasan de 4,5 mm y del 2,5 %.
    /// </summary>
    private const double SameMm = 3, SameShare = 0.015;

    private readonly List<PhotoEntry> entries = [];

    public IReadOnlyList<PhotoEntry> Entries => entries;

    public PhotoEntry Add(string name, PhotoImage photo, CameraGuess? camera, PhotoScale? scale)
    {
        var entry = new PhotoEntry(name, photo, camera, scale);
        entries.Add(entry);
        return entry;
    }

    /// <summary>Quita una foto. Devuelve las que contaban con ella, que hay que volver a leer.</summary>
    public IReadOnlyList<PhotoEntry> Remove(PhotoEntry entry)
    {
        entries.Remove(entry);
        PhotoEntry[] touched = [.. entries.Where(e => e.Helper == entry || e.Helps == entry || e.Repeats == entry)];
        foreach (var e in touched)
        {
            e.Helper = e.Helper == entry ? null : e.Helper;
            Free(e);
        }
        return touched;
    }

    /// <summary>
    /// Lee esas fotos, junta las que son de las mismas piezas y pone nombre a las que no lo tienen. <paramref name="taken"/>: los nombres que ya hay en el
    /// patrón. <paramref name="done"/>: cuántas van; se llama desde otros hilos.
    /// </summary>
    public void Read(IReadOnlyList<PhotoEntry> which, IReadOnlySet<string> taken, Action<int>? done = null)
    {
        // Si cambia la que ayuda, cambia también la otra.
        PhotoEntry[] list = [.. which.Concat(which.Select(e => e.Helps).OfType<PhotoEntry>()).Distinct()];
        var name = Naming(taken);
        var count = 0;
        Parallel.ForEach(list, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) }, e =>
        {
            ReadOne(e);
            done?.Invoke(Interlocked.Increment(ref count));
        });
        foreach (var e in list)
        {
            // Con otro tamaño, puede que ya no casen.
            if (e.Helper is not null && !e.Session.UsesBoth) Unlink(e);
            if (e.Repeats is not null) Free(e);
        }
        foreach (var e in list) Match(e);
        name(null);
    }

    /// <summary>
    /// Apunta cómo se llaman las piezas ahora. Lo que devuelve se llama al acabar: las fotos que se hayan vuelto a leer (al juntar una, también la otra)
    /// recuperan sus nombres, y las piezas nuevas reciben el suyo; también las de la foto que se le diga.
    /// </summary>
    private Action<PhotoEntry?> Naming(IReadOnlySet<string> taken)
    {
        var before = entries.ToDictionary(e => e, e => e.Session.Pieces);
        var names = before.ToDictionary(b => b.Key, b => b.Value.Select(p => p.Name).ToArray());
        return fresh =>
        {
            if (fresh is not null) names.Remove(fresh);
            Name([.. entries.Where(e => e == fresh || !ReferenceEquals(e.Session.Pieces, before[e]))], names, taken);
        };
    }

    /// <summary>Son otras piezas: cada foto pone las suyas.</summary>
    public void Separate(PhotoEntry entry, IReadOnlySet<string> taken)
    {
        var (main, name) = (entry.Helps, Naming(taken));
        entry.Apart = true;
        Free(entry);
        if (main is not null)
        {
            main.Helper = null;
            ReadOne(main);
        }
        // Si ayudaba a otra, los nombres que enseñaba eran los de aquella.
        name(main is null ? null : entry);
    }

    /// <summary>Son las mismas piezas: <paramref name="helper"/> ayuda a medir las de <paramref name="main"/>. Devuelve por qué no se puede, o null.</summary>
    public string? Join(PhotoEntry main, PhotoEntry helper, IReadOnlySet<string> taken)
    {
        if (main == helper) return null;
        if (main.Scale is not PhotoScale.Sheet || helper.Scale is not PhotoScale.Sheet) return "Para juntar dos fotos, las dos tienen que llevar su folio.";
        var (name, helped) = (Naming(taken), helper.Helps is not null);
        foreach (var e in new[] { main, helper }.SelectMany(e => new[] { e, e.Helper, e.Helps }).OfType<PhotoEntry>().Distinct().ToArray()) Loosen(e);
        Link(main, helper, Shared(main, helper));
        if (!main.Session.UsesBoth) Unlink(main);
        name(helped && main.Helper is null ? helper : null);
        if (main.Helper is not null)
        {
            helper.Apart = false;
            return null;
        }
        return $"En «{helper.Name}» no salen las mismas piezas que en «{main.Name}».";

        void Loosen(PhotoEntry e)
        {
            var alone = e != main && e.Helper is not null;
            e.Helper = null;
            Free(e);
            if (alone) ReadOne(e);
        }
    }

    /// <summary>Lo que se va a crear, con la foto de la que sale cada pieza.</summary>
    public IReadOnlyList<(PhotoEntry Entry, PhotoPieceRequest Request)> Requests() => [.. entries.Where(e => e.Helps is null && e.Session.HasScale).SelectMany(e => e.Session.Requests().Select(r => (e, r)))];

    private static void ReadOne(PhotoEntry entry)
    {
        entry.Session.Scale = entry.Scale;
        entry.Session.Second = entry.Helper?.Session.Photo;
        entry.Session.SecondCorners = (entry.Helper?.Scale as PhotoScale.Sheet)?.Corners;
        try
        {
            entry.Session.Read();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            // Una foto rara no puede parar a las demás.
            entry.Session.Fail("Esta foto no se puede leer. Prueba con otra hecha desde arriba, con el papel entero.");
        }
    }

    /// <summary>Deja de ser de otra foto, y sus piezas vuelven a contar.</summary>
    private static void Free(PhotoEntry entry)
    {
        if (entry.Helps is null && entry.Repeats is null) return;
        (entry.Helps, entry.Repeats, entry.Same) = (null, null, []);
        foreach (var piece in entry.Session.Pieces) piece.Included = true;
    }

    private static void Link(PhotoEntry main, PhotoEntry helper, IReadOnlyList<(int A, int B)> same)
    {
        (main.Helper, helper.Helps, helper.Same) = (helper, main, [.. same.Select(s => (s.B, s.A))]);
        ReadOne(main);
    }

    /// <summary>No casan: la primera se queda con lo suyo.</summary>
    private static void Unlink(PhotoEntry main)
    {
        if (main.Helper is { } helper) Free(helper);
        main.Helper = null;
        main.Session.ForgetSecond();
    }

    private static bool Usable(PhotoEntry e) => e is { Apart: false, Helps: null, Repeats: null, Session: { HasScale: true, Pieces.Count: > 0 } };

    /// <summary>Busca otra foto con las mismas piezas que esta.</summary>
    private void Match(PhotoEntry entry)
    {
        if (!Usable(entry) || entry.Helper is not null) return;
        foreach (var other in entries.Where(o => o != entry && Usable(o)))
        {
            var same = Shared(other, entry);
            if (same.Count == 0) continue;
            var (mine, theirs) = (entry.Session.Pieces.Count, other.Session.Pieces.Count);
            // Se juntan si las dos llevan su folio, una tiene todas las piezas de la otra y no se pierde nada de lo hecho a mano.
            if (entry.Scale is PhotoScale.Sheet && other.Scale is PhotoScale.Sheet && same.Count == Math.Min(mine, theirs) && other.Helper is null && !other.Session.CanUndo && !entry.Session.CanUndo)
            {
                var first = theirs > mine || (theirs == mine && entries.IndexOf(other) < entries.IndexOf(entry));
                var (main, helper) = first ? (other, entry) : (entry, other);
                Link(main, helper, first ? same : [.. same.Select(s => (s.B, s.A))]);
                if (main.Session.UsesBoth) return;
                Unlink(main);
                same = Shared(other, entry);
            }
            entry.Repeats = other;
            foreach (var (_, b) in same) entry.Session.Pieces[b].Included = false;
            return;
        }
    }

    /// <summary>Las piezas que están en las dos fotos.</summary>
    private static List<(int A, int B)> Shared(PhotoEntry a, PhotoEntry b)
    {
        Shape[] mine = [.. a.Session.Pieces.Select(Shape.Of)], theirs = [.. b.Session.Pieces.Select(Shape.Of)];
        var same = new List<(int A, int B)>();
        for (var i = 0; i < mine.Length; i++)
        {
            (int At, double Gap)? best = null;
            for (var k = 0; k < theirs.Length; k++)
            {
                if (same.Any(s => s.B == k) || !mine[i].Resembles(theirs[k])) continue;
                var gap = Math.Max(RigidFit.Best(theirs[k].Ring, mine[i].Ring).Gap, RigidFit.Best(mine[i].Ring, theirs[k].Ring).Gap);
                if (gap <= Math.Min(SameMm, SameShare * mine[i].Size) && (best is null || gap < best.Value.Gap)) best = (k, gap);
            }
            if (best is { } found) same.Add((i, found.At));
        }
        return same;
    }

    private void Name(IReadOnlyList<PhotoEntry> which, Dictionary<PhotoEntry, string[]> before, IReadOnlySet<string> taken)
    {
        var used = taken.Concat(entries.Except(which).SelectMany(e => e.Session.Pieces).Select(p => p.Name)).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        // Primero los que ya lo tenían: volver a leer una foto no cambia los nombres si salen las mismas piezas.
        PhotoEntry[] order = [.. which.OrderBy(entries.IndexOf)];
        var kept = order.Where(e => before.TryGetValue(e, out var old) && old.Length == e.Session.Pieces.Count && e.Helps is null).ToHashSet();
        foreach (var e in kept)
            for (var i = 0; i < before[e].Length; i++) used.Add(e.Session.Pieces[i].Name = before[e][i]);
        var number = 0;
        foreach (var piece in order.Where(e => !kept.Contains(e) && e.Helps is null).SelectMany(e => e.Session.Pieces))
        {
            do number++;
            while (used.Contains($"Pieza {number}"));
            used.Add(piece.Name = $"Pieza {number}");
        }
        foreach (var e in entries) e.TakeNames();
    }

    /// <summary>Un contorno y lo que lo distingue de otro sin tener que ponerlos encima.</summary>
    private sealed record Shape(Vec2[] Ring, double Size, double[] Reach)
    {
        public static Shape Of(DigitizedPiece piece)
        {
            Vec2[] ring = [.. piece.Sides.SelectMany(s => s.Path.Skip(1))];
            var middle = Polygon.Centroid(ring);
            double[] far = [.. PaperFinder.Even(ring, Polygon.Perimeter(ring) / 200).Select(p => p.DistanceTo(middle)).Order()];
            return new Shape(ring, Math.Sqrt(Math.Abs(Polygon.SignedArea(ring))), [.. Enumerable.Range(0, 41).Select(i => far[(int)Math.Round(i / 40.0 * (far.Length - 1))])]);
        }

        /// <summary>Comparar de verdad cuesta una décima de segundo: antes se mira si su borde está igual de lejos del centro.</summary>
        public bool Resembles(Shape other) => Math.Abs(Size - other.Size) < 0.06 * Size && Reach.Zip(other.Reach, (a, b) => Math.Abs(a - b)).Average() < 2 * SameMm;
    }
}
