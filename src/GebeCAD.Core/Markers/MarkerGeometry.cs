using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

/// <summary>Datos de la marcada (0.21). Capas y tela total solo con orden de producción.</summary>
public sealed record MarkerStats(double LengthMm, double EfficiencyPct, int Garments, double PerGarmentMm, int? Plies, double? TotalFabricMm, IReadOnlyList<string> Warnings);

/// <summary>Cálculos de la marcada: piezas pedidas, formas colocadas, solapes, largo, aprovechamiento y arrimado.</summary>
public static class MarkerGeometry
{
    private const double Tol = 0.01;

    /// <summary>Todas las piezas que pide la orden (pieza × talla × copias).</summary>
    public static IReadOnlyList<MarkerInstance> RequiredInstances(PatternDocument doc, Marker m)
    {
        var list = new List<MarkerInstance>();
        foreach (var piece in doc.PiecesOnTable)
            for (var k = 0; k < doc.Sizes.Count; k++)
                if (GebeCAD.Core.Production.Cutting.CutsInSize(doc, piece.Id, k))
                for (var c = 0; c < m.QuantityOf(k) * m.CopiesOf(piece.Id); c++)
                    list.Add(new MarkerInstance(piece.Id, k, c));
        return list;
    }

    /// <summary>Piezas pedidas que aún no están colocadas (la bandeja).</summary>
    public static IReadOnlyList<MarkerInstance> Unplaced(PatternDocument doc, Marker m)
    {
        var placed = ValidPlacements(doc, m).Select(p => p.Instance).ToHashSet();
        return RequiredInstances(doc, m).Where(i => !placed.Contains(i)).ToArray();
    }

    /// <summary>Colocaciones cuya pieza y talla siguen existiendo (las demás se ignoran).</summary>
    public static IReadOnlyList<Placement> ValidPlacements(PatternDocument doc, Marker m) =>
        m.Placements.Where(p => doc.FindPiece(p.Instance.PieceId) is not null && p.Instance.SizeIndex < doc.Sizes.Count).ToArray();

    /// <summary>
    /// Línea de corte de la pieza en su talla, girada para que su hilo vaya a lo largo de la tela (hacia +X) y con la
    /// esquina inferior izquierda en (0, 0).
    /// </summary>
    public static IReadOnlyList<Vec2> InstanceShape(PatternDocument doc, MarkerInstance instance)
    {
        var (cut, map, _) = InstanceMap(doc, instance);
        return cut.Select(map.Apply).ToArray();
    }

    /// <summary>Cómo pasa la pieza del patrón a su sitio de partida en la marcada: hilo a lo largo y esquina en (0, 0). Con su corte y lo que ocupa.</summary>
    private static (IReadOnlyList<Vec2> Cut, Affine2 Map, Vec2 Size) InstanceMap(PatternDocument doc, MarkerInstance instance)
    {
        var sized = doc.ForSize(instance.SizeIndex);
        var piece = sized.FindPiece(instance.PieceId) ?? throw new ArgumentException("La pieza ya no existe.");
        var cut = sized.PieceCutLine(piece);
        var g = piece.GrainEnd - piece.GrainStart;
        var angle = g.Length > 1e-9 ? -Math.Atan2(g.Y, g.X) : 0;
        var turn = Math.Abs(angle) < 1e-12 ? Affine2.Identity : Affine2.Rotation(Vec2.Zero, angle);
        var turned = cut.Select(turn.Apply).ToArray();
        var min = new Vec2(turned.Min(p => p.X), turned.Min(p => p.Y));
        return (cut, turn.Then(Affine2.Translation(min * -1)), new Vec2(turned.Max(p => p.X), turned.Max(p => p.Y)) - min);
    }

    /// <summary>
    /// Del patrón (en su talla) a donde está colocada la pieza en la tela, con su giro y su volteo. Lleva lo que va dentro de la pieza (0.41):
    /// piquetes, taladros, hilo y líneas.
    /// </summary>
    public static Affine2 PlacedMap(PatternDocument doc, Placement p)
    {
        var (_, map, size) = InstanceMap(doc, p.Instance);
        if (p.Flipped) map = map.Then(new Affine2(1, 0, 0, -1, new Vec2(0, size.Y)));
        if (p.Rotated180) map = map.Then(new Affine2(-1, 0, 0, -1, size));
        return map.Then(Affine2.Translation(p.Offset));
    }

    /// <summary>Sentido del hilo de la pieza colocada (grados): 0 = a lo largo, 180 = al revés (girada).</summary>
    public static double GrainAngle(PatternDocument doc, Placement p) => p.Rotated180 ? 180 : 0;

    public static IReadOnlyList<Vec2> PlacedShape(PatternDocument doc, Placement p) => Place(InstanceShape(doc, p.Instance), p);

    private static Vec2[] Place(IReadOnlyList<Vec2> shape, Placement p)
    {
        var w = shape.Max(v => v.X);
        var h = shape.Max(v => v.Y);
        return shape.Select(v =>
        {
            if (p.Flipped) v = new Vec2(v.X, h - v.Y);
            if (p.Rotated180) v = new Vec2(w - v.X, h - v.Y);
            return v + p.Offset;
        }).ToArray();
    }

    /// <summary>
    /// Pieza a borde: distancia de la pieza colocada a cada borde de la marcada (orillo de abajo y de arriba,
    /// inicio y final de la marcada).
    /// </summary>
    public static (double Bottom, double Top, double Start, double End) EdgeDistances(PatternDocument doc, Marker m, int index)
    {
        var shape = PlacedShape(doc, m.Placements[index]);
        return (shape.Min(v => v.Y), m.FabricWidthMm - shape.Max(v => v.Y), shape.Min(v => v.X), Length(doc, m) - shape.Max(v => v.X));
    }

    /// <summary>Pieza a pieza en la marcada: la pieza colocada más cercana y a qué distancia (null si no hay otra).</summary>
    public static (int Index, double Distance)? NearestPiece(PatternDocument doc, Marker m, int index)
    {
        var shape = PlacedShape(doc, m.Placements[index]);
        (int Index, double Distance)? best = null;
        for (var i = 0; i < m.Placements.Count; i++)
        {
            var p = m.Placements[i];
            if (i == index || doc.FindPiece(p.Instance.PieceId) is null || p.Instance.SizeIndex >= doc.Sizes.Count) continue;
            var d = GebeCAD.Core.Construction.Measurements.Closest(shape, true, PlacedShape(doc, p), true).Distance;
            if (best is null || d < best.Value.Distance) best = (i, d);
        }
        return best;
    }

    /// <summary>¿La pieza sale ya volteada al cogerla de la bandeja? Sí, la segunda de cada par (si la tela se puede voltear).</summary>
    public static bool StartsFlipped(PatternDocument doc, Marker m, MarkerInstance instance) =>
        m.Options.FlipAllowed && doc.Model.CutOf(instance.PieceId) is { Pairs: true } && instance.Copy % 2 == 1;

    /// <summary>Largo de la marcada: hasta el final de la pieza más alejada.</summary>
    public static double Length(PatternDocument doc, Marker m)
    {
        var placed = ValidPlacements(doc, m);
        return placed.Count == 0 ? 0 : Math.Max(0, placed.Max(p => PlacedShape(doc, p).Max(v => v.X)));
    }

    /// <summary>Superficie de las piezas colocadas entre la superficie de tela usada, en %.</summary>
    public static double EfficiencyPercent(PatternDocument doc, Marker m)
    {
        var length = Length(doc, m);
        if (length <= 0) return 0;
        var area = ValidPlacements(doc, m).Sum(p => Math.Abs(Polygon.SignedArea(PlacedShape(doc, p))));
        return area / (length * m.FabricWidthMm) * 100;
    }

    /// <summary>Índices (en <see cref="Marker.Placements"/>) de las piezas con algún problema (ver <see cref="Issues"/>).</summary>
    public static IReadOnlyList<int> Problems(PatternDocument doc, Marker m) => Issues(doc, m).Keys.Order().ToArray();

    /// <summary>
    /// Problemas de cada pieza colocada, con el motivo: se sale de la tela o del resguardo del orillo, se solapa, está más
    /// cerca de otra que la separación, va girada 180° en una tela de un sentido, o volteada en una tela que no se voltea.
    /// </summary>
    public static IReadOnlyDictionary<int, string> Issues(PatternDocument doc, Marker m)
    {
        var o = m.Options;
        var shapes = new List<(int Index, Vec2[] Shape)>();
        for (var i = 0; i < m.Placements.Count; i++)
        {
            var p = m.Placements[i];
            if (doc.FindPiece(p.Instance.PieceId) is null || p.Instance.SizeIndex >= doc.Sizes.Count) continue;
            shapes.Add((i, Place(InstanceShape(doc, p.Instance), p)));
        }
        var issues = new Dictionary<int, string>();
        void Add(int i, string why) => issues.TryAdd(i, why);
        foreach (var (i, sh) in shapes)
        {
            if (!InsideFabric(sh, m.FabricWidthMm, 0)) Add(i, "se sale de la tela");
            else if (!InsideFabric(sh, m.FabricWidthMm, o.EffectiveSelvedgeMm)) Add(i, $"entra en el resguardo del orillo ({Cm(o.EffectiveSelvedgeMm)})");
            if (m.Placements[i].Rotated180 && !o.Rotate180Allowed) Add(i, "girada 180°: la tela va en un sentido y el hilo queda al revés");
            if (m.Placements[i].Flipped && !o.FlipAllowed) Add(i, "volteada: esta tela no se puede voltear");
        }
        for (var a = 0; a < shapes.Count; a++)
            for (var b = a + 1; b < shapes.Count; b++)
            {
                var (sa, sb) = (shapes[a].Shape, shapes[b].Shape);
                if (Overlaps(sa, sb))
                {
                    Add(shapes[a].Index, "se solapa con otra pieza");
                    Add(shapes[b].Index, "se solapa con otra pieza");
                }
                else if (o.GapMm > 0 && TooClose(sa, sb, o.GapMm))
                {
                    var why = $"demasiado cerca de otra pieza (separación {Cm(o.GapMm)})";
                    Add(shapes[a].Index, why);
                    Add(shapes[b].Index, why);
                }
            }
        return issues;
    }

    private static string Cm(double mm) => (mm / 10).ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " cm";

    /// <summary>¿Más cerca que <paramref name="gap"/>? (primero se descarta por la caja).</summary>
    private static bool TooClose(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b, double gap)
    {
        if (a.Max(v => v.X) + gap <= b.Min(v => v.X) || b.Max(v => v.X) + gap <= a.Min(v => v.X) ||
            a.Max(v => v.Y) + gap <= b.Min(v => v.Y) || b.Max(v => v.Y) + gap <= a.Min(v => v.Y))
            return false;
        return GebeCAD.Core.Construction.Measurements.Closest(a, true, b, true).Distance < gap - Tol;
    }

    /// <summary>Datos de la marcada: largo, aprovechamiento, prendas, consumo y, con la orden, capas y tela total; y avisos.</summary>
    public static MarkerStats Stats(PatternDocument doc, Marker m)
    {
        var length = Length(doc, m);
        var garments = m.SizeQuantities.Sum();
        var warnings = new List<string>();
        int? plies = null;
        double? total = null;
        if (doc.Order is { } order && order.TotalGarments(doc.Sizes) > 0)
        {
            var need = 0;
            for (var k = 0; k < doc.Sizes.Count; k++)
            {
                var wanted = order.QuantityOf(doc.Sizes.Names[k]);
                if (wanted == 0) continue;
                if (m.QuantityOf(k) == 0)
                {
                    warnings.Add($"La orden pide la talla {doc.Sizes.Names[k]} y la marcada no la lleva.");
                    continue;
                }
                need = Math.Max(need, (wanted + m.QuantityOf(k) - 1) / m.QuantityOf(k));
            }
            if (need > 0)
            {
                plies = need;
                total = length * need;
            }
            if (order.MinEfficiencyPct is { } min && length > 0 && EfficiencyPercent(doc, m) < min)
                warnings.Add($"El aprovechamiento no llega al mínimo de la orden ({min:0.#} %).");
        }
        var o = m.Options;
        if (plies is int pl && o.MaxPlies is int max && pl > max) warnings.Add($"Hacen falta {pl} capas y el máximo es {max}: parte el tendido.");
        if (o.MaxSpreadMm is double ml && length > ml) warnings.Add($"La marcada mide más que el largo máximo de tendido ({Cm(ml)}).");
        return new MarkerStats(length, EfficiencyPercent(doc, m), garments, garments > 0 ? length / garments : 0, plies, total, warnings);
    }

    /// <summary>
    /// Código sugerido: referencia del modelo, tejido de la orden, ancho (cm), tallas con su cantidad y fecha (aammdd).
    /// Ej.: «CH-12 Principal 150 38x3 40x5 261217».
    /// </summary>
    public static string SuggestCode(PatternDocument doc, Marker m, DateTime date)
    {
        var parts = new List<string>();
        if (doc.Model.Reference.Length > 0) parts.Add(doc.Model.Reference);
        if (doc.Order is { } order && order.Fabric.Length > 0) parts.Add(order.Fabric);
        parts.Add((m.FabricWidthMm / 10).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        for (var k = 0; k < doc.Sizes.Count; k++)
            if (m.QuantityOf(k) > 0) parts.Add($"{doc.Sizes.Names[k]}x{m.QuantityOf(k)}");
        parts.Add(date.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture));
        return string.Join(" ", parts);
    }

    /// <summary>
    /// Desplaza la pieza hacia la izquierda hasta que toca otra pieza o el inicio de la tela.
    /// Si en su posición actual ya choca con algo, la deja como está.
    /// </summary>
    public static Placement BumpLeft(PatternDocument doc, Marker m, Placement candidate)
    {
        var shape = Place(InstanceShape(doc, candidate.Instance), candidate with { Offset = Vec2.Zero });
        var others = ValidPlacements(doc, m).Where(p => p.Instance != candidate.Instance)
            .Select(p => PlacedShape(doc, p).ToArray()).ToList();
        var gap = m.Options.GapMm;
        bool Free(double x)
        {
            var moved = shape.Select(v => v + new Vec2(x, candidate.Offset.Y)).ToArray();
            return others.All(o => !Overlaps(moved, o) && (gap <= 0 || !TooClose(moved, o, gap)));
        }
        var x0 = candidate.Offset.X;
        if (x0 <= 0 || !Free(x0)) return candidate;

        const double step = 5;
        var free = x0;
        var blocked = double.NaN;
        for (var x = x0 - step; ; x -= step)
        {
            if (x <= 0)
            {
                if (Free(0)) return candidate with { Offset = new Vec2(0, candidate.Offset.Y) };
                blocked = 0;
                break;
            }
            if (!Free(x))
            {
                blocked = x;
                break;
            }
            free = x;
        }
        for (var i = 0; i < 40; i++)
        {
            var mid = (free + blocked) / 2;
            if (Free(mid)) free = mid;
            else blocked = mid;
        }
        return candidate with { Offset = new Vec2(free, candidate.Offset.Y) };
    }

    private static bool InsideFabric(Vec2[] s, double width, double selvedge) =>
        s.All(v => v.X >= -Tol && v.Y >= selvedge - Tol && v.Y <= width - selvedge + Tol);

    /// <summary>Dos contornos se solapan si se cruzan o uno tiene un vértice claramente dentro del otro. Tocarse no cuenta.</summary>
    public static bool Overlaps(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        if (a.Max(v => v.X) <= b.Min(v => v.X) || b.Max(v => v.X) <= a.Min(v => v.X) ||
            a.Max(v => v.Y) <= b.Min(v => v.Y) || b.Max(v => v.Y) <= a.Min(v => v.Y))
            return false;
        if (a.Any(v => DeepInside(b, v)) || b.Any(v => DeepInside(a, v))) return true;
        for (var i = 0; i < a.Count; i++)
        {
            var p1 = a[i];
            var p2 = a[(i + 1) % a.Count];
            for (var j = 0; j < b.Count; j++)
                if (ProperCross(p1, p2, b[j], b[(j + 1) % b.Count])) return true;
        }
        // Piezas alineadas (dos rectángulos iguales, uno corrido): sus lados van por encima de los de la otra y no hay esquinas dentro ni cruces limpios.
        return GoesInside(a, b) || GoesInside(b, a) || DeepInside(b, InnerPoint(a)) || DeepInside(a, InnerPoint(b));
    }

    /// <summary>¿Algún trozo del contorno de <paramref name="a"/>, entre los sitios donde toca a <paramref name="b"/>, va por dentro de ella?</summary>
    private static bool GoesInside(IReadOnlyList<Vec2> a, IReadOnlyList<Vec2> b)
    {
        var (minX, maxX, minY, maxY) = (b.Min(v => v.X), b.Max(v => v.X), b.Min(v => v.Y), b.Max(v => v.Y));
        var cuts = new List<double>();
        for (var i = 0; i < a.Count; i++)
        {
            var (p, d) = (a[i], a[(i + 1) % a.Count] - a[i]);
            var length = d.Length;
            if (length < Tol || Math.Max(p.X, p.X + d.X) <= minX || Math.Min(p.X, p.X + d.X) >= maxX || Math.Max(p.Y, p.Y + d.Y) <= minY || Math.Min(p.Y, p.Y + d.Y) >= maxY) continue;
            cuts.Clear();
            cuts.Add(0);
            cuts.Add(1);
            foreach (var v in b)
                if ((v - p).Dot(d) / (length * length) is > 0 and < 1 and var t && (p + d * t).DistanceTo(v) < Tol) cuts.Add(t);
            for (var j = 0; j < b.Count; j++)
            {
                var (q, s) = (b[j], b[(j + 1) % b.Count] - b[j]);
                var den = d.Cross(s);
                if (Math.Abs(den) < 1e-12 * Math.Max(1, length * s.Length)) continue;
                var (t, u) = ((q - p).Cross(s) / den, (q - p).Cross(d) / den);
                if (t is > 0 and < 1 && u is >= -1e-9 and <= 1 + 1e-9) cuts.Add(t);
            }
            cuts.Sort();
            for (var k = 1; k < cuts.Count; k++)
                if ((cuts[k] - cuts[k - 1]) * length > 4 * Tol && DeepInside(b, p + d * ((cuts[k] + cuts[k - 1]) / 2))) return true;
        }
        return false;
    }

    /// <summary>Un sitio de dentro de la pieza, lejos de su borde: el medio del tramo más ancho a varias alturas.</summary>
    private static Vec2 InnerPoint(IReadOnlyList<Vec2> poly)
    {
        var (low, high) = (poly.Min(v => v.Y), poly.Max(v => v.Y));
        var (best, width) = (poly[0], 0.0);
        foreach (var part in new[] { 0.5, 0.27, 0.73 })
        {
            var y = low + (high - low) * part;
            var xs = new List<double>();
            for (var i = 0; i < poly.Count; i++)
            {
                var (p, q) = (poly[i], poly[(i + 1) % poly.Count]);
                if ((p.Y > y) != (q.Y > y)) xs.Add(p.X + (q.X - p.X) * (y - p.Y) / (q.Y - p.Y));
            }
            xs.Sort();
            for (var i = 1; i < xs.Count; i += 2)
                if (xs[i] - xs[i - 1] > width) (best, width) = (new Vec2((xs[i] + xs[i - 1]) / 2, y), xs[i] - xs[i - 1]);
        }
        return best;
    }

    private static bool DeepInside(IReadOnlyList<Vec2> poly, Vec2 v)
    {
        if (!Polygon.Contains(poly, v)) return false;
        return Polyline.Closest([.. poly, poly[0]], v).Distance > Tol;
    }

    private static bool ProperCross(Vec2 p, Vec2 p2, Vec2 q, Vec2 q2)
    {
        var r = p2 - p;
        var s = q2 - q;
        var denom = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(denom) < 1e-12 * Math.Max(1, r.Length * s.Length)) return false;
        var qp = q - p;
        var t = (qp.X * s.Y - qp.Y * s.X) / denom;
        var u = (qp.X * r.Y - qp.Y * r.X) / denom;
        const double eps = 1e-6;
        return t > eps && t < 1 - eps && u > eps && u < 1 - eps;
    }
}
