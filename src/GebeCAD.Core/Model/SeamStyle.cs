namespace GebeCAD.Core.Model;

/// <summary>Formas de la esquina del margen, con los mismos tipos que en el oficio.</summary>
public enum CornerKind
{
    /// <summary>Los dos cortes se prolongan hasta cruzarse.</summary>
    Regular,

    /// <summary>Biselada: recta de una prolongación de la costura a la otra.</summary>
    Slant,

    /// <summary>Inglete: recta a escuadra con la mitad del ángulo, dejando un margen en la esquina.</summary>
    Miter,

    /// <summary>Doble inglete: dos rectas; se dice cuánto se recorta de cada lado.</summary>
    DoubleMiter,

    /// <summary>Pestaña: un rectángulo que sigue a la línea.</summary>
    Tab,

    /// <summary>Prolongación: como la pestaña, pero acaba en punta.</summary>
    Extension,

    /// <summary>Espejo: al doblar el margen por la línea, casa con el lado de al lado.</summary>
    Mirrored,

    /// <summary>Marco: al doblar los dos márgenes se juntan en la mitad del ángulo, como un cuadro.</summary>
    Frame,

    /// <summary>Escalón a escuadra con una de las líneas, donde cambia el margen.</summary>
    PerpendicularStep,

    /// <summary>Escalón por la mitad del ángulo, donde cambia el margen.</summary>
    BisectStep,

    /// <summary>Cuadrada: el margen de la línea acaba a escuadra con ella.</summary>
    Squared,

    /// <summary>Casar: el margen de la línea acaba con la misma forma que el de la otra pieza.</summary>
    MatchSeam,

    /// <summary>Casar cuadrada: acaba a escuadra y con el mismo largo que el de la otra pieza.</summary>
    MatchSquared,

    /// <summary>Sobre (0.54): como el marco, pero la unión va a donde se juntan de verdad los dos bordes doblados.</summary>
    Envelope,

    /// <summary>Escalón inclinado (0.54): a escuadra con una línea y en diagonal por la otra.</summary>
    SlantStep,

    /// <summary>Espejo recortado (0.54): el espejo sin lo que sobresale.</summary>
    TrimmedMirror,
}

/// <summary>Piquetes en la esquina del margen.</summary>
public enum CornerNotch
{
    None,

    /// <summary>A escuadra desde la esquina de la costura hasta cada corte.</summary>
    Perpendicular,

    /// <summary>Donde la prolongación de cada costura llega al otro corte.</summary>
    Extension,
}

/// <summary>
/// Esquina del margen en un punto del contorno. <c>LineId</c>: línea a la que se refiere (pestaña, espejo, cuadrada,
/// escalón…); 0 = la que llega a la esquina. <c>SizeMm</c> y <c>Size2Mm</c>: sus medidas, según el tipo. Las de casar guardan la
/// esquina y la línea de la otra pieza.
/// </summary>
public readonly record struct SeamCorner(int PointId, CornerKind Kind, double SizeMm = 0, double Size2Mm = 0, int LineId = 0,
    CornerNotch Notch = CornerNotch.None, int NotchType = 1, int MatchPieceId = 0, int MatchPointId = 0, int MatchLineId = 0)
{
    public bool IsMatch => Kind is CornerKind.MatchSeam or CornerKind.MatchSquared;

    /// <summary>¿Se refiere a una de las dos líneas de la esquina?</summary>
    public static bool UsesLine(CornerKind kind) => kind is CornerKind.SlantStep or CornerKind.TrimmedMirror or CornerKind.Tab or CornerKind.Extension or CornerKind.Mirrored
        or CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.Squared or CornerKind.MatchSeam or CornerKind.MatchSquared;
}

/// <summary>Margen en cuña: de una medida en el inicio de la línea a otra en su final.</summary>
public readonly record struct SeamTaper(int LineId, double StartMm, double EndMm);

/// <summary>Margen de una línea del borde de un hueco (0.54).</summary>
public readonly record struct HoleSeam(int LineId, double SeamMm);

/// <summary>
/// Texto que sigue una línea (0.54). <c>At</c>: dónde va su centro, de 0 (principio de la línea) a 1 (final). <c>OtherSide</c>: por el lado contrario al de
/// costumbre. Admite los mismos comodines que una anotación.
/// </summary>
public readonly record struct LineText(int LineId, string Text, double HeightMm, double At, bool OtherSide = false);

/// <summary>Lo especial del borde de una pieza: esquinas, cuñas, si se quitan de la vista y, si es simétrica (0.49), por dónde va el lomo.</summary>
public sealed record SeamStyle(IReadOnlyList<SeamCorner> Corners, IReadOnlyList<SeamTaper> Tapers, bool CornersOff = false, bool Hidden = false)
{
    public static SeamStyle None { get; } = new([], []);

    /// <summary>Línea del contorno que hace de lomo: la pieza es simétrica y solo se guarda media. 0 si no lo es.</summary>
    public int MirrorLineId { get; init; }

    /// <summary>Líneas de dentro que van solo en la mitad dibujada, no en la otra.</summary>
    public IReadOnlyList<int> OneSide { get; init; } = [];

    /// <summary>Margen de los huecos de dentro (0.54): una entrada por cada línea que lo lleva.</summary>
    public IReadOnlyList<HoleSeam> HoleSeams { get; init; } = [];

    /// <summary>Textos que siguen una línea de la pieza (0.54).</summary>
    public IReadOnlyList<LineText> LineTexts { get; init; } = [];

    public double HoleSeamOf(int lineId)
    {
        foreach (var s in HoleSeams) if (s.LineId == lineId) return s.SeamMm;
        return 0;
    }

    public bool Equals(SeamStyle? o) => o is not null && CornersOff == o.CornersOff && Hidden == o.Hidden && Corners.SequenceEqual(o.Corners) && Tapers.SequenceEqual(o.Tapers)
        && MirrorLineId == o.MirrorLineId && OneSide.SequenceEqual(o.OneSide) && HoleSeams.SequenceEqual(o.HoleSeams) && LineTexts.SequenceEqual(o.LineTexts);

    public override int GetHashCode() => HashCode.Combine(Corners.Count, Tapers.Count, CornersOff, Hidden, MirrorLineId, OneSide.Count, HoleSeams.Count + 31 * LineTexts.Count);

    /// <summary>Pone esa esquina en lugar de la que hubiera en su punto; una normal y sin piquete es no tener ninguna.</summary>
    public SeamStyle With(SeamCorner corner)
    {
        var rest = Corners.Where(c => c.PointId != corner.PointId);
        return this with { Corners = corner is { Kind: CornerKind.Regular, Notch: CornerNotch.None } ? rest.ToArray() : [.. rest, corner] };
    }

    public SeamStyle With(SeamTaper taper) => this with { Tapers = [.. Tapers.Where(t => t.LineId != taper.LineId), taper] };

    public SeamTaper? TaperOf(int lineId)
    {
        foreach (var t in Tapers) if (t.LineId == lineId) return t;
        return null;
    }

    /// <summary>Lo mismo para otros puntos y líneas (al copiar, mover o reflejar la pieza).</summary>
    public SeamStyle Mapped(Func<int, int> point, Func<int, int> line) => this with
    {
        Corners = Corners.Select(c => c with { PointId = point(c.PointId), LineId = c.LineId == 0 ? 0 : line(c.LineId) }).ToArray(),
        Tapers = Tapers.Select(t => t with { LineId = line(t.LineId) }).ToArray(),
        MirrorLineId = MirrorLineId == 0 ? 0 : line(MirrorLineId),
        OneSide = OneSide.Select(line).ToArray(),
        HoleSeams = HoleSeams.Select(s => s with { LineId = line(s.LineId) }).ToArray(),
        LineTexts = LineTexts.Select(t => t with { LineId = line(t.LineId) }).ToArray(),
    };

    /// <summary>Junta lo de dos piezas (o de dos mitades).</summary>
    public SeamStyle Merged(SeamStyle other) => this with { Corners = [.. Corners, .. other.Corners], Tapers = [.. Tapers, .. other.Tapers],
        MirrorLineId = MirrorLineId != 0 ? MirrorLineId : other.MirrorLineId, OneSide = [.. OneSide, .. other.OneSide],
        HoleSeams = [.. HoleSeams, .. other.HoleSeams.Where(s => HoleSeams.All(x => x.LineId != s.LineId))],
        LineTexts = [.. LineTexts, .. other.LineTexts] };
}

/// <summary>Fila de la tabla de costuras: las líneas que se llaman así llevan ese margen.</summary>
public readonly record struct SeamRow(string Name, double SeamMm)
{
    public const int MaxRows = 200;

    public static string? Validate(IReadOnlyList<SeamRow> rows)
    {
        if (rows.Count > MaxRows) return $"La tabla de costuras tiene como mucho {MaxRows} filas.";
        foreach (var r in rows)
        {
            if (string.IsNullOrWhiteSpace(r.Name)) return "Escribe el nombre de línea de cada fila.";
            if (LineEntity.ValidateName(r.Name) is { } name) return name;
            if (PieceEntity.ValidateSeam(r.SeamMm) is { } seam) return seam;
        }
        return rows.GroupBy(r => r.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice
            ? $"«{twice.Key}» está dos veces en la tabla." : null;
    }

    /// <summary>«BAJO|40»: para los ajustes del usuario.</summary>
    public string ToText() => $"{Name}|{SeamMm.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}";

    public static IReadOnlyList<SeamRow> Parse(IReadOnlyList<string>? texts)
    {
        var rows = new List<SeamRow>();
        foreach (var text in texts ?? [])
        {
            var cut = text.LastIndexOf('|');
            if (cut <= 0 || !double.TryParse(text[(cut + 1)..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mm)) return [];
            rows.Add(new SeamRow(text[..cut], mm));
        }
        return Validate(rows) is null ? rows : [];
    }
}
