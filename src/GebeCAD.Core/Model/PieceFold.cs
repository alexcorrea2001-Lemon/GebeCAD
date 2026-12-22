using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Por dónde se ha plegado una pieza (0.38).</summary>
public enum FoldKind
{
    /// <summary>Por una línea de dentro: sus dos extremos y un sitio del lado que se pliega.</summary>
    Line,

    /// <summary>Por la línea de hilo: un sitio del lado que se pliega.</summary>
    Grain,

    /// <summary>Una línea encima de otra: las parejas de extremos que se juntan (dos y dos) y un sitio del lado que se pliega.</summary>
    LineToLine,

    /// <summary>Un punto encima de otro: el que se queda quieto y el que se mueve.</summary>
    MatchPoints,

    /// <summary>Por la recta entre dos puntos del borde: los dos y un sitio del lado que se pliega.</summary>
    Edge,

    /// <summary>Una pinza cerrada como si estuviera cosida: su punta.</summary>
    Dart,

    /// <summary>Uno o dos pliegues cerrados: de cada uno, dónde empieza y el punto que va encima.</summary>
    Pleats,
}

/// <summary>
/// Sitio de una pieza. Si es un punto suyo (<c>PointId</c>), va con él; si no, <c>At</c> dice dónde está en la pieza tal como era antes de
/// moverla, para que vaya con ella.
/// </summary>
public readonly record struct FoldPoint(Vec2 At, int? PointId = null);

/// <summary>
/// Pieza plegada como si fuera papel, para comprobarla. Solo es una forma de verla: sus líneas no cambian, y se corta, se mide y se imprime
/// entera.
/// </summary>
public sealed record PieceFold(FoldKind Kind, IReadOnlyList<FoldPoint> Points)
{
    /// <summary>¿Cuántos puntos lleva cada forma de plegar?</summary>
    public static bool CountFits(FoldKind kind, int count) => kind switch
    {
        FoldKind.Line or FoldKind.Edge => count == 3,
        FoldKind.LineToLine => count == 5,
        FoldKind.MatchPoints => count == 2,
        FoldKind.Pleats => count is 2 or 4,
        FoldKind.Grain or FoldKind.Dart => count == 1,
        _ => false,
    };

    public bool Equals(PieceFold? o) => o is not null && Kind == o.Kind && Points.SequenceEqual(o.Points);

    public override int GetHashCode() => HashCode.Combine(Kind, Points.Count);
}
