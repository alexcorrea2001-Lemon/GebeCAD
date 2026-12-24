using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Cómo se coloca sola la marcada (0.44).</summary>
/// <param name="Time">Tiempo para buscar. Con cero, un solo intento.</param>
/// <param name="KeepPlaced">Las que ya están en la tela no se tocan: solo se colocan las de la bandeja.</param>
/// <param name="OnFold">Las que tienen línea de lomo van por la mitad, en el doblez de la tela.</param>
public sealed record AutoPlacing(TimeSpan Time, bool KeepPlaced = false, bool OnFold = false)
{
    /// <summary>Hilos que buscan a la vez; se deja uno libre para que el ordenador siga respondiendo.</summary>
    public int Workers { get; init; } = Math.Clamp(Environment.ProcessorCount - 1, 1, 12);

    public int Seed { get; init; } = 1;
}

/// <summary>La marcada colocada sola y las piezas que no caben en la tela de ninguna manera (se quedan en la bandeja).</summary>
public sealed record AutoPlaced(Marker Marker, IReadOnlyList<MarkerInstance> TooBig);

/// <summary>Colocación automática y compactar (0.44), con los permisos, el tendido, las rayas y las zonas malas de la marcada.</summary>
public static partial class MarkerGeometry
{
    /// <summary>Lo que mide cada franja en la que se parte la tela para buscar (mm).</summary>
    private const double NestRowMm = 2.5;

    /// <summary>Una pieza que hay que colocar: cómo queda en cada postura, apoyada en la esquina.</summary>
    private sealed record AutoUnit(IReadOnlyList<Placement[]> Poses, NestItem Item);

    /// <summary>
    /// Coloca las piezas sola. Las unidas van juntas y como estén; las que están en el doblez, siguen en él. Se puede parar en cualquier momento y da la
    /// mejor encontrada. <paramref name="better"/> avisa desde otro hilo con cada mejora, y <paramref name="done"/>, de por dónde va (0 a 1).
    /// </summary>
    public static AutoPlaced PlaceAll(PatternDocument doc, Marker m, AutoPlacing how, Action<Marker>? better = null, Action<double>? done = null, CancellationToken stop = default)
    {
        var o = m.Options;
        var (low, high) = (o.LowSelvedgeMm, m.LayWidthMm - o.HighSelvedgeMm);
        var rows = Math.Max(1, (int)Math.Round((high - low) / NestRowMm));
        var row = (high - low) / rows;

        var standing = how.KeepPlaced ? ValidPlacements(doc, m) : [];
        var units = new List<AutoUnit>();
        var tooBig = new List<MarkerInstance>();
        foreach (var block in ToPlace(doc, m, how))
        {
            var unit = UnitOf(doc, m, block, standing, low, row, rows);
            if (unit is null) tooBig.AddRange(block.Select(p => p.Instance));
            else units.Add(unit);
        }
        if (units.Count == 0) return new AutoPlaced(how.KeepPlaced ? m : m with { Placements = [] }, tooBig);

        var walls = new List<(NestShape, float, int)>();
        void Wall(IReadOnlyList<Vec2> shape, double gap)
        {
            if (shape.Max(v => v.Y) > low + 1e-6 && shape.Min(v => v.Y) < high - 1e-6) walls.Add((NestShape.Of([shape], row, low, rows, gap, false), 0, 0));
        }
        foreach (var f in m.Flaws) Wall(f.Outline, 0);
        foreach (var g in GuideWalls(m)) Wall(g.Shape, 0);
        foreach (var p in standing) Wall(SpaceShape(doc, m, p) ?? ShapeOf(doc, m, p), GapAround(m, p));

        var nest = new Nester(units.Select(u => u.Item).ToArray(), rows, walls, standing.Select(p => ShapeOf(doc, m, p).Max(v => v.X)).DefaultIfEmpty(0).Max());
        Marker Made(Nester.Result r)
        {
            var list = standing.ToList();
            for (var i = 0; i < units.Count; i++)
            {
                var (spot, unit) = (r.Spots[i], units[i]);
                var pose = unit.Item.Poses[spot.Pose];
                // La que va contra el doblez de arriba apoya en él, no en su franja.
                var y = pose.Row is > 0 ? high - pose.Height * row : low + spot.Row * row;
                list.AddRange(Shift(unit.Poses[spot.Pose], new Vec2(spot.X, y)));
            }
            return m with { Placements = list };
        }

        var best = nest.Draft(null, stop);
        better?.Invoke(Made(best));
        if (how.Time > TimeSpan.Zero && !stop.IsCancellationRequested)
            best = nest.Improve(best, how.Time, how.Workers, better is null ? null : r => better(Made(r)), done, stop, how.Seed);
        var made = Made(best);
        return new AutoPlaced(Compacted(doc, made, Enumerable.Range(standing.Count, made.Placements.Count - standing.Count), stop), tooBig);
    }

    /// <summary>Lo que hay que colocar: cada pieza suelta o cada grupo de unidas, con las del doblez ya dobladas.</summary>
    private static List<Placement[]> ToPlace(PatternDocument doc, Marker m, AutoPlacing how)
    {
        var blocks = new List<Placement[]>();
        var now = m;
        if (!how.KeepPlaced)
        {
            if (how.OnFold)
                now = now with { Placements = [.. now.Placements.Select(p => p.Group == 0 && Exists(doc, p) && CanFold(doc, m, p.Instance) ? p with { Folded = true, TiltDeg = 0 } : p)] };
            // Solo las que siguen haciendo falta: con más dobladas cambian las cuentas.
            var needed = RequiredInstances(doc, now).ToHashSet();
            now = now with { Placements = [.. ValidPlacements(doc, now).Where(p => needed.Contains(p.Instance))] };
            foreach (var unit in Units(doc, now, Enumerable.Range(0, now.Placements.Count))) blocks.Add([.. unit.Select(i => now.Placements[i])]);
        }
        // De una doblada sale una y de las demás dos: al ir doblando puede hacer falta alguna más.
        while (Unplaced(doc, now) is { Count: > 0 } pending)
        {
            Placement[] more = [.. pending.Select(i => new Placement(i, Vec2.Zero, StartsRotated(doc, m, i), StartsFlipped(doc, m, i)) { Folded = how.OnFold && CanFold(doc, m, i) })];
            blocks.AddRange(more.Select(p => new[] { p }));
            now = now with { Placements = [.. now.Placements, .. more] };
        }
        return blocks;
    }

    /// <summary>La mitad del hueco que hay que dejar entre dos piezas, más el suyo.</summary>
    private static double GapAround(Marker m, Placement p) => m.Options.GapMm / 2 + PermitsOf(m, p.Instance.PieceId).ExtraGapMm;

    /// <summary>Las posturas que se le permiten y en las que cabe. Null si no cabe de ninguna.</summary>
    private static AutoUnit? UnitOf(PatternDocument doc, Marker m, Placement[] block, IReadOnlyList<Placement> standing, double low, double row, int rows)
    {
        var poses = new List<Placement[]>();
        if (block.Length > 1) poses.Add(block);
        else
        {
            var p = block[0];
            var permits = PermitsOf(m, p.Instance.PieceId);
            var start = StartsRotated(doc, m, p.Instance);
            // Media pieza en el doblez es igual volteada: en tubular puede ir en cualquiera de los dos dobleces.
            foreach (var flipped in (p.Folded ? m.Options.Spread == FabricSpread.Tubular : permits.Flip) ? [false, true] : new[] { false })
                foreach (var turned in permits.HalfTurn ? [start, !start] : new[] { start })
                    foreach (var tilt in p.Folded ? [0] : Tilts(permits.MaxTiltDeg))
                        poses.Add([OnFold(doc, m, p with { Flipped = flipped, Rotated180 = turned, TiltDeg = tilt })]);
        }

        var (kept, nest) = (new List<Placement[]>(), new List<NestPose>());
        var seen = new List<Vec2[]>();
        foreach (var pose in poses)
        {
            var (min, _) = BoxOf(doc, m, pose);
            var there = Shift(pose, min * -1);
            Vec2[][] shapes = [.. there.Select(p => ShapeOf(doc, m, p))];
            // Si es simétrica, girada o volteada queda igual: no hay que probarla dos veces.
            Vec2[] all = [.. shapes.SelectMany(s => s)];
            if (seen.Any(s => SameSpots(s, all))) continue;
            seen.Add(all);
            var size = Bounds(all).Max;
            var tall = Math.Max(1, (int)Math.Ceiling(size.Y / row - 1e-6));
            var above = there[0].Folded && there[0].Flipped != there[0].Rotated180;
            (double, double)? matchX = null, matchRow = null;
            foreach (var mark in there.SelectMany(p => MarksOf(doc, m, p).Select(x => (p, x))).OrderBy(t => t.x.Number).ToArray())
            {
                var (repeat, target) = mark.x.Along ? (m.Options.Pattern.StripeMm, m.Options.Pattern.StripeOffsetMm) : (m.Options.Pattern.PlaidMm, m.Options.Pattern.PlaidOffsetMm);
                // Las que casan con otras piezas de la prenda se llevan todas a la misma raya de la tela: así casan también entre ellas.
                var off = OffBy(doc, m, mark.p, mark.x, standing) ?? target - mark.x.AtMm;
                if (mark.x.Along) matchRow ??= (repeat / row, (off - low) / row);
                else matchX ??= (repeat, off);
            }
            var folded = there[0].Folded;
            var gap = there.Max(p => GapAround(m, p));
            var loose = matchRow is not null && !folded;
            var shape = NestShape.Of([.. there.Select((p, i) => SpaceShape(doc, m, p) ?? shapes[i])], row, above ? size.Y - tall * row : 0, tall, gap, loose);
            var made = new NestPose(shape, size.X, size.Y / row, folded ? above ? rows - tall : 0 : null, matchX, folded ? null : matchRow);
            if (!Nester.HasRoom(made, rows)) continue;
            kept.Add(there);
            nest.Add(made);
        }
        return kept.Count == 0 ? null : new AutoUnit(kept, new NestItem(nest, block.Sum(p => Math.Abs(Polygon.SignedArea(ShapeOf(doc, m, p))))));
    }

    /// <summary>Inclinaciones que se prueban: recta, a tope y a medias, y si se puede girar mucho, también de 45 en 45.</summary>
    private static IEnumerable<double> Tilts(double max)
    {
        if (max <= 0) return [0];
        var list = new List<double> { 0, max / 2, -max / 2, max, -max };
        if (max >= 45) list.AddRange([45, -45]);
        return list.Distinct();
    }

    private static bool SameSpots(Vec2[] a, Vec2[] b) => a.Length == b.Length && a.All(v => b.Any(w => v.DistanceTo(w) < 0.05));

    /// <summary>
    /// Compacta: arrima cada pieza todo lo que puede hacia el principio, también en diagonal, mientras la marcada se acorte. No gira ni cambia el orden.
    /// Nunca la deja peor.
    /// </summary>
    public static Marker Compacted(PatternDocument doc, Marker m, IEnumerable<int> chosen, CancellationToken stop = default)
    {
        int[] all = [.. WithGroups(m, chosen).Where(i => Exists(doc, m.Placements[i]))];
        if (all.Length == 0) return m;
        var (best, wrong) = (m, Issues(doc, m).Count);
        for (var round = 0; round < 6; round++)
        {
            var (now, before) = (best, Length(doc, best));
            foreach (var up in new[] { 0, 1, 0, -1 })
            {
                if (stop.IsCancellationRequested) break;
                now = Slide(doc, now, all, -1, up);
            }
            var length = Length(doc, now);
            var left = Issues(doc, now).Count;
            // Si quita algo que estaba en rojo, vale aunque se alargue una pizca.
            if (left > wrong || (left == wrong && length > before + 1e-6)) break;
            (best, wrong) = (now, left);
            if (stop.IsCancellationRequested || before - length < 0.5) break;
        }
        return best;
    }
}
