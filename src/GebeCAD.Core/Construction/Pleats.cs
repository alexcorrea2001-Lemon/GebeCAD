using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Pliegues: abrir la pieza (o solo marcar) y dejar sus líneas, piquetes y taladros.</summary>
public static class Pleats
{
    /// <summary>Diámetro de los taladros del pliegue (mm).</summary>
    private const double DrillMm = 3;

    /// <summary>Tela que añade el pliegue por cada mm de profundidad.</summary>
    public static double Factor(PleatKind kind) => kind == PleatKind.Knife ? 2 : 4;

    /// <summary>
    /// Posición de cada línea del pliegue a través de la apertura (0 = lado que se queda, 1 = lado que se mueve).
    /// Plano: doblez y colocación. Hueco y encontrado: los dos dobleces y el centro, donde se juntan.
    /// </summary>
    public static double[] Fractions(PleatKind kind) => kind == PleatKind.Knife ? [0, 1] : [0, 0.5, 1];

    /// <summary>Tela que añade el pliegue en su extremo (mm); nada si solo se marca.</summary>
    public static double AddedFabricMm(PleatKind kind, double depthMm, bool markOnly) => markOnly ? 0 : Factor(kind) * depthMm;

    /// <summary>
    /// Pliegue entre <paramref name="from"/> (borde de entrada) y <paramref name="to"/> (borde opuesto o punto final).
    /// Abre la pieza la tela que hace falta, salvo con <paramref name="markOnly"/> o si es flotante, que solo marcan.
    /// Con <paramref name="count"/>, varios iguales cada <paramref name="spacingMm"/> hacia <paramref name="openSide"/>, que es
    /// el lado que se mueve. <paramref name="foldLineId"/>: línea de dentro que lo marcaba, que se quita.
    /// </summary>
    public static ICommand Create(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, PleatKind kind, PleatReach reach,
        double depthMm, double? depthEndMm, double? sewnMm, PleatSide side, bool markOnly,
        int count = 1, double spacingMm = 0, Vec2? openSide = null, int? foldLineId = null)
    {
        if (count is < 1 or > 50) throw new ArgumentException("Escribe cuántos pliegues (de 1 a 50).");
        if (count > 1 && (!double.IsFinite(spacingMm) || spacingMm <= 0)) throw new ArgumentException("Escribe la distancia entre un pliegue y el siguiente (cm).");
        if (count > 1 && reach is (PleatReach.Floating or PleatReach.ToPoint))
            throw new ArgumentException("Varios pliegues a la vez tienen que ir de borde a borde.");
        if (count == 1 && foldLineId is null) return One(doc, pieceId, from, to, kind, reach, depthMm, depthEndMm, sewnMm, side, markOnly, openSide);

        var axis = to - from;
        if (axis.Length < 1) throw new ArgumentException("La línea es demasiado corta.");
        var normal = new Vec2(-axis.Y, axis.X).Normalized();
        var step = spacingMm;
        if (markOnly) step += Factor(kind) * depthMm; // sin añadir tela, la del pliegue sale de la que hay
        else
        {
            // Hacia dónde van los demás: hacia el lado que se abre (sin decirlo, el que no lleva el hilo).
            var piece = doc.PieceOf(pieceId);
            var side1 = openSide is { } o ? (o - from).Dot(normal) : -((piece.GrainStart + piece.GrainEnd) * 0.5 - from).Dot(normal);
            if (side1 < 0) normal = normal * -1;
            openSide ??= from + axis * 0.5 + normal * 10;
        }
        var towards = openSide;
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (foldLineId is int fold) steps.Add(_ => new ApplyEditCommand("Pliegue", d => DropFoldLine(d, pieceId, fold)));
        // Del último al primero: al abrir uno solo se mueve lo que hay más allá, y los que faltan siguen en su sitio.
        for (var k = count - 1; k >= 0; k--)
        {
            var offset = normal * (k * step);
            var first = k == 0;
            steps.Add(d =>
            {
                var (a, b) = first ? (from, to) : Across(d, d.PieceOf(pieceId), from + axis * 0.5 + offset, axis);
                return One(d, pieceId, a, b, kind, reach, depthMm, depthEndMm, sewnMm, side, markOnly, towards is { } t ? t + offset : null);
            });
        }
        return new SequenceCommand(count == 1 ? "Pliegue" : "Pliegues", [.. steps]);
    }

    /// <summary>La línea de dentro que marcaba el pliegue sobra: la sustituyen las del propio pliegue.</summary>
    private static EditBatch DropFoldLine(PatternDocument d, int pieceId, int lineId)
    {
        var batch = new EditBatch();
        var piece = d.PieceOf(pieceId);
        if (!piece.UsesInternal(lineId)) return batch;
        batch.ReplacedPieces.Add(piece.WithInternals(piece.Internals.Where(i => i.LineId != lineId).ToArray()));
        if (d.Pieces.Any(p => p.Id != pieceId && (p.UsesLine(lineId) || p.UsesInternal(lineId)))) return batch;
        batch.RemovedLines.Add(lineId);
        foreach (var id in d.LineOf(lineId).PointIds.Distinct())
            if (!d.Lines.Any(l => l.Id != lineId && l.Uses(id)) && !d.MarkedPoints.Contains(id)) batch.RemovedPoints.Add(id);
        return batch;
    }

    /// <summary>Una línea de dentro alargada en recta por los dos extremos hasta el contorno: por dónde se abre el pliegue.</summary>
    public static (Vec2 From, Vec2 To) AcrossPiece(PatternDocument doc, int pieceId, int lineId)
    {
        var line = doc.LineOf(lineId);
        var (a, b) = (doc.PointOf(line.StartPointId).Position, doc.PointOf(line.EndPointId).Position);
        if (a.DistanceTo(b) < 1) throw new ArgumentException("La línea es demasiado corta.");
        return Across(doc, doc.PieceOf(pieceId), (a + b) * 0.5, b - a);
    }

    /// <summary>Sitios del contorno a un lado y al otro de <paramref name="middle"/> en esa dirección.</summary>
    private static (Vec2 From, Vec2 To) Across(PatternDocument doc, PieceEntity piece, Vec2 middle, Vec2 direction)
    {
        var sew = doc.PieceSewLine(piece);
        if (!Polygon.Contains(sew, middle)) throw new ArgumentException("Los pliegues no caben en la pieza: pon menos o más juntos.");
        var u = direction.Normalized();
        var hits = Polyline.Intersections([middle - u * LineRecut.Far, middle + u * LineRecut.Far], [.. sew, sew[0]]);
        var before = hits.Where(h => (h - middle).Dot(u) < 0).ToArray();
        var after = hits.Where(h => (h - middle).Dot(u) > 0).ToArray();
        if (before.Length == 0 || after.Length == 0) throw new ArgumentException("La línea tiene que cruzar la pieza de lado a lado una sola vez.");
        return (before.MinBy(h => h.DistanceTo(middle)), after.MinBy(h => h.DistanceTo(middle)));
    }

    private static ICommand One(PatternDocument doc, int pieceId, Vec2 from, Vec2 to, PleatKind kind, PleatReach reach,
        double depthMm, double? depthEndMm, double? sewnMm, PleatSide side, bool markOnly, Vec2? openSide)
    {
        if (!double.IsFinite(depthMm) || depthMm <= 0) throw new ArgumentException("Escribe la profundidad del pliegue (cm).");
        if (depthEndMm is double end && (!double.IsFinite(end) || end < 0)) throw new ArgumentException("La profundidad del otro extremo no puede ser negativa.");
        if (reach == PleatReach.Sewn && (sewnMm is not double s || !double.IsFinite(s) || s <= 0 || s >= from.DistanceTo(to)))
            throw new ArgumentException("Escribe cuánto va cosido (cm), menos que el largo del pliegue.");
        var piece = doc.PieceOf(pieceId);
        var startWidth = Factor(kind) * depthMm;
        var endWidth = reach == PleatReach.ToPoint ? 0 : Factor(kind) * (depthEndMm ?? depthMm);
        var pleat = new Pleat(kind, reach, depthMm, depthEndMm, reach == PleatReach.Sewn ? sewnMm : null, side, []);

        if (markOnly || reach == PleatReach.Floating)
        {
            var p1 = reach == PleatReach.Floating ? from : PieceOpen.OnContour(doc, piece, from);
            var p2 = reach is PleatReach.Floating or PleatReach.ToPoint ? to : PieceOpen.OnContour(doc, piece, to);
            var sew = doc.PieceSewLine(piece);
            if (reach == PleatReach.Floating && (!Polygon.Contains(sew, p1) || !Polygon.Contains(sew, p2)))
                throw new ArgumentException("Un pliegue flotante tiene que estar entero dentro de la pieza.");
            return new ApplyEditCommand("Pliegue", d => MarkOnly(d, pieceId, p1, p2, startWidth, endWidth, pleat, openSide));
        }

        OpenResult? opened = null;
        ICommand open = reach == PleatReach.ToPoint
            ? PieceOpen.OpenToPoint(doc, pieceId, from, to, startWidth, r => opened = r)
            : PieceOpen.Open(doc, pieceId, from, to, startWidth, endWidth, r => opened = r,
                hold: openSide is { } open1 ? from + from - open1 : null);
        return new SequenceCommand("Pliegue",
            _ => open,
            _ => new ApplyEditCommand("Pliegue", d => Marks(d, pieceId, opened!, reach == PleatReach.ToPoint ? to : null, pleat)));
    }

    /// <summary>Líneas, piquetes y taladros del pliegue sobre la apertura que acaba de hacerse.</summary>
    private static EditBatch Marks(PatternDocument d, int pieceId, OpenResult opened, Vec2? endPoint, Pleat pleat)
    {
        var piece = d.PieceOf(pieceId);
        var batch = new EditBatch();
        PointEntity P(int id) => d.PointOf(id);
        var (a0, a1) = (P(opened.FixedStartPointId), P(opened.MovedStartPointId));
        var (b0, b1) = (P(opened.FixedEndPointId), P(opened.MovedEndPointId));
        int? end = null;
        if (endPoint is Vec2 e)
        {
            end = batch.NewId(d);
            batch.AddedPoints.Add((end.Value, e, null));
        }

        int PointAt(PointEntity x, PointEntity y, double f)
        {
            if (f <= 0) return x.Id;
            if (f >= 1) return y.Id;
            var id = batch.NewId(d);
            batch.AddedPoints.Add((id, x.Position + (y.Position - x.Position) * f, LineParts.InterpolateGrade(x, y, f)));
            return id;
        }
        var fractions = Fractions(pleat.Kind);
        var lines = new List<int>();
        var entries = new List<Vec2>();
        foreach (var f in fractions)
        {
            var start = PointAt(a0, a1, f);
            var stop = end ?? PointAt(b0, b1, f);
            var line = new LineEntity(batch.NewId(d), [start, stop], LineKind.Straight, null);
            batch.AddedLines.Add(line);
            lines.Add(line.Id);
            entries.Add(a0.Position + (a1.Position - a0.Position) * f);
        }

        // Piquetes en el borde de entrada (el puente que sale del punto de entrada que se quedó).
        var notches = piece.Notches.ToList();
        var bridgeId = opened.BridgeLineIds.FirstOrDefault(id => d.LineOf(id).Uses(opened.FixedStartPointId));
        if (bridgeId != 0)
        {
            var poly = d.LinePolyline(d.LineOf(bridgeId));
            foreach (var at in entries) notches.Add(new Notch(bridgeId, Polyline.Closest(poly, at).Along));
        }
        var drills = piece.Drills.ToList();
        if (end is not null) drills.Add(new Drill(endPoint!.Value, DrillMm));
        if (pleat.SewnMm is double sewn)
        {
            var first = (b0.Position - a0.Position) * (1 / a0.Position.DistanceTo(b0.Position));
            drills.Add(new Drill(a0.Position + first * sewn, DrillMm));
        }
        batch.ReplacedPieces.Add(piece
            .WithInternals([.. piece.Internals, .. lines.Select(id => new InternalLine(id, false))])
            .WithNotches(notches)
            .WithDrills(drills)
            .WithPleats([.. piece.Pleats, pleat with { LineIds = lines }]));
        return batch;
    }

    /// <summary>Solo las líneas del pliegue, sobre la tela que ya hay: una franja junto a la recta de <paramref name="p1"/> a <paramref name="p2"/>.</summary>
    private static EditBatch MarkOnly(PatternDocument d, int pieceId, Vec2 p1, Vec2 p2, double startWidth, double endWidth, Pleat pleat, Vec2? openSide)
    {
        var piece = d.PieceOf(pieceId);
        var batch = new EditBatch();
        var axis = p2 - p1;
        var normal = new Vec2(-axis.Y, axis.X) * (1 / axis.Length);
        // Hacia el mismo lado que si se abriera: el que se diga o, si no, el que no lleva el hilo.
        var toward = openSide is { } o ? (o - p1).Dot(normal) : -((piece.GrainStart + piece.GrainEnd) * 0.5 - p1).Dot(normal);
        if (toward < 0) normal = normal * -1;
        // Las puntas que van al borde llegan al borde, aunque esté en cuesta, y crecen con él.
        IReadOnlyList<Vec2> sew = [.. d.PieceSewLine(piece), d.PieceSewLine(piece)[0]];
        (Vec2 At, IReadOnlyList<Vec2>? Grade) End(Vec2 at, Vec2 other, bool onEdge)
        {
            if (!onEdge) return (at, null);
            var u = (at - other).Normalized();
            var hits = Polyline.Intersections([at - u * (at.DistanceTo(other) * 0.5), at + u * LineRecut.Far], sew);
            var place = hits.Count == 0 ? at : hits.MinBy(h => h.DistanceTo(at));
            return (place, LineRecut.GradeOnContour(d, piece, place));
        }
        var lines = new List<int>();
        int? sharedEnd = null;
        foreach (var f in Fractions(pleat.Kind))
        {
            var a = batch.NewId(d);
            var (from, to) = (p1 + normal * (startWidth * f), p2 + normal * (endWidth * f));
            var start = End(from, to, pleat.Reach != PleatReach.Floating);
            batch.AddedPoints.Add((a, start.At, start.Grade));
            int b;
            if (pleat.Reach == PleatReach.ToPoint)
            {
                if (sharedEnd is null)
                {
                    sharedEnd = batch.NewId(d);
                    batch.AddedPoints.Add((sharedEnd.Value, p2, null));
                }
                b = sharedEnd.Value;
            }
            else
            {
                b = batch.NewId(d);
                var stop = End(to, from, pleat.Reach != PleatReach.Floating);
                batch.AddedPoints.Add((b, stop.At, stop.Grade));
            }
            var line = new LineEntity(batch.NewId(d), [a, b], LineKind.Straight, null);
            batch.AddedLines.Add(line);
            lines.Add(line.Id);
        }
        var drills = piece.Drills.ToList();
        if (pleat.Reach == PleatReach.Floating) drills.AddRange([new Drill(p1, DrillMm), new Drill(p2, DrillMm)]);
        if (pleat.Reach == PleatReach.ToPoint) drills.Add(new Drill(p2, DrillMm));
        if (pleat.SewnMm is double sewn) drills.Add(new Drill(p1 + axis * (sewn / axis.Length), DrillMm));
        batch.ReplacedPieces.Add(piece
            .WithInternals([.. piece.Internals, .. lines.Select(id => new InternalLine(id, false))])
            .WithDrills(drills)
            .WithPleats([.. piece.Pleats, pleat with { LineIds = lines }]));
        return batch;
    }

    /// <summary>
    /// El pliegue plano como plegado del margen, si su tela está entre dos puntos seguidos del contorno (abierto con
    /// la herramienta). Los huecos y encontrados todavía no hacen tejado.
    /// </summary>
    public static SeamFold? Fold(PatternDocument doc, PieceEntity piece, Pleat pleat)
    {
        // Desde 0.17 el plano lleva 2 líneas (doblez y colocación); los archivos antiguos, 3 (con la del medio).
        if (pleat.Kind != PleatKind.Knife || pleat.LineIds.Count is not (2 or 3) || pleat.Reach == PleatReach.Floating) return null;
        var lines = pleat.LineIds.Select(doc.FindLine).ToArray();
        if (lines.Any(l => l is null || l.Kind != LineKind.Straight)) return null;
        (Vec2 Inner, Vec2 Outer) Fold(LineEntity l) => (doc.PointOf(l.EndPointId).Position, doc.PointOf(l.StartPointId).Position);
        var (first, last) = (lines[0]!.StartPointId, lines[^1]!.StartPointId);
        var directed = PieceOpen.Directed(doc, piece);
        var i = Array.FindIndex(directed, x => (x.From == first && x.To == last) || (x.From == last && x.To == first));
        if (i < 0) return null;
        var fixedFirst = directed[i].From == first;
        // El doblez de dentro va a mitad de camino entre el doblez y la colocación.
        var (fa, fb) = (Fold(lines[0]!), Fold(lines[^1]!));
        (Vec2 Inner, Vec2 Outer) middle = lines.Length == 3 ? Fold(lines[1]!) : ((fa.Inner + fb.Inner) * 0.5, (fa.Outer + fb.Outer) * 0.5);
        var (f0, f1) = (fixedFirst ? fa : fb, middle);
        if (f0.Inner.DistanceTo(f0.Outer) < 1e-6 || f1.Inner.DistanceTo(f1.Outer) < 1e-6) return null;
        var close = Affine2.Reflection(f1.Inner, f1.Outer).Then(Affine2.Reflection(f0.Inner, f0.Outer));
        var towardPrev = fixedFirst == (pleat.Side == PleatSide.TowardFixed);
        return new SeamFold(i, i, [f0, f1], close, towardPrev);
    }
}
