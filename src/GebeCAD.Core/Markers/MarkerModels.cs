using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;

namespace GebeCAD.Core.Markers;

/// <summary>
/// Añadir, quitar y poner al día otros modelos en nuestras marcadas (0.51). Como en AccuMark, la marcada lleva las prendas de todos y se puede traer
/// también la que ya tuvieran hecha, detrás de la nuestra (allí, «Attach»). Devuelve cómo quedan las marcadas; se hace con <c>SetGuestsCommand</c>.
/// </summary>
public static class MarkerModels
{
    private static string Key(string s) => Ui.CommandSearch.Normalize(s).Trim();

    /// <summary>Con qué tejido nuestro va cada uno de los suyos: el que se llama igual o, si no lo hay, el primero.</summary>
    public static IReadOnlyDictionary<string, string> MatchFabrics(PatternDocument doc, PatternDocument source)
    {
        var ours = doc.MarkerFabrics;
        return Costing.FabricsOf(source).ToDictionary(f => f.Name, f => ours.FirstOrDefault(o => Key(o) == Key(f.Name)) ?? ours[0]);
    }

    /// <summary>¿Se puede traer también su marcada hecha? Hace falta que la tela sea igual de ancha y vaya tendida igual.</summary>
    public static bool CanAttach(PatternDocument doc, PatternDocument source, out string why) => CanAttach(doc, source, MatchFabrics(doc, source), out why);

    public static bool CanAttach(PatternDocument doc, PatternDocument source, IReadOnlyDictionary<string, string> fabrics, out string why)
    {
        why = "";
        var made = Made(source, fabrics).ToArray();
        if (made.Length == 0) why = "Ese patrón no tiene ninguna marcada hecha.";
        foreach (var theirs in made)
        {
            var ours = doc.MarkerOf(fabrics[theirs.Fabric]);
            if (Math.Abs(ours.FabricWidthMm - theirs.FabricWidthMm) > 0.05)
                why = $"Su marcada es para tela de otro ancho ({Cutting.Cm(theirs.FabricWidthMm)} cm, y la de «{ours.Fabric}» es de {Cutting.Cm(ours.FabricWidthMm)} cm).";
            else if (IsFresh(ours)) continue; // la nuestra está sin empezar: se tiende como la suya
            else if (ours.Options.Spread != theirs.Options.Spread || ours.Options.PerPlacement != theirs.Options.PerPlacement) why = $"Su marcada tiende la tela de otra manera que la de «{ours.Fabric}».";
        }
        return why.Length == 0;
    }

    /// <summary>
    /// ¿Se le ponen las prendas que se escriben para un modelo? A las de todos los tejidos, para que salgan las prendas enteras. Si vienen de repartir una
    /// orden (0.52), solo a la que se ve: cada una lleva las suyas.
    /// </summary>
    private static bool Follows(PatternDocument doc, Marker m) => !doc.IsPlanned || m.Key == doc.Marker.Key;

    private static bool IsFresh(Marker m) => m.Placements.Count == 0 && m.Settings is null;

    /// <summary>Sus marcadas con algo colocado, de los tejidos que se cortan aquí.</summary>
    private static IEnumerable<Marker> Made(PatternDocument source, IReadOnlyDictionary<string, string> fabrics) =>
        source.Markers.Where(m => fabrics.GetValueOrDefault(m.Fabric) is { Length: > 0 } && m.Placements.Any(p => p.Instance.PieceId < GuestModel.Step));

    /// <summary>Con otro modelo. <paramref name="quantities"/>, las prendas de cada talla suya; con <paramref name="attach"/>, las de su marcada, que viene colocada.</summary>
    public static MarkerSet With(PatternDocument doc, PatternDocument source, string name, string path, IReadOnlyList<int> quantities, IReadOnlyDictionary<string, string>? fabrics = null, bool attach = false, int variant = 0)
    {
        name = Named(doc, 0, name);
        if (!source.PiecesOnTable.Any()) throw new ArgumentException("Ese patrón no tiene ninguna pieza.");
        if (doc.Guests.Count >= GuestModel.MaxCount) throw new ArgumentException($"Una marcada lleva {GuestModel.MaxCount} modelos más como mucho.");
        fabrics ??= MatchFabrics(doc, source);
        if (fabrics.Values.All(f => f.Length == 0)) throw new ArgumentException("Di con qué tejido se corta: si ninguno va aquí, no hay nada que añadir.");
        if (attach && !CanAttach(doc, source, fabrics, out var why)) throw new ArgumentException(why);
        int[] ordered = [.. Enumerable.Range(0, source.CutSizes.Count).Select(k => k < quantities.Count ? quantities[k] : 0)];
        if (!attach && ordered.Sum() == 0) throw new ArgumentException("Escribe cuántas prendas lleva la marcada de alguna talla.");
        if (ordered.Any(q => q is < 0 or > Marker.MaxQuantity)) throw new ArgumentException($"Las prendas de cada talla van de 0 a {Marker.MaxQuantity}.");

        var guest = new GuestModel(doc.Guests.Select(g => g.Number).DefaultIfEmpty(0).Max() + 1, name, path, source.OnlyPattern(), ordered, fabrics) { Variant = source.Model.VariantOf(variant)?.Number ?? 0 };
        if (guest.Number > GuestModel.MaxCount) guest = guest with { Number = Enumerable.Range(1, GuestModel.MaxCount).First(n => doc.Guests.All(g => g.Number != n)) };
        IReadOnlyList<Marker> markers = [.. doc.Markers.Select(m => m.WithQuantities(guest.Number, Follows(doc, m) ? ordered : new int[ordered.Length]))];
        if (attach)
            foreach (var theirs in Made(source, fabrics))
            {
                var fabric = fabrics[theirs.Fabric];
                var ours = markers.Where(m => m.Fabric == fabric).MinBy(m => m.Number) ?? Cutting.NewMarker(doc, fabric);
                var joined = Attached(doc, ours, source, theirs, guest.Number);
                markers = [.. markers.Where(m => m.Key != ours.Key), joined];
            }
        return new MarkerSet(markers, doc.MarkerState.Shown, [.. doc.Guests, guest]);
    }

    /// <summary>La suya, detrás de la nuestra: con sus piezas, sus prendas, sus partidas y sus permisos. Si la nuestra está sin empezar, con sus ajustes.</summary>
    private static Marker Attached(PatternDocument doc, Marker ours, PatternDocument source, Marker theirs, int number)
    {
        int Id(int piece) => number * GuestModel.Step + piece;
        MarkerInstance To(MarkerInstance i) => i with { PieceId = Id(i.PieceId) };
        static bool Own(MarkerInstance i) => i.PieceId < GuestModel.Step;
        if (IsFresh(ours)) ours = ours with { Settings = theirs.Settings };
        var by = MarkerGeometry.Length(doc, ours);
        if (by > 0) by += ours.Options.GapMm;
        if (by > 0 && ours.Options.Pattern.PlaidMm is > 0 and var repeat) by = Math.Ceiling(by / repeat - 1e-9) * repeat;
        var groups = ours.Placements.Select(p => p.Group).DefaultIfEmpty(0).Max();
        var joined = ours.WithQuantities(number, theirs.SizeQuantities) with
        {
            Placements = [.. ours.Placements, .. MarkerGeometry.ValidPlacements(source, theirs).Where(p => Own(p.Instance))
                .Select(p => p with { Instance = To(p.Instance), Offset = p.Offset + new Vec2(by, 0), Group = p.Group == 0 ? 0 : p.Group + groups })],
            PieceCopies = Joined(ours.PieceCopies, theirs.PieceCopies.Where(c => c.Key < GuestModel.Step).Select(c => (Id(c.Key), c.Value))),
            Limits = Joined(ours.Limits, theirs.Limits.Where(l => l.Key < GuestModel.Step).Select(l => (Id(l.Key), l.Value))),
            Splits = Joined(ours.Splits, theirs.Splits.Where(s => Own(s.Key)).Select(s => (To(s.Key), s.Value))),
        };
        return joined;
    }

    private static Dictionary<K, V> Joined<K, V>(IReadOnlyDictionary<K, V> a, IEnumerable<(K, V)> b) where K : notnull
    {
        var all = a.ToDictionary(x => x.Key, x => x.Value);
        foreach (var (k, v) in b) all[k] = v;
        return all;
    }

    /// <summary>Sin ese modelo ni nada suyo en ninguna marcada.</summary>
    public static MarkerSet Without(PatternDocument doc, int number)
    {
        Found(doc, number);
        return new MarkerSet([.. doc.Markers.Select(m => Cleared(m, number))], doc.MarkerState.Shown, [.. doc.Guests.Where(g => g.Number != number)]);
    }

    /// <summary>La marcada sin nada de ese modelo.</summary>
    private static Marker Cleared(Marker m, int number) =>
        Forgetting(Keeping(m, number, _ => null), number, _ => true) with { GuestQuantities = m.GuestQuantities.Where(q => q.Key != number).ToDictionary(q => q.Key, q => q.Value) };

    /// <summary>
    /// Las marcadas después de cambiar las variantes (0.52): sin las que ya no están y sin las piezas que alguna ha dejado de llevar.
    /// </summary>
    internal static MarkerSet AfterVariants(PatternDocument doc)
    {
        var lines = doc.ForMarkers.Models.Select(x => x.Number).ToHashSet();
        return doc.MarkerState with
        {
            All = [.. doc.Markers.Select(m =>
            {
                foreach (var gone in m.GuestQuantities.Keys.Concat(m.Placements.Select(p => MarkerBook.ModelOf(p.Instance))).Where(n => !lines.Contains(n)).Distinct().ToArray()) m = Cleared(m, gone);
                var needed = MarkerGeometry.RequiredInstances(doc, m).ToHashSet();
                return m with { Placements = [.. m.Placements.Where(p => needed.Contains(p.Instance) || !MarkerBook.IsOurs(p.Instance.PieceId))] };
            })],
        };
    }

    /// <summary>
    /// Con el patrón de ese modelo leído otra vez de su archivo. Lo que hay colocado se queda en su sitio, cada pieza con su talla (se buscan por el nombre);
    /// se quitan las de piezas o tallas que ya no están.
    /// </summary>
    public static MarkerSet Refreshed(PatternDocument doc, int number, PatternDocument source)
    {
        var old = Found(doc, number);
        if (!source.PiecesOnTable.Any()) throw new ArgumentException("Ese patrón no tiene ninguna pieza.");
        int Now(int size) => size < old.Doc.CutSizes.Count ? GarmentModel.IndexOf(source.CutSizes, old.Doc.CutSizes.Names[size]) : -1;
        IReadOnlyList<int> Moved(IReadOnlyList<int> quantities)
        {
            var now = new int[source.CutSizes.Count];
            for (var k = 0; k < quantities.Count; k++)
                if (Now(k) is >= 0 and var i) now[i] += quantities[k];
            return now;
        }
        var matched = MatchFabrics(doc, source);
        var guest = old with
        {
            Doc = source.OnlyPattern(), Quantities = Moved(old.Quantities), Variant = source.Model.VariantOf(old.Variant)?.Number ?? 0,
            Fabrics = matched.ToDictionary(f => f.Key, f => old.Fabrics.GetValueOrDefault(f.Key) ?? f.Value),
        };
        return new MarkerSet([.. doc.Markers.Select(m => Forgetting(Keeping(m, number, i => Now(i.SizeIndex) is >= 0 and var k && source.FindPiece(i.PieceId % GuestModel.Step) is not null ? i with { SizeIndex = k } : null), number, id => source.FindPiece(id) is null)
            .WithQuantities(number, Moved(m.Quantities(number))))], doc.MarkerState.Shown, [.. doc.Guests.Select(g => g.Number == number ? guest : g)]);
    }

    /// <summary>Con otras prendas de ese modelo (0, el nuestro) en las marcadas de todos los tejidos. Lo que ya no se pide se quita de la tela.</summary>
    public static MarkerSet Ordered(PatternDocument doc, int number, IReadOnlyList<int> quantities)
    {
        var ours = MarkerBook.IsOurLine(number);
        var guest = ours ? null : Found(doc, number);
        if (quantities.Any(q => q is < 0 or > Marker.MaxQuantity)) throw new ArgumentException($"Las prendas de cada talla van de 0 a {Marker.MaxQuantity}.");
        // Las nuestras hay que apuntarlas también en las marcadas sin empezar: si no, saldrían con las de la orden.
        return new MarkerSet([.. (ours ? doc.MarkerKeys.Select(doc.MarkerOf) : doc.Markers).Select(m =>
        {
            if (!Follows(doc, m)) return m;
            var now = m.WithQuantities(number, [.. quantities]);
            var needed = MarkerGeometry.RequiredInstances(doc, now).ToHashSet();
            return Keeping(now, number, i => needed.Contains(i) ? i : null);
        })], doc.MarkerState.Shown, [.. doc.Guests.Select(g => g.Number == number ? guest! with { Quantities = [.. quantities] } : g)]);
    }

    /// <summary>Con otro nombre, con otros tejidos o en otra de sus variantes. Las piezas que ya no van en una marcada se quitan de ella.</summary>
    public static MarkerSet Changed(PatternDocument doc, int number, string name, IReadOnlyDictionary<string, string> fabrics, int? variant = null)
    {
        var guest = Found(doc, number) with { Name = Named(doc, number, name), Fabrics = fabrics };
        if (variant is { } v) guest = guest with { Variant = guest.Doc.Model.VariantOf(v)?.Number ?? 0 };
        string Goes(int pieceId) => !guest.Doc.Model.Carries(pieceId % GuestModel.Step, guest.Variant) ? "" : fabrics.GetValueOrDefault(guest.Doc.Model.CutOf(pieceId % GuestModel.Step, guest.Variant)?.Fabric ?? Costing.FabricsOf(guest.Doc)[0].Name) ?? "";
        return new MarkerSet([.. doc.Markers.Select(m => Keeping(m, number, i => Goes(i.PieceId) == m.Fabric ? i : null))], doc.MarkerState.Shown,
            [.. doc.Guests.Select(g => g.Number == number ? guest : g)]);
    }

    /// <summary>Las dos cosas de una vez: el nombre y los tejidos y, si se dan, las prendas.</summary>
    public static MarkerSet Edited(PatternDocument doc, int number, string name, IReadOnlyDictionary<string, string> fabrics, IReadOnlyList<int>? quantities, int? variant = null)
    {
        var now = Changed(doc, number, name, fabrics, variant);
        if (quantities is null) return now;
        // Qué piezas hacen falta depende de los tejidos: se cuentan ya con los nuevos.
        var apart = doc.CloneApart();
        apart.MarkerState = now;
        return Ordered(apart, number, quantities);
    }

    /// <summary>Sin los permisos ni las cantidades escritas de esas piezas del modelo: si no, los heredaría otra con el mismo número.</summary>
    private static Marker Forgetting(Marker m, int number, Func<int, bool> gone)
    {
        bool Stays(int id) => MarkerBook.ModelOf(id) != number || !gone(id % GuestModel.Step);
        return m with { Limits = m.Limits.Where(l => Stays(l.Key)).ToDictionary(l => l.Key, l => l.Value), PieceCopies = m.PieceCopies.Where(c => Stays(c.Key)).ToDictionary(c => c.Key, c => c.Value) };
    }

    /// <summary>Una copia del patrón con las marcadas así, para ver cómo quedaría. El de verdad no cambia.</summary>
    public static PatternDocument Applied(PatternDocument doc, MarkerSet now)
    {
        var copy = doc.CloneForPreview();
        copy.MarkerState = now;
        return copy;
    }

    /// <summary>La marcada de un tejido con lo que falta por colocar puesto detrás, en columnas: para hacerse una idea. Dice cuántas hay ya colocadas de verdad, que van delante.</summary>
    public static (Marker Laid, int Placed) AsLaid(PatternDocument doc, MarkerKey which)
    {
        var m = doc.MarkerOf(which);
        m = m with { Placements = MarkerGeometry.ValidPlacements(doc, m) };
        return (MarkerGeometry.LaidOut(doc, m, MarkerGeometry.Unplaced(doc, m)), m.Placements.Count);
    }

    private static Marker Keeping(Marker m, int number, Func<MarkerInstance, MarkerInstance?> now)
    {
        MarkerInstance? To(MarkerInstance i) => MarkerBook.ModelOf(i) == number ? now(i) : i;
        return m with
        {
            Placements = [.. m.Placements.Where(p => To(p.Instance) is not null).Select(p => p with { Instance = To(p.Instance)!.Value })],
            Splits = m.Splits.Where(s => To(s.Key) is not null).ToDictionary(s => To(s.Key)!.Value, s => s.Value),
        };
    }

    private static GuestModel Found(PatternDocument doc, int number) => doc.Guests.FirstOrDefault(g => g.Number == number) ?? throw new ArgumentException("Ese modelo ya no está en la marcada.");

    private static string Named(PatternDocument doc, int number, string name)
    {
        name = name.Trim();
        if (name.Length == 0) throw new ArgumentException("Escribe un nombre para el modelo.");
        if (name.Length > GuestModel.MaxNameLength || name.Any(char.IsControl)) throw new ArgumentException($"El nombre del modelo tiene como mucho {GuestModel.MaxNameLength} letras.");
        if (doc.Guests.Any(g => g.Number != number && Key(g.Name) == Key(name))) throw new ArgumentException($"Ya hay otro modelo que se llama «{name}».");
        return name;
    }
}
