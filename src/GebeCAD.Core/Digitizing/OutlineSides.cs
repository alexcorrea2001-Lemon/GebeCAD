using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Un lado de la pieza, de esquina a esquina. Guarda por dónde va el papel aunque se ponga recto, para poder volver a la curva.</summary>
public sealed record TracedSide(IReadOnlyList<Vec2> Path, bool IsStraight)
{
    public IReadOnlyList<Vec2> Points => IsStraight ? [Path[0], Path[^1]] : Path;

    public double LengthMm => Polyline.Length(Points);

    /// <summary>Por dónde va la raya de lápiz de la costura en ese lado, si se ve en la foto.</summary>
    public IReadOnlyList<Vec2>? Seam { get; init; }

    /// <summary>Los puntos de su costura puestos a mano (1.1.0), con sus dos esquinas: mandan sobre lo que se lee en la foto.</summary>
    public IReadOnlyList<Vec2>? Drawn { get; init; }

    /// <summary>Es la punta rota o cortada de una esquina (1.1.0), no un lado: la costura pasa del anterior al siguiente.</summary>
    public bool IsTip { get; init; }

    /// <summary>Por dónde pasa la costura puesta a mano.</summary>
    public IReadOnlyList<Vec2>? DrawnPath => Drawn is null ? null : Drawn.Count == 2 ? Drawn : CatmullRom.Sample(Drawn, 24);

    public TracedSide AsStraight(bool straight) => this with { IsStraight = straight, Drawn = Drawn is null || !straight ? null : [Drawn[0], Drawn[^1]] };

    public TracedSide Scaled(double factor)
    {
        IReadOnlyList<Vec2> By(IReadOnlyList<Vec2> points) => [.. points.Select(p => p * factor)];
        return this with { Path = By(Path), Seam = Seam is null ? null : By(Seam), Drawn = Drawn is null ? null : By(Drawn) };
    }

    /// <summary>Lo puesto a mano pasa a ser como una raya de lápiz: se puede cortar y juntar con otras.</summary>
    internal TracedSide Settled() => DrawnPath is { } path ? this with { Seam = path, Drawn = null } : this;
}

/// <summary>Parte el borde de una pieza por sus esquinas y dice qué lados son rectos (0.50).</summary>
public static class OutlineSides
{
    private const double StepMm = 0.5;

    /// <summary>Lados seguidos: donde acaba uno empieza el siguiente, y el último acaba donde empieza el primero.</summary>
    public static IReadOnlyList<TracedSide> Of(IReadOnlyList<Vec2> outline)
    {
        var ring = PaperFinder.Even(outline, StepMm);
        var n = ring.Length;
        var corners = Sharp(ring);
        if (corners.Count == 0) corners.Add(0);
        if (corners.Count == 1) corners.Add((corners[0] + (n / 2)) % n);
        corners.Sort();

        // Un lado que no es recto puede ser dos o tres rectas con un quiebro suave.
        foreach (var (from, to) in corners.Zip([.. corners.Skip(1), corners[0] + n]).ToArray()) Split(from, to, 2);
        void Split(int from, int to, int deep)
        {
            if (deep == 0 || Bend(ring, from, to) is not { } at) return;
            corners.Add(at);
            Split(from, at, deep - 1);
            Split(at, to, deep - 1);
        }
        corners = [.. corners.Select(c => c % n).Distinct().Order()];

        var tips = corners.Select((c, i) => Tip(ring, c, corners[(i + corners.Count - 1) % corners.Count], corners[(i + 1) % corners.Count])).ToArray();
        List<TracedSide> Sides() =>
        [
            .. corners.Select((from, i) =>
            {
                var to = corners[(i + 1) % corners.Count];
                var path = Smooth(Run(ring, from, to <= from ? to + n : to), tips[i], tips[(i + 1) % tips.Length]);
                return new TracedSide(path, IsStraight(path));
            }),
        ];
        // Entre dos lados rectos, la esquina es donde se cruzan sus dos rectas enteras: el temblor del corte junto a la punta no cuenta.
        var sides = Sides();
        for (var i = 0; i < corners.Count; i++)
        {
            var (before, after) = (sides[(i + corners.Count - 1) % corners.Count], sides[i]);
            if (!before.IsStraight || !after.IsStraight || before.LengthMm < 20 || after.LengthMm < 20) continue;
            var ((p, u), (q, v)) = (SheetView.FitLine(Middle(before.Path)), SheetView.FitLine(Middle(after.Path)));
            var cross = u.Cross(v);
            if (Math.Abs(cross) < 0.05) continue;
            var tip = p + (u * ((q - p).Cross(v) / cross));
            if (tip.DistanceTo(tips[i]) < 4) tips[i] = tip;
        }
        return Sides();

        static IReadOnlyList<Vec2> Middle(IReadOnlyList<Vec2> path) => [.. path.Skip(3).Take(Math.Max(3, path.Count - 6))];
    }

    /// <summary>¿Es recto lo que se lee de ese lado en la foto?</summary>
    internal static bool LooksStraight(TracedSide side) => side.Seam is { } seam ? CurvePoints.IsStraight(seam) : IsStraight(side.Path);

    /// <summary>Quita la esquina entre ese lado y el siguiente: quedan en uno.</summary>
    public static IReadOnlyList<TracedSide> Join(IReadOnlyList<TracedSide> sides, int index)
    {
        if (sides.Count <= 2) throw new ArgumentException("La pieza necesita al menos dos esquinas.");
        var next = (index + 1) % sides.Count;
        sides = [.. sides.Select((s, i) => i == index || i == next ? s.Settled() : s)];
        // La punta de una esquina que no lo es se alargó de más: por ahí se pasa seguido.
        var meet = sides[index].Path[^1];
        Vec2[] first = [.. sides[index].Path.Where((p, i) => i == 0 || p.DistanceTo(meet) > 4)], second = [.. sides[next].Path.Where((p, i) => i == sides[next].Path.Count - 1 || p.DistanceTo(meet) > 4)];
        Vec2[] path = [.. first, .. second];
        var seam = sides[index].Seam is { } a && sides[next].Seam is { } b ? a.Concat(b).ToArray() : null;
        var joined = new TracedSide(path, seam is null ? IsStraight(path) : CurvePoints.IsStraight(seam)) { Seam = seam };
        return next == 0 ? [.. sides.Skip(1).Take(sides.Count - 2), joined] : [.. sides.Take(index), joined, .. sides.Skip(next + 1)];
    }

    /// <summary>Pone una esquina en el sitio de ese lado más cercano a <paramref name="near"/>.</summary>
    public static IReadOnlyList<TracedSide> Split(IReadOnlyList<TracedSide> sides, int index, Vec2 near)
    {
        var side = sides[index].Settled();
        var at = Polyline.Closest(side.Points, near).Along;
        if (at < 8 || side.LengthMm - at < 8) throw new ArgumentException("Ahí ya hay una esquina: pulsa más lejos de la punta.");
        var (a, b) = Polyline.Split(side.Points, at);
        var (first, second) = (new TracedSide(a, side.IsStraight || IsStraight(a)), new TracedSide(b, side.IsStraight || IsStraight(b)));
        if (side.Seam is { } seam)
        {
            var (one, other) = Polyline.Split(seam, Polyline.Closest(seam, Polyline.AtDistance(side.Points, at).Point).Along);
            if (one.Count > 1 && other.Count > 1) (first, second) = (first with { Seam = one }, second with { Seam = other });
        }
        return [.. sides.Take(index), first, second, .. sides.Skip(index + 1)];
    }

    /// <summary>
    /// Deja seguido lo que hay entre dos sitios del borde, por el camino corto (1.1.0): si entre medias había esquinas, se quitan y los lados quedan en uno.
    /// Devuelve los lados y cuál es el nuevo.
    /// </summary>
    public static (IReadOnlyList<TracedSide> Sides, int Index) Bridge(IReadOnlyList<TracedSide> sides, (int Side, Vec2 At) a, (int Side, Vec2 At) b)
    {
        var n = sides.Count;
        double Along((int Side, Vec2 At) p) => sides.Take(p.Side).Sum(s => s.LengthMm) + Polyline.Closest(sides[p.Side].Points, p.At).Along;
        var total = sides.Sum(s => s.LengthMm);
        var ahead = ((Along(b) - Along(a)) % total + total) % total;
        if (ahead > total / 2) (a, b, ahead) = (b, a, total - ahead);
        if (ahead < 4) throw new ArgumentException("Los dos sitios están muy juntos: pulsa a los dos lados del trozo malo.");
        int[] run = [a.Side];
        while (run[^1] != b.Side) run = [.. run, (run[^1] + 1) % n];
        // Dando casi toda la vuelta por un mismo lado no queda nada que unir.
        if (run.Length == 1 && Polyline.Closest(sides[a.Side].Points, a.At).Along > Polyline.Closest(sides[a.Side].Points, b.At).Along) throw new ArgumentException("Pulsa los dos sitios en el mismo lado, o en dos seguidos.");
        if (n - run.Length < 1) throw new ArgumentException("La pieza necesita al menos dos esquinas.");
        var (first, last) = (sides[a.Side].Settled(), sides[b.Side].Settled());
        IReadOnlyList<Vec2>? Patched(IReadOnlyList<Vec2>? before, IReadOnlyList<Vec2>? after)
        {
            if (before is null || after is null) return null;
            var (from, to) = (Polyline.Closest(before, a.At), Polyline.Closest(after, b.At));
            Vec2[] head = from.Along < 0.5 ? [before[0]] : [.. Polyline.Split(before, from.Along).First];
            Vec2[] tail = Polyline.Length(after) - to.Along < 0.5 ? [after[^1]] : [.. Polyline.Split(after, to.Along).Second];
            // Con puntos por medio, para que el trozo nuevo pese lo que mide.
            var gap = tail[0] - head[^1];
            var steps = (int)(gap.Length / 2);
            return [.. head, .. Enumerable.Range(1, Math.Max(0, steps - 1)).Select(k => head[^1] + (gap * ((double)k / steps))), .. tail];
        }
        var (path, seam) = (Patched(first.Path, last.Path)!, Patched(first.Seam, last.Seam));
        var joined = new TracedSide(path, seam is null ? IsStraight(path) : CurvePoints.IsStraight(seam)) { Seam = seam };
        // El lado nuevo, donde estaba el primero de los que une.
        var kept = Enumerable.Range(0, n).Where(i => i == a.Side || !run.Contains(i)).ToList();
        return ([.. kept.Select(i => i == a.Side ? joined : sides[i])], kept.IndexOf(a.Side));
    }

    private static Vec2[] Run(Vec2[] ring, int from, int to) => [.. Enumerable.Range(from, to - from + 1).Select(i => ring[i % ring.Length])];

    /// <summary>
    /// Sitios donde el borde gira de golpe: se compara hacia dónde va antes y después, de lejos y de cerca. En una curva, de cerca casi no
    /// gira; en una esquina gira lo mismo.
    /// </summary>
    private static List<int> Sharp(Vec2[] ring)
    {
        var n = ring.Length;
        double Turn(int i, double skip, double reach)
        {
            var (a, b) = ((int)(skip / StepMm), (int)(reach / StepMm));
            var (before, after) = (Way(ring, i - b, i - a), Way(ring, i + a, i + b));
            return Math.Abs(Math.Atan2(before.Cross(after), before.Dot(after))) * 180 / Math.PI;
        }
        var turns = new double[n];
        Parallel.For(0, n, i =>
        {
            var wide = Turn(i, 2, 14);
            turns[i] = wide >= 20 && Turn(i, 1, 5) is var close && (close >= 0.7 * wide || (wide > 60 && close > 30)) ? wide : 0;
        });
        var gap = (int)(8 / StepMm);
        return [.. Enumerable.Range(0, n).Where(i => turns[i] > 0 && Enumerable.Range(1, gap).All(d => turns[(i + d) % n] <= turns[i] && turns[(i - d + n) % n] < turns[i]))];
    }

    /// <summary>
    /// Dónde se quiebra un lado que son dos rectas, o null si es recto o es una curva. En una curva partida en dos rectas, cada una se sigue
    /// separando una cuarta parte de lo que se separaba el lado entero; en un quiebro, casi nada.
    /// </summary>
    private static int? Bend(Vec2[] ring, int from, int to)
    {
        const int least = 40; // 2 cm
        const int tip = 6; // las esquinas salen redondeadas en la foto: sus últimos 3 mm no cuentan
        var run = Run(ring, from, to);
        if (run.Length < (2 * least) + (2 * tip) || IsStraight(run)) return null;
        run = run[tip..^tip];
        double Gap(int a, int b)
        {
            var d = (run[b] - run[a]).Normalized();
            var worst = 0.0;
            for (var i = a + 2; i < b - 1; i++) worst = Math.Max(worst, Math.Abs(d.Cross(run[i] - run[a])));
            return worst;
        }
        var whole = Gap(0, run.Length - 1);
        var at = Enumerable.Range(least, run.Length - (2 * least)).Where(i => i % 2 == 0).MinBy(i => Math.Max(Gap(0, i), Gap(i, run.Length - 1)));
        var (u, v) = ((run[at] - run[0]).Normalized(), (run[^1] - run[at]).Normalized());
        var turn = Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v))) * 180 / Math.PI;
        return turn >= 6 && Math.Max(Gap(0, at), Gap(at, run.Length - 1)) <= Math.Max(0.5, 0.1 * whole) ? from + tip + at : null;
    }

    /// <summary>Hacia dónde va el borde entre dos sitios.</summary>
    private static Vec2 Way(Vec2[] ring, int from, int to)
    {
        var n = ring.Length;
        var middle = Vec2.Zero;
        var count = to - from + 1;
        for (var i = from; i <= to; i++) middle += ring[((i % n) + n) % n] * (1.0 / count);
        // Pendiente por mínimos cuadrados respecto al camino: basta con el peso de cada punto.
        var way = Vec2.Zero;
        for (var i = from; i <= to; i++) way += (ring[((i % n) + n) % n] - middle) * (i - ((from + to) / 2.0));
        return way.Normalized();
    }

    /// <summary>La esquina exacta: donde se cruzan sus dos lados, sin contar la punta, que en la foto sale redondeada.</summary>
    private static Vec2 Tip(Vec2[] ring, int at, int before, int after)
    {
        var n = ring.Length;
        (Vec2 At, Vec2 Way)? Arm(int toward, int sign, bool whole)
        {
            var room = sign > 0 ? (toward - at + n) % n : (at - toward + n) % n;
            if (room == 0) room = n;
            // En una curva, cuanto más lejos se mira más se tuerce la recta: solo se llega hasta donde sigue siendo recta (1.1.0).
            for (var reach = Math.Min(36, (int)(room * 0.45)); reach >= 10; reach -= 4)
            {
                Vec2[] part = [.. Enumerable.Range(5, reach - 4).Select(k => ring[(at + (sign * k) + n) % n])];
                var line = SheetView.FitLine(part);
                double Aside(int from, int to) => Enumerable.Range(from, to - from).Average(k => line.Way.Cross(part[k] - line.At));
                var third = part.Length / 3;
                if (whole || reach < 14 || Math.Abs(Aside(third, part.Length - third) - ((Aside(0, third) + Aside(part.Length - third, part.Length)) / 2)) < 0.45) return line;
            }
            return null;
        }
        if (Arm(before, -1, true) is not { } a || Arm(after, 1, true) is not { } b) return ring[at];
        // En un quiebro suave hacen falta los brazos enteros: con dos trocitos, el cruce baila mucho.
        if (Math.Abs(a.Way.Cross(b.Way)) > 0.5) (a, b) = (Arm(before, -1, false) ?? a, Arm(after, 1, false) ?? b);
        var cross = a.Way.Cross(b.Way);
        if (Math.Abs(cross) < 0.05) return ring[at];
        var tip = a.At + (a.Way * ((b.At - a.At).Cross(b.Way) / cross));
        return tip.DistanceTo(ring[at]) < 5 ? tip : ring[at];
    }

    /// <summary>
    /// El papel se corta a mano y no queda del todo plano: un lado largo se da por recto aunque se separe un poco.
    /// </summary>
    private static bool IsStraight(IReadOnlyList<Vec2> path)
    {
        var (a, b) = (path[0], path[^1]);
        var length = a.DistanceTo(b);
        if (length < 1) return false;
        var d = (b - a).Normalized();
        var allowed = Math.Clamp(length * 0.005, 0.8, 2.2);
        // Un bultito en un sitio no lo hace curvo: en una curva de verdad se separa casi todo el lado.
        var gaps = path.Select(p => Math.Abs(d.Cross(p - a))).Order().ToArray();
        return gaps[(int)((gaps.Length - 1) * 0.82)] <= allowed && gaps[^1] <= 2.5 * allowed;
    }

    /// <summary>El camino sin el temblor del borde, de una esquina exacta a la otra.</summary>
    private static Vec2[] Smooth(Vec2[] run, Vec2 start, Vec2 end)
    {
        // Cerca de las puntas manda la esquina exacta, no la punta redondeada.
        const int skip = 6;
        if (run.Length < (2 * skip) + 4) return [start, end];
        Vec2[] raw = [start, .. run[skip..^skip], end];
        var along = new double[raw.Length];
        for (var i = 1; i < raw.Length; i++) along[i] = along[i - 1] + raw[i].DistanceTo(raw[i - 1]);
        var length = along[^1];
        var count = Math.Max(2, (int)Math.Round(length / 2));
        var result = new Vec2[count + 1];
        (result[0], result[^1]) = (start, end);
        for (var k = 1; k < count; k++)
        {
            var at = length * k / count;
            // Recta por mínimos cuadrados de lo que hay alrededor: quita el temblor sin aplanar la curva en las puntas.
            var sigma = Math.Clamp(Math.Min(at, length - at) * 0.6, 1, 4);
            double w = 0, wt = 0, wtt = 0;
            var (wp, wtp) = (Vec2.Zero, Vec2.Zero);
            var i = Array.BinarySearch(along, at - (3 * sigma));
            for (i = i < 0 ? ~i : i; i < raw.Length && along[i] <= at + (3 * sigma); i++)
            {
                var t = along[i] - at;
                var g = Math.Exp(-0.5 * t * t / (sigma * sigma)) * (i == 0 || i == raw.Length - 1 ? 6 : 1);
                (w, wt, wtt, wp, wtp) = (w + g, wt + (g * t), wtt + (g * t * t), wp + (raw[i] * g), wtp + (raw[i] * (g * t)));
            }
            var det = (w * wtt) - (wt * wt);
            result[k] = det < 1e-9 ? wp * (1 / w) : ((wp * wtt) - (wtp * wt)) * (1 / det);
        }
        return result;
    }
}
