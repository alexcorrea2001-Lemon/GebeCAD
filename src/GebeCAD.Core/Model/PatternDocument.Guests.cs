using GebeCAD.Core.Markers;

namespace GebeCAD.Core.Model;

/// <summary>Los modelos de otros proyectos que se cortan en nuestras marcadas (0.51).</summary>
public sealed partial class PatternDocument
{
    private IReadOnlyList<GuestModel> guests = [];

    public IReadOnlyList<GuestModel> Guests => guests;

    /// <summary>Las piezas que pueden ir en la marcada: las nuestras y las de los modelos añadidos.</summary>
    public MarkerBook ForMarkers => new(this);

    /// <summary>Solo el patrón, en una copia que no comparte nada: sin marcadas ni modelos añadidos, que en otro proyecto no pintan nada.</summary>
    internal PatternDocument OnlyPattern()
    {
        var copy = CloneApart();
        (copy.markers, copy.shownMarker, copy.guests) = ([], null, []);
        return copy;
    }
}
