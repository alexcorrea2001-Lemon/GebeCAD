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

    /// <summary>
    /// Línea con desplazamiento X/Y: del inicio (un punto o un sitio sobre una línea, que se parte ahí) al final.
    /// </summary>
    public static ICommand OffsetLine((int? ExistingId, Vec2 Position, int? OnLineId) start, Vec2 end)
    {
        if (!end.IsFinite || start.Position.DistanceTo(end) <= 1e-6)
            throw new ArgumentException("Escribe un desplazamiento X o Y distinto de 0, o mueve el ratón.");
        return LineTouching(start, (null, end, null));
    }

    /// <summary>Punto del centro de la curva de 2 puntos: el centro de la cuerda más la flecha (positiva = a la izquierda de inicio → fin).</summary>
    public static Vec2 BulgePoint(Vec2 start, Vec2 end, double bulgeMm)
    {
        var chord = end - start;
        var left = new Vec2(-chord.Y, chord.X) * (1 / chord.Length);
        return (start + end) * 0.5 + left * bulgeMm;
    }

    /// <summary>Flecha que marca el ratón: su distancia a la recta de inicio a fin (positiva a la izquierda).</summary>
    public static double BulgeOf(Vec2 start, Vec2 end, Vec2 mouse)
    {
        var chord = end - start;
        var rel = mouse - start;
        return (chord.X * rel.Y - chord.Y * rel.X) / chord.Length;
    }

    /// <summary>
    /// Curva de 2 puntos: de inicio a fin, abombada <paramref name="bulgeMm"/> en el centro (la flecha). Con flecha 0
    /// sale una recta.
    /// </summary>
    public static AddGeometryCommand Curve2Points((int? ExistingId, Vec2 Position) start, (int? ExistingId, Vec2 Position) end, double bulgeMm)
    {
        if (!start.Position.IsFinite || !end.Position.IsFinite || start.Position.DistanceTo(end.Position) <= 1e-6)
            throw new ArgumentException("La curva necesita dos sitios distintos.");
        if (!double.IsFinite(bulgeMm)) throw new ArgumentException("Escribe una flecha válida (cm).");
        if (Math.Abs(bulgeMm) <= 1e-6) return Line(start, end);
        return Curve([start, (null, BulgePoint(start.Position, end.Position, bulgeMm)), end]);
    }

    /// <summary>
    /// Curva de 2 puntos libre (0.53): de inicio a fin pasando por ese sitio, esté donde esté. Sobre la recta que los une, sale una recta.
    /// </summary>
    public static AddGeometryCommand CurveThrough((int? ExistingId, Vec2 Position) start, (int? ExistingId, Vec2 Position) end, Vec2 through)
    {
        var (a, b) = (start.Position, end.Position);
        if (!a.IsFinite || !b.IsFinite || a.DistanceTo(b) <= 1e-6) throw new ArgumentException("La curva necesita dos sitios distintos.");
        if (!through.IsFinite || through.DistanceTo(a) <= 0.1 || through.DistanceTo(b) <= 0.1) throw new ArgumentException("La curva tiene que pasar separada de sus puntas.");
        return Polyline.Closest([a, b], through).Distance <= 1e-6 ? Line(start, end) : Curve([start, (null, through), end]);
    }

    /// <summary>Grados como mucho entre dos puntos de un arco: así la curva suave queda redonda (error &lt; 0,04 % del radio).</summary>
    public const double ArcStepDeg = 15;

    /// <summary>
    /// Arco por tres puntos: empieza en <paramref name="start"/>, pasa por <paramref name="through"/> y acaba en
    /// <paramref name="end"/>. Inicio y fin pueden ser puntos que ya existen.
    /// </summary>
    public static AddGeometryCommand ArcThrough((int? ExistingId, Vec2 Position) start, (int? ExistingId, Vec2 Position) through, (int? ExistingId, Vec2 Position) end)
    {
        var (a, b, c) = (start.Position, through.Position, end.Position);
        if (!a.IsFinite || !b.IsFinite || !c.IsFinite || a.DistanceTo(c) <= 1e-6 || a.DistanceTo(b) <= 1e-6 || b.DistanceTo(c) <= 1e-6)
            throw new ArgumentException("El arco necesita tres sitios distintos.");
        var d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        var scale = Math.Max(a.DistanceTo(b), b.DistanceTo(c));
        if (Math.Abs(d) < 1e-9 * scale * scale) throw new ArgumentException("Los tres puntos están en línea: no hay arco. Mueve el punto de paso.");
        double Sq(Vec2 p) => p.X * p.X + p.Y * p.Y;
        var center = new Vec2(
            (Sq(a) * (b.Y - c.Y) + Sq(b) * (c.Y - a.Y) + Sq(c) * (a.Y - b.Y)) / d,
            (Sq(a) * (c.X - b.X) + Sq(b) * (a.X - c.X) + Sq(c) * (b.X - a.X)) / d);
        var r = center.DistanceTo(a);
        if (r > Vec2.MaxAbsCoordinate) throw new ArgumentException("Los tres puntos están casi en línea: el arco sería enorme.");
        double Ang(Vec2 p) => Math.Atan2(p.Y - center.Y, p.X - center.X);
        double Ccw(double from, double to) => ((to - from) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
        var (a0, sweepToB, sweepToC) = (Ang(a), Ccw(Ang(a), Ang(b)), Ccw(Ang(a), Ang(c)));
        // Antihorario si el punto de paso cae antes que el fin al girar así; si no, horario.
        var sweep = sweepToB <= sweepToC ? sweepToC : sweepToC - 2 * Math.PI;
        return ArcCommand(center, r, a0, sweep, start, end);
    }

    /// <summary>Arco por centro y radio, de <paramref name="startDeg"/> a <paramref name="endDeg"/> en sentido antihorario (grados desde la horizontal).</summary>
    public static AddGeometryCommand ArcCenter(Vec2 center, double radiusMm, double startDeg, double endDeg)
    {
        CheckRadius(center, radiusMm);
        if (!double.IsFinite(startDeg) || !double.IsFinite(endDeg)) throw new ArgumentException("Escribe ángulos válidos (°).");
        var sweep = ((endDeg - startDeg) % 360 + 360) % 360;
        if (sweep < 1e-6) return Circle(center, radiusMm);
        var a0 = startDeg * Math.PI / 180;
        var r = radiusMm;
        return ArcCommand(center, r, a0, sweep * Math.PI / 180, (null, center + new Vec2(Math.Cos(a0), Math.Sin(a0)) * r), (null, center + Dir(endDeg) * r));
    }

    /// <summary>
    /// Arco por centro y radio que empieza en <paramref name="startDeg"/> y gira <paramref name="sweepDeg"/> grados
    /// (positivo = antihorario, negativo = horario). Una vuelta entera es la circunferencia.
    /// </summary>
    public static AddGeometryCommand ArcSweepFrom(Vec2 center, double radiusMm, double startDeg, double sweepDeg)
    {
        CheckRadius(center, radiusMm);
        if (!double.IsFinite(startDeg) || !double.IsFinite(sweepDeg)) throw new ArgumentException("Escribe ángulos válidos (°).");
        if (Math.Abs(sweepDeg) < 0.5) throw new ArgumentException("El arco no tiene largo: mueve el ratón alrededor del centro.");
        if (Math.Abs(sweepDeg) >= 360 - 1e-6) return Circle(center, radiusMm);
        var a0 = startDeg * Math.PI / 180;
        return ArcCommand(center, radiusMm, a0, sweepDeg * Math.PI / 180,
            (null, center + Dir(startDeg) * radiusMm), (null, center + Dir(startDeg + sweepDeg) * radiusMm));
    }

    /// <summary>
    /// Arco por inicio, centro y fin (0.27): empieza en <paramref name="start"/> (si es un punto que ya existe, lo usa),
    /// el radio es la distancia al centro y gira <paramref name="sweepDeg"/> grados (positivo = antihorario).
    /// </summary>
    public static AddGeometryCommand ArcStartCenter((int? ExistingId, Vec2 Position) start, Vec2 center, double sweepDeg)
    {
        var r = center.DistanceTo(start.Position);
        if (r < 0.5) throw new ArgumentException("El centro no puede estar en el inicio del arco.");
        CheckRadius(center, r);
        if (!double.IsFinite(sweepDeg)) throw new ArgumentException("Escribe un giro válido (°).");
        if (Math.Abs(sweepDeg) < 0.5) throw new ArgumentException("El arco no tiene largo: mueve el ratón alrededor del centro.");
        if (Math.Abs(sweepDeg) >= 360 - 1e-6) throw new ArgumentException("Para una vuelta entera usa «Circunferencia completa».");
        var a0 = Math.Atan2(start.Position.Y - center.Y, start.Position.X - center.X);
        var endDeg = a0 * 180 / Math.PI + sweepDeg;
        return ArcCommand(center, r, a0, sweepDeg * Math.PI / 180, start, (null, center + Dir(endDeg) * r));
    }

    /// <summary>Circunferencia completa: dos medias vueltas que comparten sus extremos (empieza a 0°).</summary>
    public static AddGeometryCommand Circle(Vec2 center, double radiusMm)
    {
        CheckRadius(center, radiusMm);
        var half = ArcPoints(center, radiusMm, 0, Math.PI);
        var other = ArcPoints(center, radiusMm, Math.PI, Math.PI);
        // Puntos nuevos: la primera mitad entera y el interior de la segunda; la segunda acaba en el primero.
        var points = half.Concat(other.Skip(1).SkipLast(1)).ToList();
        var first = Enumerable.Range(0, half.Count).Select(VertexRef.New).ToArray();
        var second = new[] { VertexRef.New(half.Count - 1) }
            .Concat(Enumerable.Range(half.Count, other.Count - 2).Select(VertexRef.New))
            .Append(VertexRef.New(0)).ToArray();
        return new AddGeometryCommand(points, [Line(LineKind.Curve, first), Line(LineKind.Curve, second)], "Circunferencia");
    }

    private static Vec2 Dir(double deg) => new(Math.Cos(deg * Math.PI / 180), Math.Sin(deg * Math.PI / 180));

    internal static void CheckRadius(Vec2 center, double radiusMm)
    {
        if (!center.IsFinite) throw new ArgumentException("Haz clic en el centro.");
        if (!double.IsFinite(radiusMm) || radiusMm <= 0.5) throw new ArgumentException("Escribe un radio mayor que 0 (cm).");
        if (radiusMm > Vec2.MaxAbsCoordinate / 2) throw new ArgumentException("El radio es demasiado grande.");
    }

    /// <summary>Puntos del arco (incluidos los extremos), uno cada <see cref="ArcStepDeg"/> como mucho.</summary>
    internal static List<Vec2> ArcPoints(Vec2 center, double r, double a0, double sweep)
    {
        var n = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) * 180 / Math.PI / ArcStepDeg));
        return Enumerable.Range(0, n + 1).Select(i =>
        {
            var t = a0 + sweep * i / n;
            return center + new Vec2(Math.Cos(t), Math.Sin(t)) * r;
        }).ToList();
    }

    private static AddGeometryCommand ArcCommand(Vec2 center, double r, double a0, double sweep,
        (int? ExistingId, Vec2 Position) start, (int? ExistingId, Vec2 Position) end)
    {
        var pts = ArcPoints(center, r, a0, sweep);
        pts[0] = start.Position;
        pts[^1] = end.Position;
        var clicks = pts.Select((p, i) => i == 0 ? start : i == pts.Count - 1 ? end : ((int?)null, p)).ToArray();
        var cmd = Curve(clicks);
        return cmd;
    }

    /// <summary>Distancia (mm) y ángulo desde la horizontal (grados, de −180 a 180) del inicio al final.</summary>
    public static (double DistanceMm, double AngleDeg) OffsetMeasure(Vec2 start, Vec2 end)
    {
        var d = end - start;
        return (d.Length, Math.Atan2(d.Y, d.X) * 180 / Math.PI);
    }

    /// <summary>
    /// Recta entre dos clics en la que cada extremo puede caer sobre una línea existente (<c>OnLineId</c>):
    /// esa línea se parte ahí y la recta empieza o acaba en el punto del corte. Todo se deshace de una vez.
    /// </summary>
    public static ICommand LineTouching(
        (int? ExistingId, Vec2 Position, int? OnLineId) start,
        (int? ExistingId, Vec2 Position, int? OnLineId) end)
    {
        if ((start.ExistingId is null && start.OnLineId is not null || end.ExistingId is null && end.OnLineId is not null) && start.Position.NearlyEquals(end.Position))
            throw new ArgumentException("Los dos extremos de la línea no pueden estar en el mismo sitio.");
        return TouchingEnds(start, end, Line);
    }

    /// <summary>
    /// Lo mismo para cualquier dibujo con inicio y fin (0.28, línea por tramos): parte las líneas que tocan los extremos
    /// y llama a <paramref name="make"/> con los puntos del corte.
    /// </summary>
    internal static ICommand TouchingEnds(
        (int? ExistingId, Vec2 Position, int? OnLineId) start,
        (int? ExistingId, Vec2 Position, int? OnLineId) end,
        Func<(int? Id, Vec2 Position), (int? Id, Vec2 Position), AddGeometryCommand> make)
    {
        var startOnLine = start.ExistingId is null ? start.OnLineId : null;
        var endOnLine = end.ExistingId is null ? end.OnLineId : null;
        if (startOnLine is null && endOnLine is null)
            return make((start.ExistingId, start.Position), (end.ExistingId, end.Position));

        // Cortes hechos: línea original y comando que la partió (sus partes nuevas están en el lote).
        var splits = new List<(int LineId, ICommand Split)>();
        IEnumerable<int> Parts(int lineId) =>
            [lineId, .. splits.Where(s => s.LineId == lineId)
                .SelectMany(s => s.Split is ApplyEditCommand { Batch: { } b } ? b.AddedLines.Select(l => l.Id) : Enumerable.Empty<int>())];
        int? Resolve(PatternDocument d, int? existing, int? onLine, Vec2 p) =>
            existing ?? (onLine is int l ? PointAt(d, Parts(l), p) : null);

        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var (onLine, p) in new[] { (startOnLine, start.Position), (endOnLine, end.Position) })
        {
            if (onLine is not int lineId) continue;
            steps.Add(d =>
            {
                var split = SplitUnder(d, Parts(lineId), p);
                splits.Add((lineId, split));
                return split;
            });
        }
        steps.Add(d =>
        {
            var a = Resolve(d, start.ExistingId, startOnLine, start.Position);
            var b = Resolve(d, end.ExistingId, endOnLine, end.Position);
            return make((a, a is int ai ? d.PointOf(ai).Position : start.Position), (b, b is int bi ? d.PointOf(bi).Position : end.Position));
        });
        return new SequenceCommand("Línea", [.. steps]);
    }

    /// <summary>Parte por <paramref name="p"/> la línea más cercana de las candidatas (nada si cae en un extremo).</summary>
    private static ICommand SplitUnder(PatternDocument d, IEnumerable<int> candidates, Vec2 p)
    {
        var lineId = candidates.Where(id => d.FindLine(id) is not null)
            .MinBy(id => Polyline.Closest(d.LinePolyline(d.LineOf(id)), p).Distance);
        var poly = d.LinePolyline(d.LineOf(lineId));
        var along = Polyline.Closest(poly, p).Along;
        if (along <= LineEdits.SameSpotMm || along >= Polyline.Length(poly) - LineEdits.SameSpotMm)
            return new ApplyEditCommand("", _ => new EditBatch());
        return LineEdits.Split(d, lineId, true, along);
    }

    /// <summary>Punto de las líneas indicadas más cercano a <paramref name="p"/> (el del corte).</summary>
    private static int PointAt(PatternDocument d, IEnumerable<int> lineIds, Vec2 p) =>
        lineIds.Distinct().Where(id => d.FindLine(id) is not null)
            .SelectMany(id => d.LineOf(id).PointIds).Distinct()
            .MinBy(id => d.PointOf(id).Position.DistanceTo(p));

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
        return new AddGeometryCommand([hit], [], "Intersección") { Grades = [IntersectionGrade(doc, a.Id, b.Id, hit)] };
    }

    /// <summary>
    /// Regla del punto de cruce: en cada talla, el cruce de las dos líneas escaladas (el más cercano al de la talla
    /// de al lado). Null si ninguna escala o si en alguna talla ya no se cruzan.
    /// </summary>
    private static IReadOnlyList<Vec2>? IntersectionGrade(PatternDocument doc, int a, int b, Vec2 hit)
    {
        var sizes = doc.Sizes;
        if (sizes.StepCount == 0) return null;
        bool Graded(int id) => doc.LineOf(id).PointIds.Any(p => doc.PointOf(p).Grade is not null);
        if (!Graded(a) && !Graded(b)) return null;
        var at = new Vec2[sizes.Count];
        at[sizes.BaseIndex] = hit;
        Vec2? Cross(int k, Vec2 near)
        {
            var sized = doc.ForSize(k);
            var hits = Polyline.Intersections(sized.LinePolyline(sized.LineOf(a)), sized.LinePolyline(sized.LineOf(b)));
            return hits.Count == 0 ? null : hits.MinBy(h => h.DistanceTo(near));
        }
        for (var k = sizes.BaseIndex + 1; k < sizes.Count; k++)
            if (Cross(k, at[k - 1]) is { } h) at[k] = h; else return null;
        for (var k = sizes.BaseIndex - 1; k >= 0; k--)
            if (Cross(k, at[k + 1]) is { } h) at[k] = h; else return null;
        var steps = Enumerable.Range(0, sizes.StepCount).Select(i => at[i + 1] - at[i]).ToArray();
        return steps.All(s => s.Length < 1e-9) ? null : steps;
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
