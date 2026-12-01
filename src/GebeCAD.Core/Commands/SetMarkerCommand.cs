using GebeCAD.Core.Markers;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>Sustituye la marcada del proyecto (cada colocación, giro o cambio de orden es un paso deshacible).</summary>
public sealed class SetMarkerCommand(Marker marker, string description) : ICommand
{
    private Marker? before;

    public string Description => description;

    public void Do(PatternDocument doc)
    {
        if (marker.Validate() is { } error) throw new ArgumentException(error);
        before = doc.Marker;
        doc.SetMarker(marker);
    }

    public void Undo(PatternDocument doc) => doc.SetMarker(before!);
}
