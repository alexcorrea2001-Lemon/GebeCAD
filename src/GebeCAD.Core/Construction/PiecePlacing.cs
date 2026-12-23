using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>0.35: colocar piezas, de una en una o varias a la vez, sin deformarlas.</summary>
public static partial class PiecePlacing
{
    /// <summary>Paso de la rejilla (mm).</summary>
    public const double GridMm = 10;

    private static PieceMoves.Affine Of(Affine2 m) => new(m.A, m.B, m.C, m.D, m.T);

    private static SequenceCommand Each(string text, IReadOnlyList<int> pieceIds, Func<int, ICommand> make)
    {
        if (pieceIds.Count == 0) throw new ArgumentException("Elige la pieza.");
        return new SequenceCommand(text, [.. pieceIds.Distinct().Select<int, Func<PatternDocument, ICommand>>(id => _ => make(id))]);
    }

    public static ICommand Move(PatternDocument doc, IReadOnlyList<int> pieceIds, Vec2 delta)
    {
        foreach (var id in pieceIds) doc.PieceOf(id);
        return Each("Mover pieza", pieceIds, id => PieceMoves.Move(doc, id, delta));
    }

    public static ICommand Rotate(PatternDocument doc, IReadOnlyList<int> pieceIds, double degrees, Vec2 pivot)
    {
        foreach (var id in pieceIds) doc.PieceOf(id);
        return Each("Girar pieza", pieceIds, id => PieceMoves.Rotate(doc, id, degrees, pivot));
    }

    /// <summary>Grados que hay que girar alrededor de <paramref name="pivot"/>, por el camino corto, para que <paramref name="reference"/> quede en horizontal o en vertical con él.</summary>
    public static double AngleToAxis(Vec2 pivot, Vec2 reference, bool horizontal)
    {
        var d = reference - pivot;
        if (d.Length < 0.1) throw new ArgumentException("El punto que se alinea tiene que estar separado del punto de giro.");
        var target = horizontal ? 0 : 90;
        return Math.IEEERemainder(target - Math.Atan2(d.Y, d.X) * 180 / Math.PI, 180);
    }

    /// <summary>Grados con los que un punto a <paramref name="radiusMm"/> del giro queda a <paramref name="gapMm"/> de la línea de casado.</summary>
    public static double AngleForGap(double radiusMm, double gapMm) =>
        radiusMm > 0 && Math.Abs(gapMm) <= radiusMm ? Math.Asin(gapMm / radiusMm) * 180 / Math.PI
        : throw new ArgumentException("Esa distancia es mayor que lo que hay del punto de giro a la punta de la línea.");

    /// <summary>Lo que se separa de la línea de casado un punto a <paramref name="radiusMm"/> del giro cuando las dos líneas forman ese ángulo.</summary>
    public static double GapForAngle(double radiusMm, double degrees) => radiusMm * Math.Sin(degrees * Math.PI / 180);

    /// <summary>Cruce de la rejilla más cercano.</summary>
    public static Vec2 GridPoint(Vec2 p, double stepMm = GridMm) => new(Math.Round(p.X / stepMm) * stepMm + 0.0, Math.Round(p.Y / stepMm) * stepMm + 0.0);

    /// <summary>Voltea la pieza sobre una línea; si es curva, sobre la recta que une sus puntas.</summary>
    public static ICommand FlipAbout(PatternDocument doc, int pieceId, int lineId)
    {
        doc.PieceOf(pieceId);
        var line = doc.LineOf(lineId);
        var (a, b) = (doc.PointOf(line.StartPointId).Position, doc.PointOf(line.EndPointId).Position);
        if (a.DistanceTo(b) < 1) throw new ArgumentException("Esa línea empieza y acaba en el mismo sitio: elige otra.");
        return PieceMoves.Transform("Invertir pieza", pieceId, _ => Of(Affine2.Reflection(a, b)));
    }

    /// <summary>Dirección de una línea desde un sitio suyo, hacia el lado donde está el clic (en una punta, hacia dentro de la línea).</summary>
    public static Vec2 DirectionAt(PatternDocument doc, int lineId, Vec2 at, Vec2 click)
    {
        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var length = Polyline.Length(poly);
        var (from, to) = (Polyline.Closest(poly, at).Along, Polyline.Closest(poly, click).Along);
        var forward = from < 0.5 || (from <= length - 0.5 && (Math.Abs(to - from) < 0.5 ? from <= length / 2 : to > from));
        var tangent = Polyline.AtDistance(poly, from).Tangent.Normalized();
        return forward ? tangent : tangent * -1;
    }

    /// <summary>
    /// Colocar y girar: lleva el sitio <paramref name="from"/> de la pieza sobre <paramref name="to"/> y la gira hasta que su
    /// dirección forma <paramref name="degrees"/> con la de destino (0: una línea sobre la otra).
    /// </summary>
    public static ICommand Place(PatternDocument doc, int pieceId, Vec2 from, Vec2 fromDirection, Vec2 to, Vec2 toDirection, double degrees)
    {
        doc.PieceOf(pieceId);
        if (!double.IsFinite(degrees)) throw new ArgumentException("Escribe el ángulo en grados.");
        var angle = Math.Atan2(toDirection.Y, toDirection.X) - Math.Atan2(fromDirection.Y, fromDirection.X) + degrees * Math.PI / 180;
        return PieceMoves.Transform("Colocar y girar", pieceId, _ => Of(Affine2.Rotation(from, angle).Then(Affine2.Translation(to - from))));
    }

    /// <summary>Deshace los giros y volteos que ha dado la pieza desde que se creó; se queda en el sitio donde está.</summary>
    public static ICommand BackToStart(PatternDocument doc, int pieceId)
    {
        doc.PieceOf(pieceId);
        var linear = doc.PoseOf(pieceId) with { T = Vec2.Zero };
        if (linear.NearlyEquals(Affine2.Identity, 1e-9)) throw new ArgumentException("La pieza ya está como cuando se creó.");
        var back = linear.Inverse();
        return PieceMoves.Transform("Volver a la posición de partida", pieceId, d =>
        {
            var center = PieceMoves.Center(d, pieceId);
            // Al enderezarla cambia el rectángulo que ocupa: se deja su centro donde estaba.
            var turned = d.PieceSewLine(d.PieceOf(pieceId)).Select(back.Apply).ToArray();
            var middle = new Vec2((turned.Min(p => p.X) + turned.Max(p => p.X)) / 2, (turned.Min(p => p.Y) + turned.Max(p => p.Y)) / 2);
            return Of(back with { T = center - middle });
        });
    }

    /// <summary>Línea del contorno y distancia desde su inicio del sitio más cercano a un punto.</summary>
    public static (int LineId, double Along) EdgeAt(PatternDocument doc, PieceEntity piece, Vec2 at)
    {
        var best = piece.Edges.Select(e => (e.LineId, Hit: Polyline.Closest(doc.LinePolyline(doc.LineOf(e.LineId)), at))).MinBy(x => x.Hit.Distance);
        return (best.LineId, best.Hit.Along);
    }

    // ---------- Posiciones guardadas ----------

    /// <summary>Guarda dónde están esas piezas. Sin nombre, el primer número libre; con uno que ya existe, lo cambia.</summary>
    public static ICommand SavePosition(PatternDocument doc, string? name, IReadOnlyList<int> pieceIds)
    {
        if (pieceIds.Count == 0) throw new ArgumentException("No hay ninguna pieza que guardar.");
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) name = Enumerable.Range(1, 1000).Select(n => n.ToString()).First(n => doc.Positions.All(p => p.Name != n));
        if (name.Length > SavedPosition.MaxName) throw new ArgumentException($"El nombre puede tener como mucho {SavedPosition.MaxName} letras.");
        var saved = new SavedPosition(name, pieceIds.Distinct().ToDictionary(id => doc.PieceOf(id).Id, doc.PoseOf));
        var index = doc.Positions.ToList().FindIndex(p => p.Name == name);
        return new SetPositionsCommand("Guardar posición", index < 0 ? [.. doc.Positions, saved] : [.. doc.Positions.Select((p, i) => i == index ? saved : p)]);
    }

    private static SavedPosition Named(PatternDocument doc, string name) =>
        doc.Positions.FirstOrDefault(p => p.Name == name) ?? throw new ArgumentException("No hay ninguna posición guardada con ese nombre.");

    /// <summary>Lleva las piezas (todas las de la posición, o solo esas) adonde estaban al guardarla.</summary>
    public static ICommand UsePosition(PatternDocument doc, string name, IReadOnlyList<int>? pieceIds)
    {
        var saved = Named(doc, name);
        var moves = saved.Poses.Where(p => doc.FindPiece(p.Key) is not null && (pieceIds is null || pieceIds.Contains(p.Key)))
            .Select(p => (p.Key, Move: doc.PoseOf(p.Key).Inverse().Then(p.Value))).ToArray();
        if (moves.Length == 0) throw new ArgumentException($"La posición «{name}» no tiene ninguna de esas piezas.");
        moves = moves.Where(m => !m.Move.NearlyEquals(Affine2.Identity, 1e-7)).ToArray();
        if (moves.Length == 0) throw new ArgumentException("Las piezas ya están en esa posición.");
        return new SequenceCommand("Usar posición", [.. moves.Select<(int Id, Affine2 Move), Func<PatternDocument, ICommand>>(m => _ => PieceMoves.Transform("Usar posición", m.Id, _ => Of(m.Move)))]);
    }

    /// <summary>Quita la posición entera, o solo esas piezas de ella.</summary>
    public static ICommand RemovePosition(PatternDocument doc, string name, IReadOnlyList<int>? pieceIds)
    {
        var saved = Named(doc, name);
        var left = pieceIds is null ? [] : saved.Poses.Where(p => !pieceIds.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        return new SetPositionsCommand("Quitar posición", left.Count == 0
            ? [.. doc.Positions.Where(p => p.Name != name)]
            : [.. doc.Positions.Select(p => p.Name == name ? p with { Poses = left } : p)]);
    }
}
