using GebeCAD.Core.Markers;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Model;

/// <summary>Las marcadas del proyecto: una por tejido (0.42).</summary>
public sealed partial class PatternDocument
{
    private IReadOnlyList<Marker> markers = [];
    private string? shownMarker;

    /// <summary>Las que se han tocado alguna vez. Las demás salen del modelo y de la orden hasta que se cambien.</summary>
    public IReadOnlyList<Marker> Markers => markers;

    /// <summary>Tejidos que pueden tener marcada: los del modelo y los que ya no están en él pero dejaron una hecha.</summary>
    public IReadOnlyList<string> MarkerFabrics
    {
        get
        {
            var names = Costing.FabricsOf(this).Select(f => f.Name).ToList();
            names.AddRange(markers.Where(m => m.Placements.Count > 0 && !names.Contains(m.Fabric)).Select(m => m.Fabric).ToArray());
            return names;
        }
    }

    /// <summary>La marcada que se está viendo.</summary>
    public Marker Marker
    {
        get
        {
            var fabrics = MarkerFabrics;
            return MarkerOf(shownMarker is { } shown && fabrics.Contains(shown) ? shown : fabrics[0]);
        }
    }

    /// <summary>La marcada de ese tejido; si no está empezada, una vacía con el ancho y las piezas del modelo.</summary>
    public Marker MarkerOf(string fabric) => markers.FirstOrDefault(m => m.Fabric == fabric) ?? Cutting.NewMarker(this, fabric);

    /// <summary>Cambia la marcada que se ve. No es un cambio del patrón: no se deshace.</summary>
    public void ShowMarker(string fabric)
    {
        shownMarker = fabric;
        Version++;
    }

    /// <summary>Guarda la marcada en su tejido (o en el que se ve, si no lo dice) y pasa a verla.</summary>
    internal void SetMarker(Marker m)
    {
        if (m.Fabric.Length == 0) m = m with { Fabric = Marker.Fabric };
        markers = markers.Any(x => x.Fabric == m.Fabric) ? [.. markers.Select(x => x.Fabric == m.Fabric ? m : x)] : [.. markers, m];
        ShowMarker(m.Fabric);
    }

    internal MarkerSet MarkerState
    {
        get => new(markers, shownMarker, guests);
        set
        {
            (markers, shownMarker, guests) = value;
            Version++;
        }
    }

    /// <summary>
    /// Al cambiar los tejidos, la marcada va detrás del suyo: al ponerle otro nombre, o al dar de alta los tejidos cuando la marcada ya estaba hecha.
    /// </summary>
    internal void MoveMarkers(IReadOnlyList<string> before, bool hadFabrics)
    {
        if (markers.Count == 0 && guests.Count == 0) return;
        var after = Costing.FabricsOf(this).Select(f => f.Name).ToArray();
        for (var i = 0; i < Math.Min(before.Count, after.Length); i++)
        {
            if (before[i] == after[i] || after.Contains(before[i]) || before.Contains(after[i]) || (hadFabrics && before.Count != after.Length)) continue;
            if (markers.Any(m => m.Fabric == after[i])) continue;
            markers = [.. markers.Select(m => m.Fabric == before[i] ? m with { Fabric = after[i] } : m)];
            guests = [.. guests.Select(g => g.Fabrics.Values.Contains(before[i]) ? g with { Fabrics = g.Fabrics.ToDictionary(f => f.Key, f => f.Value == before[i] ? after[i] : f.Value) } : g)];
            if (shownMarker == before[i]) shownMarker = after[i];
        }
        Version++;
    }
}
