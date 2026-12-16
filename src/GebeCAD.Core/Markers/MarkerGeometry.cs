using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Markers;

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

    /// <summary>Línea de corte de la pieza en su talla, con la esquina inferior izquierda en (0, 0).</summary>
    public static IReadOnlyList<Vec2> InstanceShape(PatternDocument doc, MarkerInstance instance)
    {
        var sized = doc.ForSize(instance.SizeIndex);
        var cut = sized.PieceCutLine(sized.FindPiece(instance.PieceId) ?? throw new ArgumentException("La pieza ya no existe."));
        var min = new Vec2(cut.Min(p => p.X), cut.Min(p => p.Y));
        return cut.Select(p => p - min).ToArray();
    }

    public static IReadOnlyList<Vec2> PlacedShape(PatternDocument doc, Placement p) => Place(InstanceShape(doc, p.Instance), p);

    private static Vec2[] Place(IReadOnlyList<Vec2> shape, Placement p)
    {
        var w = shape.Max(v => v.X);
        var h = shape.Max(v => v.Y);
        return shape.Select(v =>
        {
            if (p.Flipped) v = new Vec2(w - v.X, v.Y);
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

    /// <summary>Índices (en <see cref="Marker.Placements"/>) de las piezas que se solapan o se salen de la tela.</summary>
    public static IReadOnlyList<int> Problems(PatternDocument doc, Marker m)
    {
        var shapes = new List<(int Index, Vec2[] Shape)>();
        for (var i = 0; i < m.Placements.Count; i++)
        {
            var p = m.Placements[i];
            if (doc.FindPiece(p.Instance.PieceId) is null || p.Instance.SizeIndex >= doc.Sizes.Count) continue;
            shapes.Add((i, Place(InstanceShape(doc, p.Instance), p)));
        }
        var bad = new HashSet<int>();
        foreach (var (i, s) in shapes)
            if (!InsideFabric(s, m.FabricWidthMm)) bad.Add(i);
        for (var a = 0; a < shapes.Count; a++)
            for (var b = a + 1; b < shapes.Count; b++)
                if (Overlaps(shapes[a].Shape, shapes[b].Shape))
                {
                    bad.Add(shapes[a].Index);
                    bad.Add(shapes[b].Index);
                }
        return bad.Order().ToArray();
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
        bool Free(double x)
        {
            var moved = shape.Select(v => v + new Vec2(x, candidate.Offset.Y)).ToArray();
            return others.All(o => !Overlaps(moved, o));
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

    private static bool InsideFabric(Vec2[] s, double width) =>
        s.All(v => v.X >= -Tol && v.Y >= -Tol && v.Y <= width + Tol);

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
        return false;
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
