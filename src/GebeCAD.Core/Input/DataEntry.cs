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
    /// Tamaño del rectángulo con dos de las tres medidas: ancho (X), alto (Y) y diagonal (Dist). Null si falta alguna
    /// (lo decide el ratón).
    /// </summary>
    public static (double Width, double Height)? RectangleSize(double? width, double? height, double? diagonal)
    {
        if (width is double w && height is double h)
        {
            if (diagonal is double all && Math.Abs(Math.Sqrt(w * w + h * h) - all) > 0.1)
                throw new ArgumentException("La diagonal (Dist) no cuadra con ese ancho y ese alto: deja una de las tres medidas vacía.");
            return (w, h);
        }
        if (diagonal is not double d || (width ?? height) is not double side) return null;
        if (d <= Math.Abs(side)) throw new ArgumentException("La diagonal (Dist) tiene que ser más larga que el lado.");
        var rest = Math.Sqrt(d * d - side * side);
        return width is null ? (rest, side) : (side, rest);
    }
}
