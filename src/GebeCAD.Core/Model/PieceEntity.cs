using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Tramo del contorno de una pieza: una línea, recorrida al derecho o al revés.</summary>
public readonly record struct PieceEdge(int LineId, bool Reversed);

/// <summary>
/// Piquete: sobre una línea del contorno, a una distancia a lo largo de ella desde su inicio.
/// <c>Bisector</c>: en una esquina (extremo de la línea), el corte va por la mitad del ángulo.
/// </summary>
public readonly record struct Notch(int LineId, double AlongMm, bool Bisector = false);

/// <summary>Taladro: marca dentro de la pieza (centro y diámetro en mm).</summary>
public readonly record struct Drill(Vec2 Position, double DiameterMm);

/// <summary>
/// Texto dentro de la pieza. Admite los comodines «{pieza}» (nombre) y «{talla}» (talla base).
/// <c>AngleDeg</c>: dirección del texto desde la horizontal (gira con la pieza).
/// </summary>
public readonly record struct Annotation(Vec2 Position, string Text, double HeightMm, double AngleDeg);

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

/// <summary>Pieza de patrón. Inmutable: los comandos sustituyen la pieza entera.</summary>
public sealed class PieceEntity : IEquatable<PieceEntity>
{
    public const double DefaultSeamMm = 10;
    public const double NotchDepthMm = 5;
    public const int MaxNameLength = 200;
    public const double MaxSeamMm = 1000;

    public PieceEntity(int id, string name, IReadOnlyList<PieceEdge> edges, IReadOnlyList<double> seamMm,
        IReadOnlyList<Notch> notches, Vec2 grainStart, Vec2 grainEnd, IReadOnlyList<InternalLine>? internals = null,
        IReadOnlyList<Drill>? drills = null, IReadOnlyList<Annotation>? annotations = null, IReadOnlyList<Dart>? darts = null)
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
    }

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

    /// <summary>¿La línea es un tramo del contorno?</summary>
    public bool UsesLine(int lineId) => Edges.Any(e => e.LineId == lineId);

    /// <summary>¿La línea es una línea interna de la pieza?</summary>
    public bool UsesInternal(int lineId) => Internals.Any(i => i.LineId == lineId);

    public int EdgeIndexOf(int lineId) => Edges.ToList().FindIndex(e => e.LineId == lineId);

    public PieceEntity WithName(string name) => new(Id, name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts);
    public PieceEntity WithSeams(IReadOnlyList<double> seams) => new(Id, Name, Edges, seams, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts);
    public PieceEntity WithNotches(IReadOnlyList<Notch> notches) => new(Id, Name, Edges, SeamMm, notches, GrainStart, GrainEnd, Internals, Drills, Annotations, Darts);
    public PieceEntity WithGrain(Vec2 start, Vec2 end) => new(Id, Name, Edges, SeamMm, Notches, start, end, Internals, Drills, Annotations, Darts);
    public PieceEntity WithInternals(IReadOnlyList<InternalLine> internals) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, internals, Drills, Annotations, Darts);

    public PieceEntity WithDarts(IReadOnlyList<Dart> darts) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, Annotations, darts);

    public PieceEntity WithDrills(IReadOnlyList<Drill> drills) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, drills, Annotations, Darts);
    public PieceEntity WithAnnotations(IReadOnlyList<Annotation> annotations) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals, Drills, annotations, Darts);

    /// <summary>Taladros y textos llevados con una transformación (mover, girar, reflejar). <paramref name="linear"/>: solo la parte lineal (para direcciones).</summary>
    public (Drill[] Drills, Annotation[] Annotations) MarksMoved(Func<Vec2, Vec2> apply, Func<Vec2, Vec2> linear) =>
        (Drills.Select(d => d with { Position = apply(d.Position) }).ToArray(),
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
        && Darts.SequenceEqual(o.Darts);

    public override bool Equals(object? obj) => Equals(obj as PieceEntity);
    public override int GetHashCode() => HashCode.Combine(Id, Name, Edges.Count);
    public override string ToString() => $"Pieza {Id} «{Name}»: {string.Join(",", Edges.Select(e => (e.Reversed ? "-" : "") + e.LineId))}";
}
