using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Busca en la foto la raya de la costura de cada lado y la sigue (0.50). Con ella se corrige lo que engaña del borde cortado a tijera: una sisa
/// redonda que se cortó en esquina es una sola curva, y un quiebro suave que el borde disimula son dos lados.
/// </summary>
internal static class SeamReader
{
    /// <summary>Lo más que se da por roto de una esquina.</summary>
    private const double LongestTearMm = 42;

    /// <summary>Los lados con su raya (los que la tienen) y el margen medido en cada uno. <paramref name="views"/>: las fotos, cada una con su paso a los mm de estos lados.</summary>
    public static (IReadOnlyList<TracedSide> Sides, IReadOnlyList<double?> Margins) Read(IReadOnlyList<(PhotoImage Photo, PhotoPlane Plane)> views, IReadOnlyList<TracedSide> sides)
    {
        var (photo, plane) = views[0];
        var found = MarginFinder.Of(photo, plane, sides);
        if (MarginFinder.Proposed(found) is not { } usual) return (sides, found);
        var guess = SeamInside.Plan(sides, [.. found.Select((f, i) => f ?? usual[i])]).Paths;
        IReadOnlyList<Vec2>? Follow(IReadOnlyList<Vec2>? path) =>
            path is not null && PencilTracer.Follow(views, path, 5) is { } first ? PencilTracer.Follow(views, first, 1.6) ?? first : null;

        var list = sides.Select((s, i) => s with { Seam = Follow(guess[i]) }).ToList();

        // Una esquina rota o doblada (1.1.0): el papel la corta, pero las rayas de los dos lados siguen hasta cruzarse.
        for (var i = 0; i < list.Count && list.Count > 3; i++)
        {
            var (before, after) = (list[(i + list.Count - 1) % list.Count], list[(i + 1) % list.Count]);
            if (list[i].Seam is null && list[i].LengthMm < LongestTearMm && before.Seam is { } u && after.Seam is { } v && Goes(u, [.. v.Reverse()]) && Goes([.. v.Reverse()], u)) list[i] = list[i] with { IsTip = true };
        }

        // ¿La primera raya sigue recta, y se ve, hasta la segunda?
        bool Goes(IReadOnlyList<Vec2> one, IReadOnlyList<Vec2> other)
        {
            var ((p, a), (q, b)) = (SheetView.FitLine([.. one.TakeLast(20)]), SheetView.FitLine([.. other.TakeLast(20)]));
            var cross = a.Cross(b);
            if (Math.Abs(cross) < 0.3) return false;
            var meet = p + (a * ((q - p).Cross(b) / cross));
            var far = (meet - one[^1]).Dot(a);
            return far is > 2 and < 1.5 * LongestTearMm && PencilTracer.Follow(views, [meet - (a * Math.Max(far, 14)), meet], 1.2) is not null;
        }

        // Un lado muy corto no deja ver hacia dónde va la raya: si sigue sin esquina en el de más allá, se mira también ese.
        IReadOnlyList<Vec2> Longer(int side, int way)
        {
            var seam = list[side].Seam!;
            if (Polyline.Length(seam) >= 40 || list[(side + way + list.Count) % list.Count].Seam is not { } more) return seam;
            var (one, other) = way > 0 ? (seam, more) : (more, seam);
            return Turn(one, other, 2, 8) < 35 ? Bridge(one, other) : seam;
        }

        // Esquinas del borde que en la raya no lo son.
        for (var i = 0; i < list.Count && list.Count > 2;)
        {
            var next = (i + 1) % list.Count;
            if (list[i].Seam is { } a && list[next].Seam is { } b && !IsCorner(Longer(i, -1), Longer(next, 1)) && Follow(Bridge(a, b)) is { } whole)
            {
                var joined = OutlineSides.Join(list, i).ToList();
                // Al juntar el último con el primero, el lado nuevo queda al final.
                var at = next == 0 ? joined.Count - 1 : i;
                joined[at] = joined[at] with { Seam = whole };
                list = joined;
                if (next == 0) break;
            }
            else i++;
        }

        // Quiebros de la raya que en el borde no se notan.
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Seam is not { } seam) continue;
            // Las puntas no cuentan: ahí se cruzan las rayas de los dos lados.
            var (body, tip) = Body(seam);
            if (CurvePoints.Bend(body) is { } bend && bend + tip is var along && list.Count < 60)
                try
                {
                    var split = OutlineSides.Split(list, i, Polyline.AtDistance(seam, along).Point).ToList();
                    var (first, second) = Polyline.Split(seam, along);
                    (split[i], split[i + 1]) = (split[i] with { Seam = first }, split[i + 1] with { Seam = second });
                    list = split;
                    i--;
                    continue;
                }
                catch (ArgumentException)
                {
                    // El borde no deja sitio para otra esquina: se queda como está.
                }
            list[i] = list[i] with { IsStraight = CurvePoints.IsStraight(body) };
        }
        return (list, [.. list.Select((s, i) => s.Seam is { } seam ? Apart(seam, s.Path) : list.Count == found.Count ? found[i] : null)]);
    }

    /// <summary>A lo largo de cada raya, lo que se separa de ella la de esa foto sola: sitios y separación.</summary>
    public static IEnumerable<(Vec2 At, Vec2 Shift)> Drift(PhotoImage photo, PhotoPlane plane, IReadOnlyList<TracedSide> sides)
    {
        foreach (var seam in sides.Select(s => s.Seam).OfType<IReadOnlyList<Vec2>>())
        {
            if (PencilTracer.Follow([(photo, plane)], seam, 2) is not { } own) continue;
            // Las dos tienen un punto por milímetro, uno enfrente del otro.
            for (var i = 4; i < own.Count - 4; i += 8)
                if (Polyline.Closest(seam, own[i]) is { Distance: < 1.8 } hit) yield return (hit.Point, own[i] - hit.Point);
        }
    }

    /// <summary>La raya sin sus puntas, y cuánto se le ha quitado al principio.</summary>
    private static (IReadOnlyList<Vec2> Body, double Tip) Body(IReadOnlyList<Vec2> seam)
    {
        var length = Polyline.Length(seam);
        var tip = Math.Min(3, length * 0.1);
        return (Polyline.Split(Polyline.Split(seam, length - tip).First, tip).Second, tip);
    }

    /// <summary>Lo que hay de la raya al borde, sin contar las puntas.</summary>
    private static double Apart(IReadOnlyList<Vec2> seam, IReadOnlyList<Vec2> edge)
    {
        var skip = seam.Count / 6;
        var gaps = seam.Skip(skip).Take(Math.Max(1, seam.Count - (2 * skip))).Select(p => Polyline.Closest(edge, p).Distance).Order().ToArray();
        return gaps[gaps.Length / 2];
    }

    /// <summary>¿Las dos rayas se encuentran en esquina? En una curva, junto al encuentro casi no giran; en una esquina giran lo mismo que de lejos.</summary>
    private static bool IsCorner(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var (la, lb) = (Polyline.Length(a), Polyline.Length(b));
        var away = Turn(a, b, 14, 36);
        if (away >= 25) return Turn(a, b, 2, 10) >= 0.62 * away;
        // Poco giro: es esquina si son dos rectas y el quiebro cae ahí.
        var (near, reach) = (Math.Min(la, 90), Math.Min(lb, 90));
        Vec2[] both = [.. Bridge(Polyline.Split(a, la - near).Second, Polyline.Split(b, reach).First)];
        return CurvePoints.Bend(both) is { } at && Math.Abs(at - near) < 14;
    }

    /// <summary>Los grados que hay entre hacia dónde llega una y hacia dónde sale la otra, mirando de tan cerca a tan lejos (mm).</summary>
    private static double Turn(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, double near, double far)
    {
        var (la, lb) = (Polyline.Length(a), Polyline.Length(b));
        var (u, v) = (Polyline.AtDistance(a, la - Math.Min(near, la * 0.4)).Point - Polyline.AtDistance(a, la - Math.Min(far, la)).Point,
            Polyline.AtDistance(b, Math.Min(far, lb)).Point - Polyline.AtDistance(b, Math.Min(near, lb * 0.4)).Point);
        return Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v))) * 180 / Math.PI;
    }

    /// <summary>Las dos seguidas, sin las puntas, donde cada una se tuerce hacia la otra.</summary>
    private static IReadOnlyList<Vec2> Bridge(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var (la, lb) = (Polyline.Length(a), Polyline.Length(b));
        return [.. Polyline.Split(a, la - Math.Min(2.5, la * 0.2)).First, .. Polyline.Split(b, Math.Min(2.5, lb * 0.2)).Second];
    }
}
