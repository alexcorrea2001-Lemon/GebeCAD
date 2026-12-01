namespace GebeCAD.Core.Commands;

/// <summary>Vértice de una línea nueva: un punto que ya existe o uno de los puntos nuevos del mismo comando.</summary>
public readonly record struct VertexRef(bool IsNew, int Value)
{
    public static VertexRef Existing(int pointId) => new(false, pointId);
    public static VertexRef New(int newPointIndex) => new(true, newPointIndex);
}
