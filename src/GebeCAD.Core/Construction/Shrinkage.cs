using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Encoger o estirar piezas (0.34) por lo que la tela mengua o da de sí: a lo ancho y a lo alto, en % o en medida. La pieza recuerda
/// cuánto se ha cambiado y puede volver a su tamaño. El margen de costura no cambia.
/// </summary>
public static class Shrinkage
{
    /// <summary>En %: 14 la hace un 14 % más grande; −50, la mitad.</summary>
    public static ICommand Percent(PatternDocument doc, IReadOnlyList<int> pieceIds, double xPercent, double yPercent) =>
        Make(doc, pieceIds, _ => (1 + xPercent / 100, 1 + yPercent / 100));

    /// <summary>En mm: lo que crece (o mengua, si es negativo) cada pieza a lo ancho y a lo alto.</summary>
    public static ICommand Linear(PatternDocument doc, IReadOnlyList<int> pieceIds, double xMm, double yMm) =>
        Make(doc, pieceIds, sew =>
        {
            var (w, h) = (sew.Max(p => p.X) - sew.Min(p => p.X), sew.Max(p => p.Y) - sew.Min(p => p.Y));
            return ((w + xMm) / w, (h + yMm) / h);
        });

    private static SequenceCommand Make(PatternDocument doc, IReadOnlyList<int> pieceIds, Func<IReadOnlyList<Vec2>, (double X, double Y)> factors)
    {
        if (pieceIds.Count == 0) throw new ArgumentException("Elige la pieza que se encoge o se estira.");
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var id in pieceIds)
        {
            var (x, y) = factors(doc.PieceSewLine(doc.PieceOf(id)));
            if (!double.IsFinite(x) || !double.IsFinite(y) || (Math.Abs(x - 1) < 1e-9 && Math.Abs(y - 1) < 1e-9))
                throw new ArgumentException("Escribe cuánto crece o mengua la pieza, a lo ancho (X) o a lo alto (Y).");
            if (x < 0.05 || y < 0.05) throw new ArgumentException("No se puede encoger tanto: la pieza se quedaría sin tamaño.");
            if (x > 20 || y > 20) throw new ArgumentException("No se puede estirar tanto.");
            var scale = new Affine2(x, 0, 0, y, Vec2.Zero);
            steps.AddRange(Apply(id, scale, d => d.ShrinkOf(id) is { } before ? before.Then(scale) : scale));
        }
        return new SequenceCommand("Encoger o estirar", [.. steps]);
    }

    /// <summary>Devuelve las piezas a su tamaño, en la posición y con el giro que tengan ahora.</summary>
    public static ICommand Remove(PatternDocument doc, IReadOnlyList<int> pieceIds)
    {
        var ids = pieceIds.Where(id => doc.ShrinkOf(id) is not null).ToArray();
        if (ids.Length == 0) throw new ArgumentException("Esa pieza no está encogida ni estirada.");
        return new SequenceCommand("Quitar encogido", [.. ids.SelectMany(id =>
        {
            var m = doc.ShrinkOf(id)!.Value;
            // m es la original encogida y luego girada: se queda solo el giro (la parte de m que no deforma).
            var det = m.A * m.D - m.B * m.C;
            var size = Math.Abs(det);
            var sign = Math.Sign(det);
            var turn = new Affine2(m.A + sign * m.D, m.B - sign * m.C, m.C - sign * m.B, m.D + sign * m.A, Vec2.Zero);
            var norm = Math.Sqrt(Math.Abs(turn.A * turn.D - turn.B * turn.C));
            turn = new Affine2(turn.A / norm, turn.B / norm, turn.C / norm, turn.D / norm, Vec2.Zero);
            return Apply(id, m.Inverse().Then(turn), _ => null);
        })]);
    }

    private static IEnumerable<Func<PatternDocument, ICommand>> Apply(int id, Affine2 linear, Func<PatternDocument, Affine2?> record)
    {
        Affine2? after = null;
        var notches = new List<Vec2>();
        var pose = Affine2.Identity;
        yield return d =>
        {
            after = record(d);
            pose = d.PoseOf(id);
            var center = PieceMoves.Center(d, id);
            var move = new PieceMoves.Affine(linear.A, linear.B, linear.C, linear.D, center - linear.Linear(center));
            var piece = d.PieceOf(id);
            notches.Clear();
            notches.AddRange(piece.Notches.Select(n => move.Apply(Polyline.AtDistance(d.LinePolyline(d.LineOf(n.LineId)), n.AlongMm).Point)));
            return PieceMoves.Transform("Encoger o estirar", id, _ => move, evenAnchored: true);
        };
        // Los piquetes, en el mismo sitio de la línea aunque haya cambiado de largo.
        yield return _ => new ApplyEditCommand("Encoger o estirar", d =>
        {
            var piece = d.PieceOf(id);
            var batch = new EditBatch();
            batch.ReplacedPieces.Add(piece.WithNotches(piece.Notches
                .Select((n, i) => n with { AlongMm = Polyline.Closest(d.LinePolyline(d.LineOf(n.LineId)), notches[i]).Along }).ToArray()));
            batch.Shrinks[id] = after;
            batch.Poses[id] = pose; // encoger no es moverla
            return batch;
        });
    }
}
