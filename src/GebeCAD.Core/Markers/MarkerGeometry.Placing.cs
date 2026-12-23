using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Una prenda de la que faltan piezas por colocar: talla, número dentro de su talla (desde 0) y las piezas que faltan.</summary>
public sealed record PendingGarment(int SizeIndex, int Number, IReadOnlyList<MarkerInstance> Pieces);

/// <summary>
/// Colocar en la marcada (0.42), como en AccuMark: arrimar en ocho direcciones, girar, voltear, mover, centrar en un hueco, unir piezas, bajar prendas
/// enteras y copiar la colocación de otra marcada. Los números de pieza son los de <see cref="Marker.Placements"/>. Las unidas se tratan como una sola.
/// </summary>
public static partial class MarkerGeometry
{
    private static bool Exists(PatternDocument doc, Placement p) => doc.FindPiece(p.Instance.PieceId) is not null && p.Instance.SizeIndex < doc.Sizes.Count;

    /// <summary>Las elegidas y las que van unidas a ellas.</summary>
    public static IReadOnlyList<int> WithGroups(Marker m, IEnumerable<int> chosen)
    {
        var set = chosen.Where(i => i >= 0 && i < m.Placements.Count).ToHashSet();
        var groups = set.Select(i => m.Placements[i].Group).Where(g => g > 0).ToHashSet();
        return Enumerable.Range(0, m.Placements.Count).Where(i => set.Contains(i) || groups.Contains(m.Placements[i].Group)).ToArray();
    }

    /// <summary>Lo elegido, repartido en lo que se mueve de una vez: cada pieza suelta o cada grupo de unidas.</summary>
    private static IReadOnlyList<int[]> Units(PatternDocument doc, Marker m, IEnumerable<int> chosen) =>
        [.. WithGroups(m, chosen).Where(i => Exists(doc, m.Placements[i])).GroupBy(i => m.Placements[i].Group is > 0 and var g ? g : -1 - i).Select(g => g.ToArray())];

    private static Marker With(Marker m, IReadOnlyList<int> indexes, IReadOnlyList<Placement> now)
    {
        var list = m.Placements.ToArray();
        for (var i = 0; i < indexes.Count; i++) list[indexes[i]] = now[i];
        return m with { Placements = list };
    }

    /// <summary>Hace lo mismo a cada pieza suelta y a cada grupo de unidas de lo elegido.</summary>
    private static Marker Each(PatternDocument doc, Marker m, IEnumerable<int> chosen, Func<Placement[], IReadOnlyList<Placement>> change)
    {
        foreach (var unit in Units(doc, m, chosen)) m = With(m, unit, change([.. unit.Select(i => m.Placements[i])]));
        return m;
    }

    private static (Vec2 Min, Vec2 Max) Box(IEnumerable<IReadOnlyList<Vec2>> shapes)
    {
        var (min, max) = (new Vec2(double.MaxValue, double.MaxValue), new Vec2(double.MinValue, double.MinValue));
        foreach (var s in shapes)
            foreach (var v in s)
            {
                min = new Vec2(Math.Min(min.X, v.X), Math.Min(min.Y, v.Y));
                max = new Vec2(Math.Max(max.X, v.X), Math.Max(max.Y, v.Y));
            }
        return (min, max);
    }

    /// <summary>Lo que ocupan juntas esas piezas en la tela.</summary>
    public static (Vec2 Min, Vec2 Max) BoxOf(PatternDocument doc, IEnumerable<Placement> placements) => Box(placements.Select(p => PlacedShape(doc, p)));

    private static Placement[] Shift(IReadOnlyList<Placement> block, Vec2 by) => [.. block.Select(p => p with { Offset = p.Offset + by })];

    /// <summary>El grupo, metido dentro de la tela si se sale (sin cambiar cómo están entre ellas). Si no cabe a lo ancho, contra el borde de abajo.</summary>
    public static IReadOnlyList<Placement> Fitted(PatternDocument doc, Marker m, IReadOnlyList<Placement> block)
    {
        if (block.Count == 0) return block;
        var (min, max) = BoxOf(doc, block);
        var y = min.Y < 0 || max.Y - min.Y > m.FabricWidthMm ? -min.Y : max.Y > m.FabricWidthMm ? m.FabricWidthMm - max.Y : 0;
        var x = min.X < 0 ? -min.X : 0;
        return x == 0 && y == 0 ? block : Shift(block, new Vec2(x, y));
    }

    /// <summary>La pieza (o el grupo) con su centro en ese sitio y dentro de la tela.</summary>
    public static IReadOnlyList<Placement> CenteredAt(PatternDocument doc, Marker m, IReadOnlyList<Placement> block, Vec2 center)
    {
        var (min, max) = BoxOf(doc, block);
        return Fitted(doc, m, Shift(block, center - (min + max) * 0.5));
    }

    // ---------- Girar, voltear y mover ----------

    /// <summary>Media vuelta y lo que falte, entre −90 y 90.</summary>
    private static Placement WithAngle(Placement p, double degrees)
    {
        var a = Math.Round(degrees, 9) % 360;
        if (a <= -90) a += 360;
        return a <= 90 ? p with { Rotated180 = false, TiltDeg = a } : a <= 270 ? p with { Rotated180 = true, TiltDeg = a - 180 } : p with { Rotated180 = false, TiltDeg = a - 360 };
    }

    /// <summary>Transforma el grupo alrededor de su centro; <paramref name="change"/> dice cómo queda cada pieza y <paramref name="map"/>, adónde va.</summary>
    private static IReadOnlyList<Placement> Around(PatternDocument doc, Marker m, Placement[] block, Func<Placement, Placement> change, Func<Vec2, Affine2> map)
    {
        var (min, max) = BoxOf(doc, block);
        var turn = map((min + max) * 0.5);
        return Fitted(doc, m, [.. block.Select(p =>
        {
            var now = change(p) with { Offset = Vec2.Zero };
            return now with { Offset = PlacedMap(doc, p).Then(turn).Apply(Vec2.Zero) - PlacedMap(doc, now).Apply(Vec2.Zero) };
        })]);
    }

    /// <summary>Gira los grados que se digan (positivo = al contrario que las agujas del reloj), cada una en su sitio.</summary>
    public static Marker Turned(PatternDocument doc, Marker m, IEnumerable<int> chosen, double degrees) =>
        Each(doc, m, chosen, block => Turned(doc, m, block, degrees));

    public static IReadOnlyList<Placement> Turned(PatternDocument doc, Marker m, Placement[] block, double degrees) =>
        Around(doc, m, block, p => WithAngle(p, GrainAngle(doc, p) + degrees), c => Affine2.Rotation(c, degrees * Math.PI / 180));

    /// <summary>Voltea (de arriba abajo), cada una en su sitio.</summary>
    public static Marker Flipped(PatternDocument doc, Marker m, IEnumerable<int> chosen) => Each(doc, m, chosen, block => Flipped(doc, m, block));

    public static IReadOnlyList<Placement> Flipped(PatternDocument doc, Marker m, Placement[] block) =>
        Around(doc, m, block, p => p with { Flipped = !p.Flipped, TiltDeg = p.TiltDeg == 0 ? 0 : -p.TiltDeg }, c => new Affine2(1, 0, 0, -1, new Vec2(0, 2 * c.Y)));

    /// <summary>Quita lo inclinado: el hilo vuelve a ir a lo largo. La media vuelta se queda. Las unidas se enderezan cada una en su sitio.</summary>
    public static Marker Straightened(PatternDocument doc, Marker m, IEnumerable<int> chosen)
    {
        foreach (var i in WithGroups(m, chosen).Where(i => m.Placements[i].TiltDeg != 0 && Exists(doc, m.Placements[i])))
        {
            var p = m.Placements[i];
            m = With(m, [i], Around(doc, m, [p], x => x with { TiltDeg = 0 }, c => Affine2.Rotation(c, -p.TiltDeg * Math.PI / 180)));
        }
        return m;
    }

    /// <summary>Mueve todo lo elegido lo mismo. Si algo llega al borde de la tela, se para todo, para que no cambie cómo están entre ellas.</summary>
    public static Marker Moved(PatternDocument doc, Marker m, IEnumerable<int> chosen, Vec2 by)
    {
        var all = WithGroups(m, chosen).Where(i => Exists(doc, m.Placements[i])).ToArray();
        if (all.Length == 0) return m;
        var block = all.Select(i => m.Placements[i]).ToArray();
        var (min, max) = BoxOf(doc, block);
        by = new Vec2(Math.Max(by.X, Math.Min(0, -min.X)), Math.Clamp(by.Y, Math.Min(0, -min.Y), Math.Max(0, m.FabricWidthMm - max.Y)));
        return With(m, all, Shift(block, by));
    }

    // ---------- Unir ----------

    /// <summary>Une las piezas elegidas: desde entonces se mueven, giran y se arriman como una sola.</summary>
    public static Marker Grouped(Marker m, IReadOnlyCollection<int> chosen)
    {
        if (chosen.Distinct().Count() < 2) throw new ArgumentException("Elige dos piezas o más para unirlas.");
        var next = m.Placements.Select(p => p.Group).DefaultIfEmpty(0).Max() + 1;
        var all = WithGroups(m, chosen);
        return With(m, all, [.. all.Select(i => m.Placements[i] with { Group = next })]);
    }

    public static Marker Ungrouped(Marker m, IEnumerable<int> chosen)
    {
        var all = WithGroups(m, chosen);
        return With(m, all, [.. all.Select(i => m.Placements[i] with { Group = 0 })]);
    }

    // ---------- Arrimar ----------

    /// <summary>
    /// Arrima lo elegido hacia ese lado (−1, 0 o 1 a lo largo y a lo ancho) hasta que toca otra pieza, una zona mala o el borde de la tela, dejando la
    /// separación. En diagonal, al tocar resbala hacia los dos lados mientras puede. Van de una en una, primero la que está más cerca de ese lado.
    /// A la derecha, donde la tela no acaba, el tope es el final de la marcada.
    /// </summary>
    public static Marker Slide(PatternDocument doc, Marker m, IEnumerable<int> chosen, int dx, int dy)
    {
        if (dx == 0 && dy == 0) return m;
        var units = Units(doc, m, chosen);
        double Front(int[] unit)
        {
            var (min, max) = BoxOf(doc, unit.Select(i => m.Placements[i]));
            return (dx > 0 ? -max.X : dx < 0 ? min.X : 0) + (dy > 0 ? -max.Y : dy < 0 ? min.Y : 0);
        }
        // Los contornos se calculan una vez: solo cambia el de lo que se mueve.
        Wall?[] walls = [.. m.Placements.Select(p => Exists(doc, p) ? new Wall(ShapeOf(doc, p), m.Options.GapMm) : null)];
        foreach (var unit in units.OrderBy(Front).ToArray())
        {
            var now = SlideBlock(doc, m, [.. unit.Select(i => m.Placements[i])], [.. walls.Where((w, i) => w is not null && !unit.Contains(i)).Select(w => w!)], dx, dy);
            m = With(m, unit, now);
            for (var i = 0; i < unit.Length; i++) walls[unit[i]] = new Wall(ShapeOf(doc, now[i]), m.Options.GapMm);
        }
        return m;
    }

    private static Wall[] Walls(PatternDocument doc, Marker m, IReadOnlyList<Placement> others) => [.. others.Select(p => new Wall(ShapeOf(doc, p), m.Options.GapMm))];

    private static IEnumerable<Wall> FlawWalls(Marker m) => m.Flaws.Select(f => new Wall(f.Outline, 0));

    /// <summary>Arrima una pieza o un grupo. Si empieza encima de otra, primero sale hacia atrás justo hasta tocarla; si no hay sitio, se queda como está.</summary>
    public static IReadOnlyList<Placement> SlideBlock(PatternDocument doc, Marker m, IReadOnlyList<Placement> block, IReadOnlyList<Placement> others, int dx, int dy) =>
        SlideBlock(doc, m, block, Walls(doc, m, others), dx, dy);

    private static IReadOnlyList<Placement> SlideBlock(PatternDocument doc, Marker m, IReadOnlyList<Placement> block, Wall[] pieces, int dx, int dy)
    {
        var start = Fitted(doc, m, block);
        var shapes = start.Select(p => ShapeOf(doc, p)).ToArray();
        Wall[] walls = [.. pieces, .. FlawWalls(m)];
        var end = pieces.Length == 0 ? 0 : pieces.Max(w => w.Max.X);
        var by = Vec2.Zero;
        void Go(Vec2 step)
        {
            by += step;
            foreach (var s in shapes)
                for (var i = 0; i < s.Length; i++) s[i] += step;
        }
        var d = new Vec2(dx, dy) * (1 / Math.Sqrt(dx * dx + dy * dy));
        if (shapes.Any(s => walls.Any(w => Sliding.Clash(s, w.Shape, w.Gap))))
        {
            if (Sliding.Escape(shapes, walls, d * -1, Room(doc, m, shapes, d * -1, null)) is not double back) return start;
            Go(d * -back);
        }
        double Advance(Vec2 way)
        {
            var room = Math.Max(0, Room(doc, m, shapes, way, end));
            var move = room <= 0 ? 0 : Sliding.Reach(shapes, walls, way, room) ?? room;
            if (move > 0) Go(way * move);
            return move;
        }
        Advance(d);
        if (dx != 0 && dy != 0)
            for (var i = 0; i < 40; i++)
                if (Advance(new Vec2(dx, 0)) + Advance(new Vec2(0, dy)) < 0.01) break;
        return by == Vec2.Zero ? start : Shift(start, by);
    }

    /// <summary>Lo que queda hasta el borde de la tela en esa dirección. A la derecha no acaba: hasta <paramref name="end"/>, o de sobra si es null.</summary>
    private static double Room(PatternDocument doc, Marker m, IReadOnlyList<IReadOnlyList<Vec2>> shapes, Vec2 d, double? end)
    {
        var (min, max) = Box(shapes);
        var guard = m.Options.EffectiveSelvedgeMm;
        var room = double.MaxValue;
        if (d.X < -1e-9) room = Math.Min(room, min.X / -d.X);
        if (d.X > 1e-9) room = Math.Min(room, ((end ?? Math.Max(Length(doc, m), m.Flaws.Select(f => f.Max.X).DefaultIfEmpty(0).Max()) + 2 * (max.X - min.X) + 1000) - max.X) / d.X);
        if (d.Y < -1e-9) room = Math.Min(room, (min.Y - guard) / -d.Y);
        if (d.Y > 1e-9) room = Math.Min(room, (m.FabricWidthMm - guard - max.Y) / d.Y);
        return room;
    }

    /// <summary>Centra lo elegido en el hueco en el que está: a la misma distancia de lo que tiene a cada lado. Por la derecha, solo si hay algo.</summary>
    public static Marker Centered(PatternDocument doc, Marker m, IEnumerable<int> chosen)
    {
        foreach (var unit in Units(doc, m, chosen))
        {
            var others = m.Placements.Where((p, i) => !unit.Contains(i) && Exists(doc, p)).ToArray();
            Wall[] walls = [.. Walls(doc, m, others), .. FlawWalls(m)];
            var block = Fitted(doc, m, [.. unit.Select(i => m.Placements[i])]);
            if (block.Any(p => walls.Any(w => Sliding.Clash(PlacedShape(doc, p), w.Shape, w.Gap)))) continue; // encima de otra no hay hueco que centrar
            for (var round = 0; round < 3; round++)
                foreach (var way in new[] { new Vec2(0, 1), new Vec2(1, 0) })
                {
                    Vec2[][] shapes = [.. block.Select(p => ShapeOf(doc, p))];
                    var before = Math.Max(0, Room(doc, m, shapes, way * -1, null));
                    before = Sliding.Reach(shapes, walls, way * -1, before) ?? before;
                    var room = Math.Max(0, Room(doc, m, shapes, way, null));
                    if ((Sliding.Reach(shapes, walls, way, room) ?? (way.X > 0 ? null : room)) is double after) block = Shift(block, way * ((after - before) / 2));
                }
            m = With(m, unit, block);
        }
        return m;
    }

    // ---------- Bajar prendas ----------

    /// <summary>Prendas a las que les faltan piezas por colocar, por talla.</summary>
    public static IReadOnlyList<PendingGarment> PendingGarments(PatternDocument doc, Marker m) =>
        [.. Unplaced(doc, m).GroupBy(i => (i.SizeIndex, Number: i.Copy / Math.Max(1, CopiesOf(doc, m, i.PieceId)))).OrderBy(g => g.Key.SizeIndex).ThenBy(g => g.Key.Number)
            .Select(g => new PendingGarment(g.Key.SizeIndex, g.Key.Number, [.. g]))];

    /// <summary>
    /// Baja esas piezas a la tela, en columnas detrás de lo que ya hay y sin montarse, para irlas arrimando. No busca el mejor sitio: solo las pone a mano.
    /// La segunda de cada par sale ya volteada.
    /// </summary>
    public static Marker LaidOut(PatternDocument doc, Marker m, IReadOnlyList<MarkerInstance> pieces)
    {
        var guard = m.Options.EffectiveSelvedgeMm;
        var air = Math.Max(10, m.Options.GapMm);
        var end = Length(doc, m);
        if (m.Flaws.Count > 0) end = Math.Max(end, m.Flaws.Max(f => f.Max.X));
        var x = end > 0 ? end + 50 : 0;
        var (y, wide) = (guard, 0.0);
        var list = m.Placements.ToList();
        foreach (var instance in pieces)
        {
            var p = new Placement(instance, Vec2.Zero, false, StartsFlipped(doc, m, instance));
            var size = BoxOf(doc, [p]).Max;
            if (y > guard && y + size.Y > m.FabricWidthMm - guard)
            {
                x += wide + air;
                (y, wide) = (guard, 0);
            }
            list.Add(p with { Offset = new Vec2(x, y) });
            y += size.Y + air;
            wide = Math.Max(wide, size.X);
        }
        return m with { Placements = list };
    }

    // ---------- Copiar otra marcada ----------

    /// <summary>
    /// Coloca las piezas como en otra marcada, de este proyecto o de otro: cada prenda toma el sitio de la que le toca por orden de talla, y cada pieza el
    /// de la que se llama igual o, si no la hay, el de la de su misma categoría, con su giro y centrada donde estaba. Lo que había colocado se quita.
    /// Devuelve también cuántas piezas quedan en la bandeja porque no tenían a quién copiar.
    /// </summary>
    public static (Marker Marker, int Left) CopyLayout(PatternDocument doc, Marker m, PatternDocument from, Marker source)
    {
        static string Key(string s) => GebeCAD.Core.Ui.CommandSearch.Normalize(s).Trim();
        var empty = m with { Placements = [] };
        var garments = PendingGarments(doc, empty);
        var models = ValidPlacements(from, source).GroupBy(p => (p.Instance.SizeIndex, Number: p.Instance.Copy / Math.Max(1, CopiesOf(from, source, p.Instance.PieceId))))
            .OrderBy(g => g.Key.SizeIndex).ThenBy(g => g.Key.Number).Select(g => g.OrderBy(p => p.Instance.Copy).ToList()).ToArray();
        var list = new List<Placement>();
        for (var g = 0; g < Math.Min(garments.Count, models.Length); g++)
        {
            var left = models[g];
            var waiting = garments[g].Pieces.ToList();
            void Match(Func<PatternDocument, int, string> key)
            {
                foreach (var instance in waiting.ToArray())
                {
                    var mine = key(doc, instance.PieceId);
                    var i = mine.Length == 0 ? -1 : left.FindIndex(p => key(from, p.Instance.PieceId) == mine);
                    if (i < 0) continue;
                    var (min, max) = BoxOf(from, [left[i]]);
                    list.Add(CenteredAt(doc, m, [left[i] with { Instance = instance }], (min + max) * 0.5)[0]);
                    left.RemoveAt(i);
                    waiting.Remove(instance);
                }
            }
            Match((d, id) => Key(d.FindPiece(id)!.Name));
            Match((d, id) => Key(d.InfoOfPiece(id).Category));
        }
        return (empty with { Placements = list }, garments.Sum(x => x.Pieces.Count) - list.Count);
    }
}
