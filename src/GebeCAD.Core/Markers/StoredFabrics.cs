using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Lo que se le permite a un tipo de pieza en una tela guardada: a las de esa categoría o, si no la tienen, a las que se llaman así.</summary>
public sealed record StoredLimit(string Piece, PieceLimits Limits);

/// <summary>
/// Una tela guardada con su nombre (0.52): cómo se tiende, lo que deja, sus rayas, lo que encoge, sus capas y lo de cada tipo de pieza. Como las «Lay
/// Limits» de AccuMark, se pone una vez y vale para cualquier patrón. Se guarda en el ordenador, no en el proyecto.
/// </summary>
public sealed record StoredFabric
{
    public const int MaxNameLength = 60;

    public string Name { get; init; } = "";
    public double? WidthMm { get; init; }
    public MarkerSettings Settings { get; init; } = MarkerSettings.Default;

    /// <summary>Prendas en cada marcada al repartir una orden, como mucho.</summary>
    public int? MaxGarments { get; init; }
    public IReadOnlyList<StoredLimit> Limits { get; init; } = [];

    /// <summary>De antes de la 0.52: solo lleva las capas y el largo, y lo demás no se toca.</summary>
    public bool OnlyLimits { get; init; }
}

/// <summary>Guardar una tela, ponérsela a las marcadas de un tejido y cuidar la lista.</summary>
public static class StoredFabrics
{
    private static string Key(string s) => Ui.CommandSearch.Normalize(s).Trim();

    /// <summary>Con qué nombre se guarda lo de una pieza: su categoría o, si no la tiene, su nombre.</summary>
    private static string KindOf(PatternDocument doc, int pieceId) => doc.ForMarkers.InfoOf(pieceId).Category is { Length: > 0 } category ? category : doc.ForMarkers.PieceOf(pieceId).Name;

    /// <summary>La tela de esa marcada, para guardarla.</summary>
    public static StoredFabric From(PatternDocument doc, Marker m, string name, int? maxGarments = null) => new()
    {
        Name = name.Trim(), WidthMm = m.FabricWidthMm, Settings = m.Options with { Code = "", Category = "" }, MaxGarments = maxGarments,
        Limits = [.. m.Limits.Where(l => !l.Value.IsDefault && doc.ForMarkers.FindPiece(l.Key) is not null).Select(l => new StoredLimit(KindOf(doc, l.Key), l.Value)).DistinctBy(l => Key(l.Piece))],
    };

    /// <summary>Una marcada con esa tela.</summary>
    public static Marker On(PatternDocument doc, Marker m, StoredFabric f)
    {
        if (f.OnlyLimits) return m with { Settings = m.Options with { Category = f.Name, MaxPlies = f.Settings.MaxPlies, MaxSpreadMm = f.Settings.MaxSpreadMm } };
        var kinds = f.Limits.GroupBy(l => Key(l.Piece)).ToDictionary(g => g.Key, g => g.First().Limits);
        var limits = new Dictionary<int, PieceLimits>();
        foreach (var x in doc.ForMarkers.Models)
            foreach (var piece in x.Doc.PiecesOnTable)
            {
                var id = x.IdOf(piece.Id);
                if (kinds.TryGetValue(Key(KindOf(doc, id)), out var own) || kinds.TryGetValue(Key(piece.Name), out own)) limits[id] = own;
            }
        return m with { FabricWidthMm = f.WidthMm ?? m.FabricWidthMm, Settings = f.Settings with { Code = m.Options.Code, Category = f.Name }, Limits = limits };
    }

    /// <summary>Las marcadas del proyecto con esa tela puesta en todas las de ese tejido.</summary>
    public static MarkerSet Applied(PatternDocument doc, MarkerKey which, StoredFabric f) => ForFabric(doc, On(doc, doc.MarkerOf(which), f));

    /// <summary>
    /// La marcada, y las demás de su tejido, con su misma tela y sus mismos permisos: si vienen de repartir una orden, es la misma tela para todas. Las
    /// piezas que con esa tela ya no hacen falta se quitan.
    /// </summary>
    public static MarkerSet ForFabric(PatternDocument doc, Marker made)
    {
        Marker Fit(Marker m)
        {
            m = m with { Placements = [.. m.Placements.Select(p => p.Folded && !MarkerGeometry.CanFold(doc, m, p.Instance) ? p with { Folded = false } : p)] };
            var needed = MarkerGeometry.RequiredInstances(doc, m).ToHashSet();
            return m with { Placements = [.. m.Placements.Where(p => needed.Contains(p.Instance))] };
        }
        Marker[] all = [.. doc.MarkersOf(made.Fabric).Select(m => Fit(m.Key == made.Key ? made : m with { FabricWidthMm = made.FabricWidthMm, Settings = made.Options with { Code = m.Options.Code }, Limits = made.Limits }))];
        return doc.MarkerState with { All = [.. doc.Markers.Where(m => m.Fabric != made.Fabric), .. all], Shown = made.Key };
    }

    /// <summary>La lista con esa tela: si ya había otra con ese nombre, la sustituye.</summary>
    public static StoredFabric[] With(IEnumerable<StoredFabric> list, StoredFabric f) => [.. list.Where(x => Key(x.Name) != Key(f.Name)).Append(f).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];

    public static StoredFabric[] Without(IEnumerable<StoredFabric> list, string name) => [.. list.Where(x => Key(x.Name) != Key(name))];

    /// <summary>La lista sin lo que no vale: puede venir de un archivo cambiado a mano.</summary>
    public static StoredFabric[] Clean(IEnumerable<StoredFabric?>? list) =>
        [.. (list ?? []).OfType<StoredFabric>().Where(f => Problem(f) is null).DistinctBy(f => Key(f.Name))];

    /// <summary>Por qué no vale una tela, o null.</summary>
    public static string? Problem(StoredFabric f) =>
        string.IsNullOrWhiteSpace(f.Name) ? "Escribe qué tela es, por ejemplo «Punto fino» o «Vaquero»."
        : f.Name.Length > StoredFabric.MaxNameLength || f.Name.Any(char.IsControl) ? $"El nombre de la tela tiene como mucho {StoredFabric.MaxNameLength} letras."
        : f.Settings is null || f.Limits is null ? "La tela no tiene datos."
        : f.WidthMm is { } w && !(w is > 0 and <= Marker.MaxWidthMm) ? "El ancho de la tela no es válido."
        : f.Settings.Validate(f.WidthMm ?? Marker.DefaultWidthMm) ?? f.Limits.Select(l => l?.Limits is null || string.IsNullOrWhiteSpace(l.Piece) ? "Hay un permiso sin pieza." : l.Limits.Validate()).FirstOrDefault(e => e is not null);
}
