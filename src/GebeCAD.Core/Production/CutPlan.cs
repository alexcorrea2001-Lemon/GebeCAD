namespace GebeCAD.Core.Production;

/// <summary>Una marcada del reparto: cuántas prendas lleva de cada talla y cuántas veces se corta en cada color.</summary>
public sealed record PlannedMarker(IReadOnlyList<int> Garments, IReadOnlyList<int> Times)
{
    /// <summary>Cuántas veces se corta en total.</summary>
    public int Repeats => Times.Sum();

    public bool Equals(PlannedMarker? o) => o is not null && Garments.SequenceEqual(o.Garments) && Times.SequenceEqual(o.Times);

    public override int GetHashCode() => HashCode.Combine(Garments.Sum(), Times.Sum(), Garments.Count);
}

/// <summary>
/// Límites del reparto; null, sin límite. <c>MaxTimes</c>: veces que se puede cortar de un tendido (las capas). <c>MaxGarments</c>: prendas en una marcada.
/// <c>MaxLengthMm</c>: largo de la mesa. <c>ExtraPct</c>: prendas de más que se aceptan de cada talla, en %.
/// </summary>
public sealed record PlanLimits(int? MaxTimes, int? MaxGarments, double? MaxLengthMm = null, double ExtraPct = 0);

/// <summary>
/// Reparto de una orden en marcadas (0.52), como el «Easy Plan» de AccuMark: qué tallas van juntas y cuántas capas lleva cada una para que salga lo que se
/// pide. Busca los menos tendidos posibles; a igualdad, las menos marcadas distintas, y después las más cortas, que son menos
/// piezas que colocar.
/// </summary>
public static class CutPlan
{
    /// <summary>Repartos a medias que se siguen a la vez: menos cuantas más tallas y colores haya, para que salga al momento.</summary>
    private static int WidthFor(int cells) => Math.Clamp(400 / cells, 6, 40);

    /// <summary>Un reparto a medias: lo que falta de cada color y talla, y lo que lleva hecho.</summary>
    private sealed record State(int[][] Left, PlannedMarker[] Made, int Lays, int Garments, int Missing)
    {
        public (int, int, int, int) Cost(int perLay) =>
            (Lays + (Missing == 0 ? 0 : perLay == int.MaxValue ? 1 : (Missing + perLay - 1) / perLay), Made.Length + (Missing > 0 ? 1 : 0), Missing, Garments);
    }

    /// <param name="wanted">Prendas que se piden: por color y, en cada uno, por talla.</param>
    /// <param name="lengths">Lo que gasta de largo una prenda de cada talla.</param>
    public static IReadOnlyList<PlannedMarker> Make(int[][] wanted, PlanLimits limits, IReadOnlyList<double>? lengths = null)
    {
        var (most, perLay) = (limits.MaxGarments ?? int.MaxValue, limits.MaxTimes ?? int.MaxValue);
        var full = most == int.MaxValue || perLay == int.MaxValue ? int.MaxValue : (int)Math.Min(int.MaxValue, (long)most * perLay);
        int[][] spare = [.. wanted.Select(c => c.Select(q => (int)(q * limits.ExtraPct / 100 + 1e-9)).ToArray())];
        var start = new State([.. wanted.Select(c => c.ToArray())], [], 0, 0, wanted.Sum(c => c.Sum()));
        if (start.Missing == 0) return [];
        State? best = null;
        var width = WidthFor(wanted.Length * wanted[0].Length);
        List<State> now = [start];
        while (now.Count > 0)
        {
            var next = new Dictionary<long, State>();
            foreach (var state in now)
                foreach (var after in Next(state))
                {
                    if (best is not null && after.Cost(full).CompareTo(best.Cost(full)) >= 0) continue;
                    if (after.Missing == 0)
                    {
                        best = after;
                        continue;
                    }
                    var key = KeyOf(after.Left);
                    if (!next.TryGetValue(key, out var known) || after.Cost(full).CompareTo(known.Cost(full)) < 0) next[key] = after;
                }
            now = [.. next.Values.Where(s => best is null || s.Cost(full).CompareTo(best.Cost(full)) < 0).OrderBy(s => s.Cost(full)).Take(width)];
        }
        // Las iguales, juntas; y primero las que más cortan.
        return [.. best!.Made.GroupBy(m => string.Join(',', m.Garments)).Select(g => new PlannedMarker(g.First().Garments, [.. Enumerable.Range(0, wanted.Length).Select(c => g.Sum(m => m.Times[c]))]))
            .OrderByDescending(m => m.Repeats * m.Garments.Sum()).ThenBy(m => string.Join(',', m.Garments), StringComparer.Ordinal)];

        static long KeyOf(int[][] left)
        {
            var key = 1469598103934665603L;
            foreach (var c in left) foreach (var q in c) key = unchecked((key ^ (q + 1)) * 1099511628211L);
            return key;
        }

        IEnumerable<State> Next(State s)
        {
            // Se parte de lo que falta de un color: los que más, primero.
            foreach (var c in Enumerable.Range(0, wanted.Length).Where(c => s.Left[c].Any(q => q > 0)).OrderByDescending(c => s.Left[c].Sum(q => Math.Max(0, q))).Take(3))
                foreach (var times in TimesFor(s.Left[c], spare[c]))
                {
                    int[]? before = null;
                    foreach (var finish in new[] { true, false })
                    {
                        if (Ratio(s.Left[c], spare[c], times, finish) is not { } garments || (before is not null && garments.AsSpan().SequenceEqual(before))) continue;
                        before = garments;
                        // Los demás colores que admitan esas mismas tallas van en el mismo tendido.
                        int[] all = [.. Enumerable.Range(0, wanted.Length).Select(o => o == c ? times : Fits(s.Left[o], garments))];
                        yield return After(s, garments, all);
                        if (all.Where((t, o) => o != c && t > 0).Any()) yield return After(s, garments, [.. all.Select((t, o) => o == c ? t : 0)]);
                    }
                }
        }

        // Cuántas veces puede convenir cortar la marcada: las que dejan alguna talla a cero con 1, 2, 3… prendas, y tendidos llenos.
        IEnumerable<int> TimesFor(int[] left, int[] more)
        {
            var some = new HashSet<int>();
            void Add(int t)
            {
                some.Add(t);
                if (t <= perLay) return;
                some.Add(perLay);
                some.Add(t / perLay * perLay);
            }
            for (var i = 0; i < left.Length; i++)
                for (var k = 1; k <= Math.Min(Math.Min(most, 12), left[i]); k++)
                {
                    Add(left[i] / k);
                    if (more[i] > 0) Add((left[i] + more[i]) / k);
                }
            return some.OrderDescending().Take(40);
        }

        int[]? Ratio(int[] left, int[] more, int times, bool finish)
        {
            var garments = new int[left.Length];
            var (count, length) = (0, 0.0);
            int Up(int i) => left[i] <= 0 ? 0 : (left[i] + more[i]) / times is var r && r > 0 && (r - 1) * times >= left[i] ? (left[i] + times - 1) / times : (left[i] + more[i]) / times;
            int[] top = [.. left.Select((_, i) => Up(i))];
            bool Room(int i) => garments[i] < top[i] && count < most && (count == 0 || limits.MaxLengthMm is not { } table || lengths is null || length + lengths[i] <= table + 1e-6);
            void Put(int i)
            {
                garments[i]++;
                count++;
                length += lengths?[i] ?? 0;
            }
            if (finish)
                // Primero las tallas que así se acaban, enteras.
                foreach (var i in Enumerable.Range(0, left.Length).Where(i => top[i] > 0).OrderBy(i => top[i] * times >= left[i] ? 0 : 1).ThenByDescending(i => top[i]))
                    while (Room(i)) Put(i);
            else
                // De una en una, siempre de la que más falta.
                while (true)
                {
                    var next = -1;
                    for (var i = 0; i < left.Length; i++)
                        if (Room(i) && (next < 0 || left[i] - garments[i] * times > left[next] - garments[next] * times)) next = i;
                    if (next < 0) break;
                    Put(next);
                }
            return count == 0 ? null : garments;
        }

        static int Fits(int[] left, int[] garments)
        {
            var times = int.MaxValue;
            for (var i = 0; i < left.Length; i++) if (garments[i] > 0) times = Math.Min(times, Math.Max(0, left[i]) / garments[i]);
            return times;
        }

        State After(State s, int[] garments, int[] times)
        {
            int[][] left = [.. s.Left.Select((row, c) => times[c] == 0 ? row : row.Select((q, i) => q - garments[i] * times[c]).ToArray())];
            var total = times.Sum();
            return new State(left, [.. s.Made, new PlannedMarker(garments, times)], s.Lays + (perLay == int.MaxValue ? 1 : (total + perLay - 1) / perLay), s.Garments + garments.Sum(), left.Sum(c => c.Sum(q => Math.Max(0, q))));
        }
    }
}
