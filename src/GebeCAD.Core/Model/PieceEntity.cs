using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Tramo del contorno de una pieza: una línea, recorrida al derecho o al revés.</summary>
public readonly record struct PieceEdge(int LineId, bool Reversed);

/// <summary>
/// Piquete: sobre una línea del contorno, a una distancia a lo largo de ella desde su inicio.
/// <c>Bisector</c>: en una esquina (extremo de la línea), el corte va por la mitad del ángulo.
/// <c>Type</c>: su número en la tabla de piquetes (desde 1). <c>AngleDeg</c>: inclinación respecto a la perpendicular al
/// borde. <c>CrossLineId</c>: línea que cruza el contorno en ese sitio (0 = ninguna); el piquete sigue al cruce.
/// <c>Grade</c>: cómo se mueve por la línea en las otras tallas (null: a la misma distancia del principio).
/// </summary>
public readonly record struct Notch(int LineId, double AlongMm, bool Bisector = false, int Type = 1, double AngleDeg = 0, int CrossLineId = 0, NotchGrade? Grade = null);

/// <summary>Escalado de un piquete (0.36): desde qué punta de su línea se mide y cuánto crece esa distancia (mm) en cada salto de talla.</summary>
public sealed record NotchGrade(bool FromEnd, IReadOnlyList<double> Steps)
{
    public bool Equals(NotchGrade? o) => o is not null && FromEnd == o.FromEnd && Steps.SequenceEqual(o.Steps);

    public override int GetHashCode() => HashCode.Combine(FromEnd, Steps.Count);
}

/// <summary>
/// Taladro: marca dentro de la pieza (centro y diámetro en mm). <c>Grade</c> (0.46): cuánto se mueve en cada salto de talla, como
/// un punto; null si se queda quieto.
/// </summary>
public readonly record struct Drill(Vec2 Position, double DiameterMm, IReadOnlyList<Vec2>? Grade = null)
{
    /// <summary>En una pieza simétrica, solo en la mitad dibujada (0.54).</summary>
    public bool OneSide { get; init; }

    public bool Equals(Drill o) => Position == o.Position && DiameterMm == o.DiameterMm && OneSide == o.OneSide
        && (Grade is null ? o.Grade is null : o.Grade is not null && Grade.SequenceEqual(o.Grade));

    public override int GetHashCode() => HashCode.Combine(Position, DiameterMm, Grade?.Count ?? -1, OneSide);

    /// <summary>El taladro movido con su pieza: la regla gira o se refleja con ella.</summary>
    public Drill Moved(Func<Vec2, Vec2> apply, Func<Vec2, Vec2> linear) =>
        this with { Position = apply(Position), Grade = Grade?.Select(linear).ToArray() };
}

/// <summary>
/// Texto dentro de la pieza. Admite los comodines «{pieza}» (nombre) y «{talla}» (talla base).
/// <c>AngleDeg</c>: dirección del texto desde la horizontal (gira con la pieza).
/// </summary>
public readonly record struct Annotation(Vec2 Position, string Text, double HeightMm, double AngleDeg)
{
    /// <summary>Nota puesta por una herramienta (la de un fruncido), no un texto propio.</summary>
    public bool IsAutomatic => Text.Contains("{fruncido", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Línea dibujada dentro de una pieza (cadera, centro…). <c>Fold</c>: es la línea de lomo.</summary>
public readonly record struct InternalLine(int LineId, bool Fold);

/// <summary>Hacia qué pata se plancha la pinza.</summary>
public enum DartPress
{
    TowardA,
    TowardB,
}

/// <summary>
/// Marca de pinza: dos tramos rectos seguidos del contorno que se unen en el ápice. La pata A es la que la pieza
/// recorre antes del ápice; la B, la que sale de él. No guarda medidas: se calculan de los puntos.
/// </summary>
public readonly record struct Dart(int ApexPointId, int LegALineId, int LegBLineId, DartPress Press);

/// <summary>Tipo de pliegue: plano (de cuchillo), hueco o encontrado.</summary>
public enum PleatKind
{
    Knife,
    Box,
    Inverted,
}

/// <summary>Recorrido del pliegue: de borde a borde, de un borde a un punto interior, cosido hasta una altura, o flotante.</summary>
public enum PleatReach
{
    EdgeToEdge,
    ToPoint,
    Sewn,
    Floating,
}

/// <summary>Hacia qué lado se plancha el pliegue: hacia la parte que se quedó o hacia la que se movió al abrir.</summary>
public enum PleatSide
{
    TowardFixed,
    TowardMoved,
}

/// <summary>
/// Marca de pliegue. <c>LineIds</c>: sus líneas internas en orden a través de la apertura (la primera, en el lado
/// que se quedó). Las profundidades en mm; <c>DepthEndMm</c> en el otro extremo si es cónico.
/// </summary>
public sealed record Pleat(PleatKind Kind, PleatReach Reach, double DepthMm, double? DepthEndMm, double? SewnMm, PleatSide Side, IReadOnlyList<int> LineIds)
{
    public bool Equals(Pleat? o) =>
        o is not null && Kind == o.Kind && Reach == o.Reach && DepthMm == o.DepthMm && DepthEndMm == o.DepthEndMm && SewnMm == o.SewnMm
        && Side == o.Side && LineIds.SequenceEqual(o.LineIds);

    public override int GetHashCode() => HashCode.Combine(Kind, Reach, DepthMm, Side, LineIds.Count);
}

/// <summary>
/// Marca de fruncido: tramo del contorno de <c>StartPointId</c> a <c>EndPointId</c> (en el sentido de la pieza) que
/// se frunce hasta <c>FinalMm</c>. <c>TargetLineId</c>: línea donde se cose (solo para avisar si deja de medir eso).
/// </summary>
public sealed record Gather(int StartPointId, int EndPointId, double FinalMm, int? TargetLineId, IReadOnlyList<int> BastingLineIds)
{
    public bool Equals(Gather? o) =>
        o is not null && StartPointId == o.StartPointId && EndPointId == o.EndPointId && FinalMm == o.FinalMm && TargetLineId == o.TargetLineId
        && BastingLineIds.SequenceEqual(o.BastingLineIds);

    public override int GetHashCode() => HashCode.Combine(StartPointId, EndPointId, FinalMm);
}

/// <summary>Pieza de patrón. Inmutable: los comandos sustituyen la pieza entera.</summary>
public sealed class PieceEntity : IEquatable<PieceEntity>
{
    public const double DefaultSeamMm = 10;
    public const int MaxNameLength = 200;
    public const double MaxSeamMm = 1000;

    public PieceEntity(int id, string name, IReadOnlyList<PieceEdge> edges, IReadOnlyList<double> seamMm,
        IReadOnlyList<Notch> notches, Vec2 grainStart, Vec2 grainEnd, IReadOnlyList<InternalLine>? internals = null,
        IReadOnlyList<Drill>? drills = null, IReadOnlyList<Annotation>? annotations = null, IReadOnlyList<Dart>? darts = null,
        IReadOnlyList<Pleat>? pleats = null, IReadOnlyList<Gather>? gathers = null, SeamStyle? style = null)
    {
        if (edges.Count == 0 || seamMm.Count != edges.Count)
            throw new ArgumentException("Cada tramo de la pieza necesita su margen.");
        Id = id;
        Name = name;
        Edges = edges.ToArray();
        SeamMm = seamMm.ToArray();
        Notches = notches.ToArray();
        GrainStart = grainStart;
        GrainEnd = grainEnd;
        Internals = internals?.ToArray() ?? [];
        Drills = drills?.ToArray() ?? [];
        Annotations = annotations?.ToArray() ?? [];
        Darts = darts?.Where(IsDartShape).ToArray() ?? [];
        Pleats = pleats?.Where(p => p.LineIds.Count > 0 && p.LineIds.All(UsesInternal)).ToArray() ?? [];
        Gathers = gathers?.ToArray() ?? [];
        this.style = style;
    }

    private readonly SeamStyle? style;

    /// <summary>Esquinas especiales del margen, márgenes en cuña y si se ven (0.31).</summary>
    public SeamStyle Style => style ?? SeamStyle.None;

    /// <summary>¿Se dijo su estilo al crearla? Si no, al sustituir a otra versión de la pieza conserva el de aquella.</summary>
    internal bool HasStyle => style is not null;

    public PieceEntity WithStyle(SeamStyle style) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts, Pleats, Gathers, style);

    /// <summary>¿Las patas son dos tramos seguidos del contorno (B justo después de A)?</summary>
    private bool IsDartShape(Dart d)
    {
        var a = EdgeIndexOf(d.LegALineId);
        var b = EdgeIndexOf(d.LegBLineId);
        return a >= 0 && b >= 0 && Edges.Count >= 3 && b == (a + 1) % Edges.Count;
    }

    public const double MinDrillMm = 0.5;
    public const double MaxDrillMm = 50;
    public const double MinTextMm = 2;
    public const double MaxTextMm = 200;
    public const int MaxTextLength = 200;

    /// <summary>Taladros de la pieza.</summary>
    public IReadOnlyList<Drill> Drills { get; }

    /// <summary>Textos de la pieza.</summary>
    public IReadOnlyList<Annotation> Annotations { get; }

    public int Id { get; }
    public string Name { get; }
    public IReadOnlyList<PieceEdge> Edges { get; }
    public IReadOnlyList<double> SeamMm { get; }
    public IReadOnlyList<Notch> Notches { get; }
    public Vec2 GrainStart { get; }
    public Vec2 GrainEnd { get; }

    /// <summary>Líneas internas de la pieza (no forman parte del contorno).</summary>
    public IReadOnlyList<InternalLine> Internals { get; }

    /// <summary>Pinzas de la pieza.</summary>
    public IReadOnlyList<Dart> Darts { get; }

    /// <summary>Pliegues de la pieza.</summary>
    public IReadOnlyList<Pleat> Pleats { get; }

    /// <summary>Fruncidos de la pieza.</summary>
    public IReadOnlyList<Gather> Gathers { get; }

    /// <summary>Tramo del contorno que hace de lomo si la pieza es simétrica (0.49), o 0.</summary>
    public int MirrorLineId => Style.MirrorLineId is var id && id != 0 && UsesLine(id) ? id : 0;

    /// <summary>¿La línea es un tramo del contorno?</summary>
    public bool UsesLine(int lineId) => Edges.Any(e => e.LineId == lineId);

    /// <summary>¿La línea es una línea interna de la pieza?</summary>
    public bool UsesInternal(int lineId) => Internals.Any(i => i.LineId == lineId);

    public int EdgeIndexOf(int lineId) => Edges.ToList().FindIndex(e => e.LineId == lineId);

    public PieceEntity WithName(string name) => new(Id, name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts, Pleats, Gathers, style);
    /// <summary>Con otros márgenes. Una línea que cambia de margen deja de ir en cuña.</summary>
    public PieceEntity WithSeams(IReadOnlyList<double> seams) => new(Id, Name, Edges, seams, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts, Pleats, Gathers,
        style is null || style.Tapers.Count == 0 ? style
        : style with { Tapers = style.Tapers.Where(t => EdgeIndexOf(t.LineId) is var i && i >= 0 && seams.Count > i && seams[i] == SeamMm[i]).ToArray() });
    public PieceEntity WithNotches(IReadOnlyList<Notch> notches) => new(Id, Name, Edges, SeamMm, notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts, Pleats, Gathers, style);
    public PieceEntity WithGrain(Vec2 start, Vec2 end) => new(Id, Name, Edges, SeamMm, Notches, start, end, Internals, Drills, Annotations, Darts, Pleats, Gathers, style);
    public PieceEntity WithInternals(IReadOnlyList<InternalLine> internals) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, internals, Drills, Annotations, Darts, Pleats, Gathers, style);

    public PieceEntity WithDarts(IReadOnlyList<Dart> darts) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, darts, Pleats, Gathers, style);

    public PieceEntity WithPleats(IReadOnlyList<Pleat> pleats) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts, pleats, Gathers, style);

    public PieceEntity WithGathers(IReadOnlyList<Gather> gathers) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts, Pleats, gathers, style);

    public PieceEntity WithDrills(IReadOnlyList<Drill> drills) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, drills, Annotations, Darts, Pleats, Gathers, style);
    public PieceEntity WithAnnotations(IReadOnlyList<Annotation> annotations) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, annotations, Darts, Pleats, Gathers, style);

    /// <summary>Taladros y textos llevados con una transformación (mover, girar, reflejar). <paramref name="linear"/>: solo la parte lineal (para direcciones).</summary>
    /// <summary>Se dibuja el nombre automático: no hay textos propios (las notas de las herramientas no cuentan).</summary>
    public bool ShowsAutoName => Annotations.All(a => a.IsAutomatic);

    public (Drill[] Drills, Annotation[] Annotations) MarksMoved(Func<Vec2, Vec2> apply, Func<Vec2, Vec2> linear) =>
        (Drills.Select(d => d.Moved(apply, linear)).ToArray(),
         Annotations.Select(a =>
         {
             var r = a.AngleDeg * Math.PI / 180;
             var dir = linear(new Vec2(Math.Cos(r), Math.Sin(r)));
             // Reflejada, el texto se sigue leyendo (no queda al revés): se elige el sentido legible de la línea.
             var mirrored = linear(new Vec2(1, 0)).X * linear(new Vec2(0, 1)).Y - linear(new Vec2(1, 0)).Y * linear(new Vec2(0, 1)).X < 0;
             var angle = NormalizeAngle(Math.Atan2(dir.Y, dir.X) * 180 / Math.PI);
             if (mirrored && (angle > 90 + 1e-9 || angle <= -90 + 1e-9)) angle += 180;
             return a with { Position = apply(a.Position), AngleDeg = NormalizeAngle(angle) };
         }).ToArray());

    /// <summary>Ángulo en (-180, 180].</summary>
    public static double NormalizeAngle(double deg)
    {
        var a = deg % 360;
        if (a <= -180) a += 360;
        if (a > 180) a -= 360;
        return Math.Abs(a) < 1e-9 ? 0 : a;
    }

    public static string? ValidateDrill(double diameterMm) =>
        double.IsFinite(diameterMm) && diameterMm >= MinDrillMm && diameterMm <= MaxDrillMm ? null
        : "El diámetro del taladro debe estar entre 0,05 y 5 cm.";

    public static string? ValidateAnnotation(string? text, double heightMm) =>
        string.IsNullOrWhiteSpace(text) ? "Escribe el texto de la anotación."
        : text.Length > MaxTextLength ? "El texto es demasiado largo (máximo 200 letras)."
        : !double.IsFinite(heightMm) || heightMm < MinTextMm || heightMm > MaxTextMm ? "El alto del texto debe estar entre 0,2 y 20 cm."
        : null;

    public static string? ValidateSeam(double mm) =>
        double.IsFinite(mm) && mm >= 0 && mm <= MaxSeamMm ? null : "El margen debe estar entre 0 y 100 cm.";

    public static string? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "El nombre de la pieza no puede estar vacío."
        : name.Trim().Length > MaxNameLength ? "El nombre de la pieza es demasiado largo."
        : null;

    public bool Equals(PieceEntity? o) =>
        o is not null && Id == o.Id && Name == o.Name && Edges.SequenceEqual(o.Edges) && SeamMm.SequenceEqual(o.SeamMm)
        && Notches.SequenceEqual(o.Notches) && GrainStart == o.GrainStart && GrainEnd == o.GrainEnd
        && Internals.SequenceEqual(o.Internals) && Drills.SequenceEqual(o.Drills) && Annotations.SequenceEqual(o.Annotations)
        && Style.Equals(o.Style) && Darts.SequenceEqual(o.Darts) && Pleats.SequenceEqual(o.Pleats) && Gathers.SequenceEqual(o.Gathers);

    public override bool Equals(object? obj) => Equals(obj as PieceEntity);
    public override int GetHashCode() => HashCode.Combine(Id, Name, Edges.Count);
    public override string ToString() => $"Pieza {Id} «{Name}»: {string.Join(",", Edges.Select(e => (e.Reversed ? "-" : "") + e.LineId))}";
}
