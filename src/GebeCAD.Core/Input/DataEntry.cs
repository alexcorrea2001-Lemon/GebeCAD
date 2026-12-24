using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Input;

/// <summary>Los seis campos fijos de la caja de datos (0.28), iguales en todas las herramientas.</summary>
public enum DataField
{
    /// <summary>Distancia por la línea desde su inicio.</summary>
    Ini,

    /// <summary>Distancia por la línea desde su final.</summary>
    Fin,

    /// <summary>Distancia, largo o radio.</summary>
    Dist,
    X,
    Y,

    /// <summary>Ángulo en grados.</summary>
    Ang,
}

/// <summary>Cálculos de la caja de datos común.</summary>
public static class DataEntry
{
    public static IReadOnlyList<DataField> Fields { get; } =
        [DataField.Ini, DataField.Fin, DataField.Dist, DataField.X, DataField.Y, DataField.Ang];

    public static string Name(DataField field) => field switch
    {
        DataField.Ini => "Ini",
        DataField.Fin => "Fin",
        DataField.Dist => "Dist",
        DataField.X => "X",
        DataField.Y => "Y",
        _ => "Ang",
    };

    /// <summary>Lo que falta hasta el otro extremo: si Ini es esto, cuánto es Fin (y al revés). Null si se sale de la línea.</summary>
    public static double? Other(double mm, double lengthMm) =>
        mm < -1e-6 || mm > lengthMm + 1e-6 ? null : Math.Clamp(lengthMm - mm, 0, lengthMm);

    /// <summary>
    /// Lados del rectángulo desde su primera esquina: lo escrito, hacia el lado donde está el ratón (con un menos, siempre a la izquierda o abajo), y lo
    /// que falte, lo que marque el ratón.
    /// </summary>
    public static Vec2 RectangleSides(double? width, double? height, Vec2 mouse)
    {
        static double Side(double? typed, double at) => typed is not double t ? at : t < 0 || at >= 0 ? t : -t;
        return new Vec2(Side(width, mouse.X), Side(height, mouse.Y));
    }

    /// <summary>Desplazamiento con X e Y: si solo se escribe una, la otra es 0; sin ninguna, el que marca el ratón.</summary>
    public static Vec2 Offset(double? x, double? y, Vec2 mouse) => x is null && y is null ? mouse : new Vec2(x ?? 0, y ?? 0);
}
