using GebeCAD.Core.Markers;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Model;

/// <summary>Las marcadas del proyecto: una por tejido (0.42) o, desde la 0.52, las que hagan falta.</summary>
public sealed partial class PatternDocument
{
    private IReadOnlyList<Marker> markers = [];
    private MarkerKey? shownMarker;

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
            return MarkerOf(shownMarker is { } shown && fabrics.Contains(shown.Fabric) ? shown : fabrics[0]);
        }
    }

    /// <summary>Todas las marcadas que se pueden ver: las de cada tejido, seguidas. Un tejido sin ninguna empezada tiene la suya, vacía.</summary>
    public IReadOnlyList<MarkerKey> MarkerKeys => [.. MarkerFabrics.SelectMany(f => MarkersOf(f).Select(m => m.Key))];

    /// <summary>Las marcadas de ese tejido, por su número.</summary>
    public IReadOnlyList<Marker> MarkersOf(string fabric) => markers.Where(m => m.Fabric == fabric).OrderBy(m => m.Number).ToArray() is { Length: > 0 } made ? made : [Cutting.NewMarker(this, fabric)];

    /// <summary>Esa marcada; si ya no está, la primera de su tejido y, si no hay ninguna empezada, una vacía con el ancho y las piezas del modelo.</summary>
    public Marker MarkerOf(MarkerKey key) => markers.FirstOrDefault(m => m.Key == key) ?? MarkersOf(key.Fabric)[0];

    /// <summary>Cómo se llama en la pantalla: su tejido y, si hay varias, su número.</summary>
    public string NameOf(MarkerKey key) => markers.Count(m => m.Fabric == key.Fabric) > 1 ? $"{key.Fabric} {key.Number}" : key.Fabric;

    /// <summary>¿Salen las marcadas de repartir una orden? Entonces las prendas de cada una las pone el reparto.</summary>
    public bool IsPlanned => markers.Any(m => m.Number > 1 || m.Times.Count > 0);

    /// <summary>Cambia la marcada que se ve. No es un cambio del patrón: no se deshace.</summary>
    public void ShowMarker(MarkerKey key)
    {
        shownMarker = key;
        Version++;
    }

    /// <summary>Guarda la marcada en su tejido (o en el que se ve, si no lo dice) y pasa a verla.</summary>
    internal void SetMarker(Marker m)
    {
        if (m.Fabric.Length == 0) m = m with { Fabric = Marker.Fabric, Number = Marker.Number };
        markers = markers.Any(x => x.Key == m.Key) ? [.. markers.Select(x => x.Key == m.Key ? m : x)] : [.. markers, m];
        ShowMarker(m.Key);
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
            if (shownMarker is { } shown && shown.Fabric == before[i]) shownMarker = shown with { Fabric = after[i] };
        }
        Version++;
    }
}
