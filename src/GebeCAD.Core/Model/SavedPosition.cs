using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Posición guardada (0.35): un nombre y, para cada pieza, cómo estaba movida desde que se creó.</summary>
public sealed record SavedPosition(string Name, IReadOnlyDictionary<int, Affine2> Poses)
{
    public const int MaxName = 60;
}
