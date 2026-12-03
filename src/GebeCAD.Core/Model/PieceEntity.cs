using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Tramo del contorno de una pieza: una línea, recorrida al derecho o al revés.</summary>
public readonly record struct PieceEdge(int LineId, bool Reversed);

/// <summary>Piquete: sobre una línea del contorno, a una distancia a lo largo de ella desde su inicio.</summary>
public readonly record struct Notch(int LineId, double AlongMm);

/// <summary>Línea dibujada dentro de una pieza (cadera, centro…). <c>Fold</c>: es la línea de lomo.</summary>
public readonly record struct InternalLine(int LineId, bool Fold);

/// <summary>Pieza de patrón. Inmutable: los comandos sustituyen la pieza entera.</summary>
public sealed class PieceEntity : IEquatable<PieceEntity>
{
    public const double DefaultSeamMm = 10;
    public const double NotchDepthMm = 5;
    public const int MaxNameLength = 200;
    public const double MaxSeamMm = 1000;

    public PieceEntity(int id, string name, IReadOnlyList<PieceEdge> edges, IReadOnlyList<double> seamMm,
        IReadOnlyList<Notch> notches, Vec2 grainStart, Vec2 grainEnd, IReadOnlyList<InternalLine>? internals = null)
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
    }

    public int Id { get; }
    public string Name { get; }
    public IReadOnlyList<PieceEdge> Edges { get; }
    public IReadOnlyList<double> SeamMm { get; }
    public IReadOnlyList<Notch> Notches { get; }
    public Vec2 GrainStart { get; }
    public Vec2 GrainEnd { get; }

    /// <summary>Líneas internas de la pieza (no forman parte del contorno).</summary>
    public IReadOnlyList<InternalLine> Internals { get; }

    /// <summary>¿La línea es un tramo del contorno?</summary>
    public bool UsesLine(int lineId) => Edges.Any(e => e.LineId == lineId);

    /// <summary>¿La línea es una línea interna de la pieza?</summary>
    public bool UsesInternal(int lineId) => Internals.Any(i => i.LineId == lineId);

    public int EdgeIndexOf(int lineId) => Edges.ToList().FindIndex(e => e.LineId == lineId);

    public PieceEntity WithName(string name) => new(Id, name, Edges, SeamMm, Notches, GrainStart, GrainEnd, Internals);
    public PieceEntity WithSeams(IReadOnlyList<double> seams) => new(Id, Name, Edges, seams, Notches, GrainStart, GrainEnd, Internals);
    public PieceEntity WithNotches(IReadOnlyList<Notch> notches) => new(Id, Name, Edges, SeamMm, notches, GrainStart, GrainEnd, Internals);
    public PieceEntity WithGrain(Vec2 start, Vec2 end) => new(Id, Name, Edges, SeamMm, Notches, start, end, Internals);
    public PieceEntity WithInternals(IReadOnlyList<InternalLine> internals) => new(Id, Name, Edges, SeamMm, Notches, GrainStart, GrainEnd, internals);

    public static string? ValidateSeam(double mm) =>
        double.IsFinite(mm) && mm >= 0 && mm <= MaxSeamMm ? null : "El margen debe estar entre 0 y 100 cm.";

    public static string? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "El nombre de la pieza no puede estar vacío."
        : name.Trim().Length > MaxNameLength ? "El nombre de la pieza es demasiado largo."
        : null;

    public bool Equals(PieceEntity? o) =>
        o is not null && Id == o.Id && Name == o.Name && Edges.SequenceEqual(o.Edges) && SeamMm.SequenceEqual(o.SeamMm)
        && Notches.SequenceEqual(o.Notches) && GrainStart == o.GrainStart && GrainEnd == o.GrainEnd
        && Internals.SequenceEqual(o.Internals);

    public override bool Equals(object? obj) => Equals(obj as PieceEntity);
    public override int GetHashCode() => HashCode.Combine(Id, Name, Edges.Count);
    public override string ToString() => $"Pieza {Id} «{Name}»: {string.Join(",", Edges.Select(e => (e.Reversed ? "-" : "") + e.LineId))}";
}
