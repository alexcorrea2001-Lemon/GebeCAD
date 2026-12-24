using GebeCAD.Core.Geometry;
using GebeCAD.Core.Markers;

namespace GebeCAD.Core.Model;

/// <summary>Arreglos y tallas especiales (0.45).</summary>
public sealed partial class PatternDocument
{
    private IReadOnlyList<Alteration> alterations = [];
    private IReadOnlyList<SpecialSize> specialSizes = [];
    private (SizeTable From, IReadOnlyList<SpecialSize> Special, SizeTable All)? cutSizes;

    public IReadOnlyList<Alteration> Alterations => alterations;

    private IReadOnlyList<GebeCAD.Core.Production.GarmentMeasure> measures = [];

    /// <summary>Medidas de la prenda (0.47).</summary>
    public IReadOnlyList<GebeCAD.Core.Production.GarmentMeasure> Measures => measures;

    internal void SetMeasures(IReadOnlyList<GebeCAD.Core.Production.GarmentMeasure> all)
    {
        measures = all;
        Version++;
    }

    public IReadOnlyList<SpecialSize> SpecialSizes => specialSizes;

    /// <summary>
    /// Todas las tallas que se pueden cortar: las de la tabla y, detrás, las especiales. Es la lista de la orden, la marcada, el plotter y el costo; el
    /// escalado sigue yendo por <see cref="Sizes"/>.
    /// </summary>
    public SizeTable CutSizes
    {
        get
        {
            if (cutSizes is not { } known || !ReferenceEquals(known.From, Sizes) || !ReferenceEquals(known.Special, specialSizes))
                cutSizes = known = (Sizes, specialSizes, specialSizes.Count == 0 ? Sizes : Sizes.With([.. specialSizes.Select(s => s.Name)]));
            return known.All;
        }
    }

    /// <summary>La talla de la tabla de la que sale: ella misma, si no es especial.</summary>
    public int TableSizeOf(int cutSize) =>
        cutSize < Sizes.Count ? cutSize : GebeCAD.Core.Production.GarmentModel.IndexOf(Sizes, specialSizes[cutSize - Sizes.Count].Size);

    internal void SetSpecial(IReadOnlyList<Alteration> all, IReadOnlyList<SpecialSize> sizes)
    {
        (alterations, specialSizes) = (all, sizes);
        sizeCopies.Clear();
        retouched.Clear();
        Version++;
    }

    /// <summary>Los arreglos giran con la pieza, como el escalado: lo que bajaba por la pierna sigue bajando por ella.</summary>
    internal void TurnAlterations(IReadOnlyDictionary<int, (int From, Func<Vec2, Vec2> Turn)> turned)
    {
        if (turned.Count == 0 || alterations.Count == 0) return;
        alterations = [.. alterations.Select(a =>
        {
            if (!turned.Values.Any(t => a.Points.ContainsKey(t.From))) return a;
            var points = new Dictionary<int, Vec2>(a.Points);
            foreach (var (id, (from, turn)) in turned)
                if (a.Points.TryGetValue(from, out var share)) points[id] = turn(share);
            return a with { Points = points };
        })];
    }

    /// <summary>El patrón de una talla especial: el de su talla, con cada punto movido lo que piden sus arreglos.</summary>
    private PatternDocument CopyForSpecial(int index)
    {
        return ForSize(TableSizeOf(index)).Altered(geometry.ForSize(index), specialSizes[index - Sizes.Count]);
    }

    private readonly Dictionary<(int, string), PatternDocument> retouched = [];

    /// <summary>El patrón en esa talla y con unos arreglos de más, para una sola pieza de la marcada (0.51).</summary>
    public PatternDocument ForSize(int sizeIndex, GebeCAD.Core.Markers.PieceRetouch? with)
    {
        if (with is null) return ForSize(sizeIndex);
        if (retouched.TryGetValue((sizeIndex, with.Key), out var known)) return known;
        return retouched[(sizeIndex, with.Key)] = ForSize(sizeIndex).Altered(new GeometryCache(), new SpecialSize("", "", with.Amounts));
    }

    /// <summary>Copia de esta talla con cada punto movido lo que piden los arreglos.</summary>
    private PatternDocument Altered(GeometryCache known, SpecialSize size)
    {
        var from = this;
        var moved = ShiftsOf(from, size);
        var copy = from.Copied(known, p => moved.TryGetValue(p.Id, out var by) ? p.Position + by : p.Position, p => p);
        // Los piquetes, en el mismo punto de su línea: la parte que se alarga se los lleva detrás.
        foreach (var piece in from.pieces.Where(p => p.Notches.Count > 0))
        {
            var notches = piece.Notches.Select(n => n.CrossLineId != 0 || from.FindLine(n.LineId) is not { } line ? n : n with { AlongMm = from.SamePlace(copy, line, n.AlongMm) }).ToArray();
            if (!notches.SequenceEqual(piece.Notches)) copy.ReplacePiece(copy.geometry.Reuse(piece, piece.WithNotches(notches)));
        }
        return copy;
    }

    /// <summary>
    /// Lo que se mueve cada punto. Los de en medio de una línea que no dicen nada van en proporción entre los que tienen a los lados, según el camino
    /// que hay hasta cada uno; las puntas que no dicen nada se quedan quietas.
    /// </summary>
    private Dictionary<int, Vec2> ShiftsOf(PatternDocument from, SpecialSize size)
    {
        var shifts = new Dictionary<int, Vec2>();
        foreach (var a in alterations)
        {
            if (!size.Amounts.TryGetValue(a.Name, out var amount) || amount == 0) continue;
            var own = new Dictionary<int, Vec2>();
            foreach (var line in from.lines)
            {
                var ids = line.PointIds;
                if (ids.Count < 3 || !ids.Any(a.Points.ContainsKey)) continue;
                var alongs = LineGeometry.VertexAlongs(from.LineVertices(line), line.Corners);
                Vec2 Share(int i) => a.Points.GetValueOrDefault(ids[i]);
                var last = 0;
                for (var i = 1; i < ids.Count; i++)
                {
                    if (i < ids.Count - 1 && !a.Points.ContainsKey(ids[i])) continue;
                    for (var k = last + 1; k < i; k++)
                    {
                        var part = alongs[i] - alongs[last] < 1e-9 ? 0 : (alongs[k] - alongs[last]) / (alongs[i] - alongs[last]);
                        own.TryAdd(ids[k], Share(last) + (Share(i) - Share(last)) * part);
                    }
                    last = i;
                }
            }
            foreach (var (id, share) in a.Points) own[id] = share;
            foreach (var (id, share) in own) shifts[id] = shifts.GetValueOrDefault(id) + share * amount;
        }
        return shifts;
    }

    /// <summary>
    /// Las marcadas con las tallas de ahora: apuntan cada talla por su sitio en la lista, y al cambiarla cada pieza tiene que seguir siendo de la suya.
    /// <paramref name="now"/> dice dónde ha ido a parar cada una, o −1 si ya no está.
    /// </summary>
    internal void MoveMarkerSizes(Func<int, int> now, int count)
    {
        // Las de los modelos añadidos llevan sus propias tallas: no cambian.
        MarkerInstance? To(MarkerInstance i) => !MarkerBook.IsOurs(i.PieceId) ? i : now(i.SizeIndex) is >= 0 and var k ? i with { SizeIndex = k } : null;
        markers = [.. markers.Select(m =>
        {
            int[] Moved(IReadOnlyList<int> old)
            {
                var quantities = new int[count];
                for (var i = 0; i < old.Count; i++)
                    if (old[i] > 0 && now(i) is >= 0 and var k) quantities[k] += old[i];
                return quantities;
            }
            return m with
            {
                SizeQuantities = Moved(m.SizeQuantities),
                GuestQuantities = m.GuestQuantities.ToDictionary(q => q.Key, q => MarkerBook.IsOurLine(q.Key) ? Moved(q.Value) : q.Value),
                Placements = [.. m.Placements.Where(p => To(p.Instance) is not null).Select(p => p with { Instance = To(p.Instance)!.Value })],
                Splits = m.Splits.Where(s => To(s.Key) is not null).ToDictionary(s => To(s.Key)!.Value, s => s.Value),
            };
        })];
        Version++;
    }
}
