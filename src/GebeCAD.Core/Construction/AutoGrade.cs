using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Hacia dónde crece el punto en una regla automática.</summary>
public enum GradeWay
{
    /// <summary>Solo en horizontal; en vertical sigue creciendo lo que ya crecía.</summary>
    X,

    /// <summary>Solo en vertical; en horizontal sigue creciendo lo que ya crecía.</summary>
    Y,

    /// <summary>A lo largo de la línea, con lo que se diga que crece su largo en cada talla.</summary>
    Length,
}

/// <summary>
/// 0.36: reglas de escalado que se calculan solas para que algo se cumpla en todas las tallas (igualar un largo, mantener un
/// ángulo, quedar paralela, llegar al contorno…). Todas dejan el punto donde está en la talla base.
/// </summary>
public static class AutoGrade
{
    // ---------- Lo que crece en cada salto ----------

    /// <summary>Un valor para todos los saltos de talla, o uno por salto.</summary>
    public static double[] Growth(IReadOnlyList<double> values, int stepCount) =>
        values.Any(v => !double.IsFinite(v)) ? throw new ArgumentException("Hay un crecimiento que no es un número.")
        : values.Count == 1 ? [.. Enumerable.Repeat(values[0], stepCount)]
        : values.Count == stepCount ? [.. values]
        : throw new ArgumentException($"Escribe un crecimiento para todos los saltos de talla, o {stepCount} (uno por salto) separados con «;».");

    private static double[] Totals(PatternDocument doc, IReadOnlyList<double>? growth)
    {
        if (growth is null) return new double[doc.Sizes.Count];
        if (growth.Count != doc.Sizes.StepCount) throw new ArgumentException($"Hace falta un crecimiento por salto de talla ({doc.Sizes.StepCount}).");
        return [.. Grading.ToTotals([.. growth.Select(g => new Vec2(g, 0))], doc.Sizes).Select(v => v.X)];
    }

    /// <summary>Regla del punto a partir de dónde tiene que estar en cada talla.</summary>
    private static ICommand Rule(PatternDocument doc, int pointId, Func<int, Vec2> positionInSize)
    {
        if (doc.Sizes.StepCount == 0) throw new ArgumentException("Solo hay una talla: añade tallas en «Tabla de tallas».");
        var at = doc.PointOf(pointId).Position;
        var totals = Enumerable.Range(0, doc.Sizes.Count).Select(k => k == doc.Sizes.BaseIndex ? Vec2.Zero : positionInSize(k) - at).ToArray();
        if (totals.Any(t => !t.IsWithinLimits)) throw new ArgumentException("El punto se iría demasiado lejos en alguna talla.");
        return new SetGradeCommand(pointId, Grading.FromTotals(totals, doc.Sizes));
    }

    private static Vec2 In(PatternDocument doc, int pointId, int size) => doc.GradedPosition(doc.PointOf(pointId), size);

    // ---------- Igualar el largo ----------

    /// <summary>La línea crece en cada talla lo mismo que <paramref name="targets"/> (la suma), moviendo solo ese extremo y solo en una dirección.</summary>
    public static ICommand MatchLine(PatternDocument doc, int lineId, int pointId, IReadOnlyList<int> targets, bool horizontal)
    {
        var line = doc.LineOf(lineId);
        if (line.StartPointId != pointId && line.EndPointId != pointId) throw new ArgumentException("Elige una de las dos puntas de la línea.");
        if (line.StartPointId == line.EndPointId) throw new ArgumentException("Esa línea empieza y acaba en el mismo punto.");
        if (targets.Count == 0) throw new ArgumentException("Elige la línea con la que se iguala.");
        if (targets.Contains(lineId)) throw new ArgumentException("La línea con la que se iguala tiene que ser otra.");
        double Sum(PatternDocument d) => targets.Sum(t => d.LineLength(d.LineOf(t)));
        var (own, theirs) = (doc.LineLength(line), Sum(doc));
        var direction = horizontal ? new Vec2(1, 0) : new Vec2(0, 1);
        var command = Rule(doc, pointId, k =>
        {
            var sized = doc.ForSize(k).CloneForPreview();
            var goal = own + Sum(sized) - theirs;
            var from = doc.PointOf(pointId).Position;
            double Excess(double d)
            {
                sized.PointOf(pointId).Position = from + direction * d;
                return sized.LineLength(line) - goal;
            }
            return from + direction * (Nearest(Excess, Math.Max(own, goal) * 2 + 100)
                ?? throw new ArgumentException($"En la talla {doc.Sizes.Names[k]} no se puede igualar moviendo la punta solo en {(horizontal ? "horizontal" : "vertical")}: prueba en {(horizontal ? "vertical" : "horizontal")}."));
        });
        return command;
    }

    /// <summary>El cero de la función más cercano a 0 (hacia un lado o el otro).</summary>
    private static double? Nearest(Func<double, double> f, double reach)
    {
        var zero = f(0);
        if (Math.Abs(zero) < 1e-9) return 0;
        const int parts = 400;
        for (var i = 1; i <= parts; i++)
            foreach (var side in new[] { 1, -1 })
            {
                var (inner, outer) = (side * reach * (i - 1) / parts, side * reach * i / parts);
                var (a, b) = (f(inner), f(outer));
                if (Math.Sign(a) == Math.Sign(b)) continue;
                for (var n = 0; n < 60; n++)
                {
                    var middle = (inner + outer) / 2;
                    if (Math.Sign(f(middle)) == Math.Sign(a)) inner = middle;
                    else outer = middle;
                }
                return (inner + outer) / 2;
            }
        return null;
    }

    // ---------- Mantener el ángulo y quedar paralela ----------

    /// <summary>
    /// El ángulo que forman en ese punto sus dos líneas se mantiene en todas las tallas. De los sitios posibles se toma el que
    /// también mantiene la proporción: el triángulo con los puntos de al lado es el mismo, más grande o más pequeño.
    /// </summary>
    public static ICommand KeepAngle(PatternDocument doc, int pointId)
    {
        var (a, b) = Neighbours(doc, pointId);
        var at = doc.PointOf(pointId).Position;
        var (pa, pb) = (doc.PointOf(a).Position, doc.PointOf(b).Position);
        var side = pb - pa;
        if (side.Length < 0.1) throw new ArgumentException("Las dos líneas de ese punto van al mismo sitio: no hay ángulo que mantener.");
        var (u, v) = ((at - pa).Dot(side) / side.Dot(side), Cross(side, at - pa) / side.Dot(side));
        return Rule(doc, pointId, k =>
        {
            var start = In(doc, a, k);
            var now = In(doc, b, k) - start;
            return start + now * u + new Vec2(-now.Y, now.X) * v;
        });
    }

    /// <summary>Los puntos de al lado de uno donde se juntan dos líneas (si hay más, las del contorno), o los de su línea si va por dentro de ella.</summary>
    private static (int A, int B) Neighbours(PatternDocument doc, int pointId)
    {
        doc.PointOf(pointId);
        var around = new List<(int Point, bool Edge)>();
        foreach (var line in doc.Lines.Where(l => l.Uses(pointId)))
        {
            var ids = line.PointIds;
            var edge = doc.Pieces.Any(p => p.UsesLine(line.Id));
            for (var i = 0; i < ids.Count; i++)
            {
                if (ids[i] != pointId) continue;
                if (i > 0) around.Add((ids[i - 1], edge));
                if (i < ids.Count - 1) around.Add((ids[i + 1], edge));
            }
        }
        var chosen = around.Count > 2 && around.Count(x => x.Edge) == 2 ? around.Where(x => x.Edge).ToList() : around;
        return chosen.Count == 2 ? (chosen[0].Point, chosen[1].Point)
            : throw new ArgumentException(chosen.Count < 2 ? "En ese punto no se juntan dos líneas." : "En ese punto se juntan más de dos líneas: usa «Mantener ángulo» en la esquina de al lado.");
    }

    /// <summary>
    /// El ángulo de la esquina <paramref name="apexId"/>, entre el punto y <paramref name="otherId"/>, se mantiene en todas las
    /// tallas: el punto se mueve solo en horizontal, solo en vertical o a lo largo de la línea.
    /// </summary>
    public static ICommand KeepAngleEdge(PatternDocument doc, int pointId, int apexId, int otherId, GradeWay way, IReadOnlyList<double>? growth)
    {
        if (new[] { pointId, apexId, otherId }.Distinct().Count() < 3) throw new ArgumentException("Elige tres puntos distintos: el que se gradúa, la esquina y el otro lado.");
        var apex = doc.PointOf(apexId).Position;
        var turn = AngleOf(doc.PointOf(pointId).Position - apex) - AngleOf(doc.PointOf(otherId).Position - apex);
        return Along(doc, pointId, apexId, k => Direction(AngleOf(In(doc, otherId, k) - In(doc, apexId, k)) + turn), way, growth);
    }

    /// <summary>La línea entre el punto y <paramref name="otherId"/> queda paralela a la de la talla base en todas.</summary>
    public static ICommand Parallel(PatternDocument doc, int pointId, int otherId, GradeWay way, IReadOnlyList<double>? growth)
    {
        if (pointId == otherId) throw new ArgumentException("Elige el otro extremo de la línea.");
        var direction = Direction(AngleOf(doc.PointOf(pointId).Position - doc.PointOf(otherId).Position));
        return Along(doc, pointId, otherId, _ => direction, way, growth);
    }

    private static ICommand Along(PatternDocument doc, int pointId, int fromId, Func<int, Vec2> direction, GradeWay way, IReadOnlyList<double>? growth)
    {
        var length = doc.PointOf(pointId).Position.DistanceTo(doc.PointOf(fromId).Position);
        if (length < 0.1) throw new ArgumentException("Esos dos puntos están en el mismo sitio.");
        var totals = Totals(doc, growth);
        return Rule(doc, pointId, k =>
        {
            var (start, u, now) = (In(doc, fromId, k), direction(k), In(doc, pointId, k));
            if (way == GradeWay.Length) return length + totals[k] > 0 ? start + u * (length + totals[k]) : throw new ArgumentException($"En la talla {doc.Sizes.Names[k]} la línea se quedaría sin largo.");
            var across = way == GradeWay.X ? u.Y : u.X;
            // Casi a lo largo de la línea, el punto se iría lejísimos o encima de la esquina.
            if (Math.Abs(across) < 0.02)
                throw new ArgumentException(way == GradeWay.X ? "Esa línea es horizontal: moviendo el punto en horizontal no cambia de ángulo. Prueba en vertical." : "Esa línea es vertical: moviendo el punto en vertical no cambia de ángulo. Prueba en horizontal.");
            return way == GradeWay.X ? new Vec2(start.X + u.X * (now.Y - start.Y) / u.Y, now.Y) : new Vec2(now.X, start.Y + u.Y * (now.X - start.X) / u.X);
        });
    }

    private static double AngleOf(Vec2 v) => v.Length > 1e-6 ? Math.Atan2(v.Y, v.X) : throw new ArgumentException("Hay dos puntos en el mismo sitio.");

    private static Vec2 Direction(double angle) => new(Math.Cos(angle), Math.Sin(angle));

    private static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;

    // ---------- A una distancia por la línea ----------

    /// <summary>El punto queda en todas las tallas a la misma distancia, por la línea, de una de sus puntas (más lo que se diga que crece).</summary>
    public static ICommand AlongLine(PatternDocument doc, int pointId, int lineId, int fromPointId, IReadOnlyList<double>? growth)
    {
        var line = doc.LineOf(lineId);
        if (fromPointId != line.StartPointId && fromPointId != line.EndPointId) throw new ArgumentException("Se mide desde una de las dos puntas de la línea.");
        if (pointId == line.StartPointId || pointId == line.EndPointId) throw new ArgumentException("Elige un punto de en medio de la línea.");
        var at = doc.PointOf(pointId).Position;
        var poly = doc.LinePolyline(line);
        var hit = Polyline.Closest(poly, at);
        if (hit.Distance > 0.5) throw new ArgumentException("Ese punto no está en la línea.");
        var fromStart = fromPointId == line.StartPointId;
        var distance = fromStart ? hit.Along : Polyline.Length(poly) - hit.Along;
        var totals = Totals(doc, growth);
        var shape = line.Uses(pointId) ? GradeEdits.Between(doc, line, pointId) : null;
        return Rule(doc, pointId, k =>
        {
            var sized = doc.ForSize(k);
            if (shape is not null)
            {
                // Un punto de la propia línea: se busca en la línea como quedaría sin él (con su forma de siempre).
                sized = sized.CloneForPreview();
                sized.PointOf(pointId).Position = at + Grading.ToTotals(shape, doc.Sizes)[k];
            }
            var there = sized.LinePolyline(line);
            var length = Polyline.Length(there);
            var along = distance + totals[k];
            if (along < 0 || along > length) throw new ArgumentException($"En la talla {doc.Sizes.Names[k]} esa distancia se sale de la línea.");
            return Polyline.AtDistance(there, fromStart ? along : length - along).Point;
        });
    }

    /// <summary>Lo mismo para un piquete: desde el principio o desde el final de su línea.</summary>
    public static ICommand NotchAlong(PatternDocument doc, int pieceId, int notchIndex, bool fromEnd, IReadOnlyList<double>? growth)
    {
        var piece = doc.PieceOf(pieceId);
        if (notchIndex < 0 || notchIndex >= piece.Notches.Count) throw new ArgumentException("Ese piquete ya no existe.");
        if (doc.Sizes.StepCount == 0) throw new ArgumentException("Solo hay una talla: añade tallas en «Tabla de tallas».");
        if (piece.Notches[notchIndex] is { CrossLineId: not 0 } or { Bisector: true }) throw new ArgumentException("Ese piquete va con una esquina o con otra línea: se coloca solo en cada talla.");
        Totals(doc, growth);
        var grade = new NotchGrade(fromEnd, growth?.ToArray() ?? new double[doc.Sizes.StepCount]);
        return new GradeNotchCommand(pieceId, notchIndex, grade);
    }

    // ---------- Llegar al contorno ----------

    /// <summary>La punta de una línea de dentro llega al contorno en todas las tallas, moviéndose solo en horizontal o solo en vertical.</summary>
    public static ICommand ToContour(PatternDocument doc, int pointId, bool horizontal)
    {
        var piece = PieceOfInner(doc, pointId);
        var direction = horizontal ? new Vec2(1, 0) : new Vec2(0, 1);
        return Rule(doc, pointId, k => Hit(doc, piece, k, In(doc, pointId, k), direction));
    }

    /// <summary>La punta llega al contorno y la línea queda paralela a la de la base, siguiendo al otro extremo.</summary>
    public static ICommand ToContourParallel(PatternDocument doc, int pointId, int otherId)
    {
        var piece = PieceOfInner(doc, pointId);
        if (pointId == otherId) throw new ArgumentException("Elige el otro extremo de la línea.");
        var line = doc.PointOf(pointId).Position - doc.PointOf(otherId).Position;
        var direction = Direction(AngleOf(line));
        // Se busca desde donde quedaría la punta si la línea no cambiara de largo.
        return Rule(doc, pointId, k => Hit(doc, piece, k, In(doc, otherId, k) + line, direction));
    }

    /// <summary>
    /// La línea de dentro se separa de la de la base lo que se diga en cada talla (positivo, hacia arriba; si es vertical, hacia la
    /// derecha), en paralelo, y esas puntas llegan al contorno.
    /// </summary>
    public static ICommand ToContourOffset(PatternDocument doc, int lineId, IReadOnlyList<double> growth, params int[] pointIds)
    {
        var line = doc.LineOf(lineId);
        if (pointIds.Length == 0 || pointIds.Any(p => p != line.StartPointId && p != line.EndPointId)) throw new ArgumentException("Elige las puntas de la línea.");
        var piece = PieceOfInner(doc, line.StartPointId);
        var direction = Direction(AngleOf(doc.PointOf(line.EndPointId).Position - doc.PointOf(line.StartPointId).Position));
        var normal = new Vec2(-direction.Y, direction.X);
        if (normal.Y < -1e-9 || (Math.Abs(normal.Y) <= 1e-9 && normal.X < 0)) normal = normal * -1;
        var totals = Totals(doc, growth);
        return new SequenceCommand("Regla automática", [.. pointIds.Select<int, Func<PatternDocument, ICommand>>(id =>
        {
            var command = Rule(doc, id, k => Hit(doc, piece, k, doc.PointOf(id).Position + normal * totals[k], direction));
            return _ => command;
        })]);
    }

    private static PieceEntity PieceOfInner(PatternDocument doc, int pointId)
    {
        doc.PointOf(pointId);
        return doc.Pieces.FirstOrDefault(p => p.Internals.Any(i => doc.LineOf(i.LineId).Uses(pointId)) && !p.Edges.Any(e => doc.LineOf(e.LineId).Uses(pointId)))
            ?? throw new ArgumentException("Elige la punta de una línea de dentro de una pieza (que no sea ya un punto del contorno).");
    }

    /// <summary>Cruce del contorno de esa talla con la recta, el más cercano al sitio.</summary>
    private static Vec2 Hit(PatternDocument doc, PieceEntity piece, int size, Vec2 from, Vec2 direction)
    {
        var sized = doc.ForSize(size);
        var sew = sized.PieceSewLine(sized.PieceOf(piece.Id));
        var far = direction * 1e5;
        var hits = Polyline.Intersections([from - far, from + far], [.. sew, sew[0]]);
        return hits.Count > 0 ? hits.MinBy(h => h.DistanceTo(from))
            : throw new ArgumentException($"En la talla {doc.Sizes.Names[size]} la línea no llega al contorno por ahí.");
    }

    // ---------- Por desplazamiento de los bordes ----------

    /// <summary>
    /// Escalado por desplazamiento: en cada talla el borde que llega al punto y el que sale (recorriendo la pieza al revés que el
    /// reloj) se separan lo que se diga de los de la base (positivo, hacia fuera). El punto va a donde se cruzan.
    /// </summary>
    public static ICommand Offset(PatternDocument doc, int pieceId, int pointId, IReadOnlyList<double> before, IReadOnlyList<double> after)
    {
        var (incoming, outgoing) = EdgesAt(doc, pieceId, pointId);
        var (first, second) = (Totals(doc, before), Totals(doc, after));
        var at = doc.PointOf(pointId).Position;
        var (n1, n2) = (new Vec2(incoming.Y, -incoming.X), new Vec2(outgoing.Y, -outgoing.X));
        var cross = Cross(incoming, outgoing);
        // Casi recto: los dos bordes son el mismo y tienen que separarse igual.
        var straight = Math.Abs(cross) < 0.02;
        if (straight && first.Zip(second).Any(p => Math.Abs(p.First - p.Second) > 1e-9))
            throw new ArgumentException("En ese punto el borde sigue recto: los dos desplazamientos tienen que ser iguales.");
        return Rule(doc, pointId, k =>
        {
            if (straight) return at + n1 * first[k];
            var (p, q) = (at + n1 * first[k], at + n2 * second[k]);
            return p + incoming * (Cross(q - p, outgoing) / cross);
        });
    }

    /// <summary>Direcciones del contorno al llegar al punto y al salir de él, recorriendo la pieza en sentido antihorario.</summary>
    public static (Vec2 Incoming, Vec2 Outgoing) EdgesAt(PatternDocument doc, int pieceId, int pointId)
    {
        var sew = Verification.Contour.Sew(doc, doc.PieceOf(pieceId));
        var at = doc.PointOf(pointId).Position;
        var length = Polyline.Length(sew);
        var hit = Polyline.Closest(sew, at);
        if (hit.Distance > 0.01) throw new ArgumentException("Elige un punto del contorno de la pieza.");
        const double step = 0.05;
        Vec2 On(double s) => Polyline.AtDistance(sew, (s % length + length) % length).Point;
        return ((at - On(hit.Along - step)).Normalized(), (On(hit.Along + step) - at).Normalized());
    }
}
