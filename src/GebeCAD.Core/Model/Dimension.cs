using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Extremo de una cota: enlazado a un punto (lo sigue si se mueve) o suelto en un sitio fijo.</summary>
/// <param name="PointId">Punto al que va enlazado, o null si es un sitio suelto.</param>
/// <param name="Position">Sitio del extremo; si va enlazado, dónde estaba el punto al poner la cota.</param>
public readonly record struct DimensionEnd(int? PointId, Vec2 Position);

/// <summary>Cota que se queda dibujada: la distancia entre sus dos extremos, siempre al día.</summary>
public sealed record Dimension(DimensionEnd Start, DimensionEnd End);
