using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.View;

/// <summary>
/// Sitio del nombre de la pieza en pantalla (0.26): en el centro, salvo que pise la línea de hilo; entonces se aparta
/// del hilo hacia el lado contrario a su rótulo «HILO», lo justo para dejar <see cref="Clearance"/> píxeles libres.
/// </summary>
public static class PieceLabel
{
    /// <summary>Hueco mínimo (px) entre el nombre y la línea de hilo (las puntas de flecha miden 4,5 px a cada lado).</summary>
    public const double Clearance = 10;

    /// <summary>El sitio de la pieza más lejos de su borde y de sus huecos (0.54).</summary>
    public static Vec2 Roomiest(IReadOnlyList<Vec2> sew, IReadOnlyList<IReadOnlyList<Vec2>> holes)
    {
        const int cells = 16;
        IReadOnlyList<Vec2>[] rings = [.. holes.Prepend(sew).Select(r => (IReadOnlyList<Vec2>)[.. r, r[0]])];
        var (min, max) = (new Vec2(sew.Min(p => p.X), sew.Min(p => p.Y)), new Vec2(sew.Max(p => p.X), sew.Max(p => p.Y)));
        var (best, room) = (Polygon.Centroid(sew), -1.0);
        for (var i = 1; i < cells; i++)
            for (var j = 1; j < cells; j++)
            {
                var at = min + new Vec2((max.X - min.X) * i / cells, (max.Y - min.Y) * j / cells);
                if (!Polygon.Contains(sew, at) || holes.Any(h => Polygon.Contains(h, at))) continue;
                // A igualdad, más arriba: el nombre se busca primero ahí.
                var free = rings.Min(r => Polyline.Closest(r, at).Distance) + (at.Y - min.Y) * 1e-6;
                if (free > room) (best, room) = (at, free);
            }
        return best;
    }

    /// <summary>Lado del hilo donde va su rótulo «HILO» (vector unitario en pantalla).</summary>
    public static Vec2 GrainTextSide(Vec2 a, Vec2 b)
    {
        var d = b - a;
        if (d.Length < 1e-9) return new Vec2(1, 0);
        var u = d * (1 / d.Length);
        var n = new Vec2(-u.Y, u.X);
        return n.X >= 0 ? n : n * -1;
    }

    /// <summary>Esquina superior izquierda del nombre (de <paramref name="width"/> × <paramref name="height"/> px).</summary>
    public static Vec2 Place(Vec2 center, Vec2 grainStart, Vec2 grainEnd, double width, double height)
    {
        var at = center - new Vec2(width / 2, height / 2);
        if (grainStart.DistanceTo(grainEnd) < 1) return at;
        var away = GrainTextSide(grainStart, grainEnd) * -1;
        for (var t = 0.0; t <= 2000; t += 1)
        {
            var moved = at + away * t;
            if (Distance(grainStart, grainEnd, moved, width, height) >= Clearance) return moved;
        }
        return at;
    }

    /// <summary>El sitio más cercano, hacia arriba o hacia abajo, donde el nombre no pisa ninguna de esas líneas (0.48: el codo de una manga). Si no lo hay cerca, el mismo.</summary>
    public static Vec2 Avoid(Vec2 at, double width, double height, IReadOnlyList<IReadOnlyList<Vec2>> lines)
    {
        bool Free(Vec2 p) => lines.All(l => l.Zip(l.Skip(1)).All(s => Distance(s.First, s.Second, p, width, height) >= 3));
        for (var t = 0.0; t <= height * 2 + 12; t += 2)
            foreach (var y in new[] { -t, t })
                if (Free(at + new Vec2(0, y))) return at + new Vec2(0, y);
        return at;
    }

    /// <summary>Distancia más corta entre el tramo a-b y el rectángulo (0 si se tocan).</summary>
    internal static double Distance(Vec2 a, Vec2 b, Vec2 topLeft, double w, double h)
    {
        var (min, max) = (topLeft, topLeft + new Vec2(w, h));
        bool Inside(Vec2 p) => p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y;
        if (Inside(a) || Inside(b)) return 0;
        var corners = new[] { min, new Vec2(max.X, min.Y), max, new Vec2(min.X, max.Y) };
        for (var i = 0; i < 4; i++)
            if (Cross(a, b, corners[i], corners[(i + 1) % 4])) return 0;
        static double ToRect(Vec2 p, Vec2 mn, Vec2 mx)
        {
            var dx = Math.Max(Math.Max(mn.X - p.X, 0), p.X - mx.X);
            var dy = Math.Max(Math.Max(mn.Y - p.Y, 0), p.Y - mx.Y);
            return Math.Sqrt(dx * dx + dy * dy);
        }
        return Math.Min(Math.Min(ToRect(a, min, max), ToRect(b, min, max)), corners.Min(c => Polyline.Closest([a, b], c).Distance));
    }

    private static bool Cross(Vec2 p1, Vec2 p2, Vec2 q1, Vec2 q2)
    {
        static double O(Vec2 a, Vec2 b, Vec2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var (d1, d2, d3, d4) = (O(q1, q2, p1), O(q1, q2, p2), O(p1, p2, q1), O(p1, p2, q2));
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }
}
