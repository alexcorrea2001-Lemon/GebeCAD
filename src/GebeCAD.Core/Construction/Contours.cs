using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Busca el contorno cerrado más pequeño que rodea un clic, recorriendo las caras del dibujo
/// (como si las líneas fueran un mapa). Permite crear una pieza con un solo clic dentro.
/// </summary>
public static class Contours
{
    private readonly record struct HalfEdge(int LineId, int From, int To, double Angle);

    /// <summary>Líneas del contorno que rodea el punto, o null si no hay ninguno cerrado.</summary>
    public static IReadOnlyList<int>? FindAt(PatternDocument doc, Vec2 click, IReadOnlySet<int>? only = null)
    {
        var halves = new List<HalfEdge>();
        foreach (var line in doc.Lines)
        {
            if (only is not null && !only.Contains(line.Id)) continue;
            var poly = doc.LinePolyline(line);
            if (poly.Count < 2 || line.StartPointId == line.EndPointId) continue;
            halves.Add(new HalfEdge(line.Id, line.StartPointId, line.EndPointId, Angle(poly[0], poly[1])));
            halves.Add(new HalfEdge(line.Id, line.EndPointId, line.StartPointId, Angle(poly[^1], poly[^2])));
        }
        var outgoing = halves.GroupBy(h => h.From).ToDictionary(g => g.Key, g => g.OrderBy(h => h.Angle).ToList());

        var visited = new HashSet<(int LineId, int From)>();
        (IReadOnlyList<int> Lines, double Area)? best = null;
        foreach (var start in halves)
        {
            if (!visited.Add((start.LineId, start.From))) continue;
            var face = new List<HalfEdge> { start };
            var current = start;
            var ok = true;
            while (true)
            {
                var next = Next(outgoing, current);
                if (next == start) break;
                if (!visited.Add((next.LineId, next.From)) || face.Count > halves.Count)
                {
                    ok = false;
                    break;
                }
                face.Add(next);
                current = next;
            }
            if (!ok) continue;

            // Las líneas recorridas en los dos sentidos son salientes sueltos: no forman parte del borde.
            var lineIds = face.Select(h => h.LineId).ToList();
            var boundary = face.Where(h => lineIds.Count(id => id == h.LineId) == 1).ToList();
            if (boundary.Count == 0) continue;
            var polygon = new List<Vec2>();
            foreach (var h in boundary)
            {
                var poly = doc.LinePolyline(doc.FindLine(h.LineId)!);
                var pts = h.From == doc.FindLine(h.LineId)!.StartPointId ? poly : poly.Reverse().ToList();
                polygon.AddRange(polygon.Count == 0 ? pts : pts.Skip(1));
            }
            var area = Polygon.SignedArea(polygon);
            if (area <= 1e-6 || !Polygon.Contains(polygon, click)) continue;
            if (best is null || area < best.Value.Area) best = (boundary.Select(h => h.LineId).ToArray(), area);
        }
        return best?.Lines;
    }

    /// <summary>Siguiente medio borde de la cara: en el punto de llegada, el primero girando en sentido horario desde el de vuelta.</summary>
    private static HalfEdge Next(Dictionary<int, List<HalfEdge>> outgoing, HalfEdge e)
    {
        var around = outgoing[e.To];
        var back = around.FindIndex(h => h.LineId == e.LineId && h.To == e.From);
        return around[(back - 1 + around.Count) % around.Count];
    }

    private static double Angle(Vec2 from, Vec2 to) => Math.Atan2(to.Y - from.Y, to.X - from.X);
}
