using System.Globalization;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Fruncidos: añadir la tela que falta para el largo a fruncir y dejar sus marcas.</summary>
public static class Gathers
{
    /// <summary>Un corte cada tanto cuando no se dice cuántos (mm).</summary>
    public const double CutEveryMm = 50;

    /// <summary>Distancias de las dos líneas de hilván al borde, dentro del margen (mm), y alto de la nota.</summary>
    private static readonly double[] BastingMm = [3, 6];
    private const double NoteHeightMm = 5;
    private const double NoteInsetMm = 30;

    /// <summary>Medida en cm sin ceros de sobra («40», «27,5»).</summary>
    public static string Cm(double mm) => (mm / 10).ToString("0.##", CultureInfo.GetCultureInfo("es-ES"));

    /// <summary>
    /// Fruncido en el tramo del borde de <paramref name="start"/> a <paramref name="end"/> (por el lado más corto):
    /// el tramo tiene que llegar a medir <paramref name="gatheredMm"/> (A) para fruncirse hasta la medida final (B:
    /// <paramref name="finalMm"/> o, si no se escribe, lo que mide <paramref name="targetLineId"/>, copiado). Si mide
    /// menos que A, se abre la pieza en <paramref name="cuts"/> sitios (en paralelo o en abanico); si no, solo se marca.
    /// </summary>
    public static SequenceCommand Create(PatternDocument doc, int pieceId, Vec2 start, Vec2 end, double gatheredMm, double? finalMm,
        int? targetLineId, int? cuts, bool fan, bool basting)
    {
        var final = finalMm ?? (targetLineId is int t && doc.FindLine(t) is { } line ? doc.LineLength(line)
            : throw new ArgumentException("Escribe la medida final o elige la línea donde se cose."));
        if (!double.IsFinite(final) || final <= 0) throw new ArgumentException("Escribe la medida final o elige la línea donde se cose.");
        if (!double.IsFinite(gatheredMm) || gatheredMm <= final) throw new ArgumentException("El largo a fruncir tiene que ser mayor que la medida final.");
        if (cuts is int c && (c < 1 || c > 100)) throw new ArgumentException("El número de cortes tiene que estar entre 1 y 100.");
        var piece = doc.PieceOf(pieceId);
        var s = PieceOpen.OnContour(doc, piece, start);
        var e = PieceOpen.OnContour(doc, piece, end);
        if (s.DistanceTo(e) < 1) throw new ArgumentException("Marca dos sitios distintos del borde.");

        // Tramo de partida (antes de partir nada): dónde van los cortes y cuánto mide.
        var span = Span(doc, piece, s, e);
        var length = Polyline.Length(span);
        var added = gatheredMm - length;
        // Los extremos se buscan por su sitio solo al principio: al abrir, el final puede moverse.
        int? sId = null, eId = null;
        var forward = true;
        var steps = new List<Func<PatternDocument, ICommand>>
        {
            d => PieceOpen.SplitAt(d, pieceId, s),
            d => PieceOpen.SplitAt(d, pieceId, e),
            d =>
            {
                var directed = PieceOpen.Directed(d, d.PieceOf(pieceId));
                int At(Vec2 p) => directed.Select(x => x.From).First(id => d.PointOf(id).Position.DistanceTo(p) <= 0.5);
                (sId, eId) = (At(s), At(e));
                // El sentido se decide ahora, antes de abrir: abierto, el tramo puede pasar a ser el lado largo.
                var here = d.PieceOf(pieceId);
                forward = d.GatherLength(here, new Gather(sId.Value, eId.Value, final, null, []))
                    <= d.GatherLength(here, new Gather(eId.Value, sId.Value, final, null, []));
                return new ApplyEditCommand("", _ => new EditBatch());
            },
        };
        if (added > LineEdits.SameSpotMm)
        {
            var count = cuts ?? Math.Max(1, (int)Math.Ceiling(length / CutEveryMm));
            var each = added / count;
            var sew = doc.PieceSewLine(piece);
            var center = (piece.GrainStart + piece.GrainEnd) * 0.5;
            var lines = new List<(Vec2 From, Vec2 To)>();
            for (var k = 1; k <= count; k++)
            {
                var (at, tangent) = Polyline.AtDistance(span, length * k / (count + 1));
                var inward = new Vec2(-tangent.Y, tangent.X);
                if (!Polygon.Contains(sew, at + inward * 0.5)) inward = inward * -1;
                var far = sew.Max(v => v.DistanceTo(at)) * 2 + 1;
                var hits = Polyline.Intersections([at + inward * 0.5, at + inward * far], [.. sew, sew[0]]);
                if (hits.Count == 0) throw new ArgumentException("No se puede abrir la pieza en ese tramo.");
                lines.Add((at, hits.MinBy(h => h.DistanceTo(at))));
            }
            // Primero los cortes más lejos del hilo: cada uno mueve solo lo que queda más allá.
            foreach (var (from, to) in lines.OrderByDescending(l => DistanceToLine(center, l.From, l.To)))
                steps.Add(d => PieceOpen.Open(d, pieceId, from, to, each, fan ? 0 : each));
        }
        steps.Add(d => new ApplyEditCommand("Fruncido", dd => Marks(dd, pieceId, forward ? sId!.Value : eId!.Value, forward ? eId!.Value : sId!.Value, final, targetLineId, basting, added)));
        return new SequenceCommand("Fruncido", [.. steps]);
    }

    private static double DistanceToLine(Vec2 p, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        var rel = p - a;
        return Math.Abs(ab.X * rel.Y - ab.Y * rel.X) / ab.Length;
    }

    /// <summary>Recorrido del contorno de <paramref name="s"/> a <paramref name="e"/> por el lado más corto, en orden.</summary>
    private static IReadOnlyList<Vec2> Span(PatternDocument doc, PieceEntity piece, Vec2 s, Vec2 e)
    {
        var sew = doc.PieceSewLine(piece);
        var ring = (IReadOnlyList<Vec2>)[.. sew, sew[0]];
        var total = Polyline.Length(ring);
        var a = Polyline.Closest(ring, s).Along;
        var b = Polyline.Closest(ring, e).Along;
        var forward = (b - a + total) % total;
        var (from, to) = forward <= total - forward ? (a, a + forward) : (b, b + (total - forward));
        // Los vértices del anillo que caen dentro, más los extremos.
        var exact = new List<Vec2> { Polyline.AtDistance(ring, from % total).Point };
        var walked = 0.0;
        for (var i = 0; i < ring.Count - 1; i++)
        {
            walked += ring[i].DistanceTo(ring[i + 1]);
            foreach (var lap in new[] { 0.0, total })
                if (walked + lap > from + 1e-9 && walked + lap < to - 1e-9) exact.Add(ring[i + 1]);
        }
        exact.Add(Polyline.AtDistance(ring, to % total).Point);
        var ordered = exact.Skip(1).Take(exact.Count - 2)
            .OrderBy(p => ((Polyline.Closest(ring, p).Along - from) % total + total) % total).ToList();
        return [exact[0], .. ordered, exact[^1]];
    }

    private static EditBatch Marks(PatternDocument d, int pieceId, int sId, int eId, double final, int? targetLineId, bool basting, double added)
    {
        var piece = d.PieceOf(pieceId);
        // En el sentido de la pieza, del principio al final (decidido antes de abrir).
        var gather = new Gather(sId, eId, final, targetLineId, []);

        var batch = new EditBatch();
        var path = GatherPath(d, piece, gather);
        var polys = d.PieceEdgePolylines(piece);
        var ring = path.SelectMany(i => polys[i]).ToList();
        var length = Polyline.Length(ring);

        // Piquetes en el principio, el final y el centro del tramo.
        var notches = piece.Notches.ToList();
        void NotchAt(double along)
        {
            var walked = 0.0;
            foreach (var i in path)
            {
                var l = Polyline.Length(polys[i]);
                if (along <= walked + l + 1e-9)
                {
                    var edge = piece.Edges[i];
                    var within = Math.Clamp(along - walked, 0, l);
                    notches.Add(new Notch(edge.LineId, edge.Reversed ? l - within : within));
                    return;
                }
                walked += l;
            }
        }
        NotchAt(0);
        NotchAt(length / 2);
        NotchAt(length);

        // Nota y líneas de hilván.
        var sew = d.PieceSewLine(piece);
        var (mid, tangent) = Polyline.AtDistance(ring, length / 2);
        var inward = new Vec2(-tangent.Y, tangent.X);
        if (!Polygon.Contains(sew, mid + inward * 0.5)) inward = inward * -1;
        var annotations = piece.Annotations.ToList();
        var notePlace = mid + inward * NoteInsetMm;
        if (!Polygon.Contains(sew, notePlace)) notePlace = mid + inward * 2;
        // A lo largo del borde fruncido, en el sentido que se lee (no del revés).
        var angle = Math.Atan2(tangent.Y, tangent.X) * 180 / Math.PI;
        if (angle > 90 + 1e-9) angle -= 180;
        else if (angle <= -90 + 1e-9) angle += 180;
        annotations.Add(new Annotation(notePlace, "{fruncido}", NoteHeightMm, PieceEntity.NormalizeAngle(angle)));
        var internals = piece.Internals.ToList();
        var bastings = new List<int>();
        if (basting)
            foreach (var offset in BastingMm)
            {
                var pts = Polyline.Offset(Polyline.Dedupe(ring), -1 * offset * Math.Sign(Inside(sew, ring, inward)));
                var ids = new List<int>();
                foreach (var p in pts)
                {
                    var id = batch.NewId(d);
                    batch.AddedPoints.Add((id, p, null));
                    ids.Add(id);
                }
                var kind = ids.Count == 2 ? LineKind.Straight : LineKind.Curve;
                var line = new LineEntity(batch.NewId(d), ids, kind, kind == LineKind.Curve ? Enumerable.Range(1, ids.Count - 2).ToArray() : null);
                batch.AddedLines.Add(line);
                bastings.Add(line.Id);
                internals.Add(new InternalLine(line.Id, false));
            }

        batch.ReplacedPieces.Add(piece.WithNotches(notches).WithAnnotations(annotations).WithInternals(internals)
            .WithGathers([.. piece.Gathers, gather with { BastingLineIds = bastings }]));
        if (added <= LineEdits.SameSpotMm) batch.Note = $"Sin tela añadida: el tramo ya mide {Cm(length)} cm; solo se han puesto las marcas.";
        return batch;
    }

    /// <summary>+1 si el desplazamiento positivo de <c>Polyline.Offset</c> va hacia dentro de la pieza, −1 si hacia fuera.</summary>
    private static double Inside(IReadOnlyList<Vec2> sew, IReadOnlyList<Vec2> ring, Vec2 inward)
    {
        var probe = Polyline.Offset(Polyline.Dedupe(ring), 1);
        var mid = Polyline.AtDistance(probe, Polyline.Length(probe) / 2).Point;
        return Polygon.Contains(sew, mid) ? 1 : -1;
    }

    /// <summary>Índices de los tramos del contorno que recorre el fruncido.</summary>
    public static List<int> GatherPath(PatternDocument d, PieceEntity piece, Gather gather)
    {
        var directed = PieceOpen.Directed(d, piece);
        var start = Array.FindIndex(directed, x => x.From == gather.StartPointId);
        var path = new List<int>();
        if (start < 0) return path;
        for (var i = start; path.Count < directed.Length; i = (i + 1) % directed.Length)
        {
            path.Add(i);
            if (directed[i].To == gather.EndPointId) return path;
        }
        return [];
    }
}
