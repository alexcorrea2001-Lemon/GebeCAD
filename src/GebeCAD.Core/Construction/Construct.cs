using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Cálculos de las herramientas de construcción. Cada método devuelve el comando listo para
/// ejecutar o lanza <see cref="ArgumentException"/> con un mensaje para el usuario.
/// </summary>
public static class Construct
{
    private static (LineKind, IReadOnlyList<VertexRef>) Line(LineKind kind, params VertexRef[] v) => (kind, v);

    /// <summary>Rectángulo de ancho × alto desde una esquina; si la esquina es un punto existente, se usa ese punto.</summary>
    public static AddGeometryCommand Rectangle(Vec2 corner, double widthMm, double heightMm, int? cornerPointId = null)
    {
        if (!double.IsFinite(widthMm) || !double.IsFinite(heightMm) || Math.Abs(widthMm) <= Vec2.Tolerance || Math.Abs(heightMm) <= Vec2.Tolerance)
            throw new ArgumentException("El ancho y el alto deben ser distintos de cero.");
        Vec2[] others = [corner + new Vec2(widthMm, 0), corner + new Vec2(widthMm, heightMm), corner + new Vec2(0, heightMm)];
        // Sin punto existente, los puntos nuevos son [esquina, +ancho, +ancho+alto, +alto] (en ese orden).
        var existing = cornerPointId is not null;
        Vec2[] pts = existing ? others : [corner, .. others];
        VertexRef V(int k) => existing ? (k == 0 ? VertexRef.Existing(cornerPointId!.Value) : VertexRef.New(k - 1)) : VertexRef.New(k);
        return new AddGeometryCommand(pts,
        [
            Line(LineKind.Straight, V(0), V(1)),
            Line(LineKind.Straight, V(1), V(2)),
            Line(LineKind.Straight, V(2), V(3)),
            Line(LineKind.Straight, V(3), V(0)),
        ], "Rectángulo");
    }

    /// <summary>Recta entre dos clics: cada extremo es un punto existente (si se hizo clic sobre él) o uno nuevo.</summary>
    public static AddGeometryCommand Line((int? ExistingId, Vec2 Position) start, (int? ExistingId, Vec2 Position) end)
    {
        if (start.Position.NearlyEquals(end.Position) || (start.ExistingId is not null && start.ExistingId == end.ExistingId))
            throw new ArgumentException("Los dos extremos de la línea no pueden estar en el mismo sitio.");
        return Curve([start, end]);
    }

    public static AddGeometryCommand PointOnLine(PatternDocument doc, LineEntity line, bool fromStart, double distanceMm)
    {
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        if (!double.IsFinite(distanceMm) || distanceMm <= Vec2.Tolerance || distanceMm >= length - Vec2.Tolerance)
            throw new ArgumentException($"La distancia debe ser mayor que 0 y menor que la longitud de la línea ({InputParser.FormatCm(length)} cm).");
        var along = fromStart ? distanceMm : length - distanceMm;
        return new AddGeometryCommand([Polyline.AtDistance(poly, along).Point], [], "Punto en línea");
    }

    public static AddGeometryCommand PointOnLinePercent(PatternDocument doc, LineEntity line, bool fromStart, double percent)
    {
        if (!double.IsFinite(percent) || percent <= 0 || percent >= 100)
            throw new ArgumentException("El porcentaje debe estar entre 0 y 100.");
        return PointOnLine(doc, line, fromStart, doc.LineLength(line) * percent / 100);
    }

    public static AddGeometryCommand Intersection(PatternDocument doc, LineEntity a, LineEntity b, Vec2 near)
    {
        if (a.Id == b.Id) throw new ArgumentException("Elige dos líneas distintas.");
        var hits = Polyline.Intersections(doc.LinePolyline(a), doc.LinePolyline(b));
        if (hits.Count == 0) throw new ArgumentException("Las líneas no se cruzan.");
        var hit = hits.MinBy(h => h.DistanceTo(near));
        if (doc.Points.Any(p => p.Position.NearlyEquals(hit, 1e-4)))
            throw new ArgumentException("Ya hay un punto en ese cruce.");
        return new AddGeometryCommand([hit], [], "Intersección");
    }

    /// <summary>Paralela a una distancia, del lado donde está <paramref name="sideHint"/>. Conserva el tipo (recta o curva).</summary>
    public static AddGeometryCommand Parallel(PatternDocument doc, LineEntity line, double distanceMm, Vec2 sideHint)
    {
        if (!double.IsFinite(distanceMm) || distanceMm <= Vec2.Tolerance)
            throw new ArgumentException("La distancia debe ser mayor que 0.");
        var poly = doc.LinePolyline(line);
        var sign = SideSign(poly, sideHint);
        var moved = LineGeometry.OffsetVertices(doc.LineVertices(line), line.Corners, sign * distanceMm);
        return AddGeometryCommand.WithCorners(moved,
            [(line.Kind, moved.Select((_, i) => VertexRef.New(i)).ToArray(), line.Corners.ToArray())], "Paralela");
    }

    /// <summary>Varias paralelas de una vez: a d, 2d, 3d… del lado de <paramref name="sideHint"/> (un solo deshacer).</summary>
    public static AddGeometryCommand Parallels(PatternDocument doc, LineEntity line, double distanceMm, Vec2 sideHint, int count)
    {
        if (count < 1) throw new ArgumentException("El número de copias debe ser 1 o más.");
        if (count == 1) return Parallel(doc, line, distanceMm, sideHint);
        if (!double.IsFinite(distanceMm) || distanceMm <= Vec2.Tolerance)
            throw new ArgumentException("La distancia debe ser mayor que 0.");
        var sign = SideSign(doc.LinePolyline(line), sideHint);
        var vertices = doc.LineVertices(line);
        var points = new List<Vec2>();
        var lines = new List<(LineKind Kind, IReadOnlyList<VertexRef> Vertices, IReadOnlyCollection<int> Corners)>();
        for (var k = 1; k <= count; k++)
        {
            var moved = LineGeometry.OffsetVertices(vertices, line.Corners, sign * distanceMm * k);
            var first = points.Count;
            points.AddRange(moved);
            lines.Add((line.Kind, moved.Select((_, i) => VertexRef.New(first + i)).ToArray(), line.Corners.ToArray()));
        }
        return AddGeometryCommand.WithCorners(points, lines, $"{count} paralelas");
    }

    /// <summary>
    /// Varios puntos en una línea: sin distancia, la reparten en partes iguales (3 puntos = 4 partes);
    /// con distancia, van a d, 2d, 3d… desde el extremo elegido.
    /// </summary>
    public static AddGeometryCommand PointsOnLine(PatternDocument doc, LineEntity line, bool fromStart, double? distanceMm, int count)
    {
        if (count < 1) throw new ArgumentException("El número de puntos debe ser 1 o más.");
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        var step = distanceMm ?? length / (count + 1);
        if (!double.IsFinite(step) || step <= Vec2.Tolerance || step * count >= length - Vec2.Tolerance)
            throw new ArgumentException($"{count} puntos cada {InputParser.FormatCm(step)} cm no caben en la línea ({InputParser.FormatCm(length)} cm).");
        var points = Enumerable.Range(1, count)
            .Select(k => Polyline.AtDistance(poly, fromStart ? step * k : length - step * k).Point).ToArray();
        return new AddGeometryCommand(points, [], count == 1 ? "Punto en línea" : $"{count} puntos en línea");
    }

    /// <summary>Final de una línea que sale de <paramref name="start"/> con ese ángulo (grados desde la horizontal, antihorario) y longitud.</summary>
    public static Vec2 EndAtAngle(Vec2 start, double angleDeg, double lengthMm)
    {
        var r = angleDeg * Math.PI / 180;
        return start + new Vec2(Math.Cos(r), Math.Sin(r)) * lengthMm;
    }

    /// <summary>
    /// Perpendicular a la línea en el punto de ella más cercano a <paramref name="at"/> (o en un
    /// punto existente), de la longitud dada, hacia el lado de <paramref name="sideHint"/>.
    /// </summary>
    public static AddGeometryCommand Perpendicular(PatternDocument doc, LineEntity line, Vec2 at, int? existingPointId, double lengthMm, Vec2 sideHint)
    {
        if (!double.IsFinite(lengthMm) || lengthMm <= Vec2.Tolerance)
            throw new ArgumentException("La longitud debe ser mayor que 0.");
        var poly = doc.LinePolyline(line);
        var basePos = existingPointId is int id ? doc.PointOf(id).Position : Polyline.Closest(poly, at).Point;
        var (_, tangent) = Polyline.AtDistance(poly, Polyline.Closest(poly, basePos).Along);
        var end = basePos + LeftNormal(tangent) * (SideSign(poly, sideHint) * lengthMm);
        return existingPointId is int existing
            ? new AddGeometryCommand([end], [Line(LineKind.Straight, VertexRef.Existing(existing), VertexRef.New(0))], "Perpendicular")
            : new AddGeometryCommand([basePos, end], [Line(LineKind.Straight, VertexRef.New(0), VertexRef.New(1))], "Perpendicular");
    }

    /// <summary>Curva por los puntos pulsados (existentes o nuevos). Con solo dos, crea una recta.</summary>
    public static AddGeometryCommand Curve(IReadOnlyList<(int? ExistingId, Vec2 Position)> clicks)
    {
        if (clicks.Count < 2) throw new ArgumentException("Una línea necesita al menos dos puntos.");
        var newPoints = new List<Vec2>();
        var refs = clicks.Select(c =>
        {
            if (c.ExistingId is int id) return VertexRef.Existing(id);
            newPoints.Add(c.Position);
            return VertexRef.New(newPoints.Count - 1);
        }).ToArray();
        var kind = refs.Length == 2 ? LineKind.Straight : LineKind.Curve;
        return new AddGeometryCommand(newPoints, [Line(kind, refs)], kind == LineKind.Curve ? "Curva" : "Línea");
    }

    public static (double Distance, double Dx, double Dy) Measure(Vec2 a, Vec2 b) =>
        (a.DistanceTo(b), b.X - a.X, b.Y - a.Y);

    internal static double SideSign(IReadOnlyList<Vec2> poly, Vec2 hint)
    {
        var (along, point, _) = Polyline.Closest(poly, hint);
        var (_, tangent) = Polyline.AtDistance(poly, along);
        var rel = hint - point;
        return tangent.X * rel.Y - tangent.Y * rel.X >= 0 ? 1 : -1;
    }

    private static Vec2 LeftNormal(Vec2 unitTangent) => new(-unitTangent.Y, unitTangent.X);
}
