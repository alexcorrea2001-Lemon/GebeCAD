using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Output;

/// <summary>
/// Coloca rectángulos en un papel de un ancho dado para gastar el menor largo posible (0.41). El papel corre hacia +X; el ancho es Y. Cada uno va en
/// el hueco que lo deja más atrás, empezando por los más largos.
/// </summary>
public static class PaperLayout
{
    /// <summary>Un rectángulo colocado: su esquina de abajo a la izquierda y si va girado 90°.</summary>
    public readonly record struct Place(Vec2 At, bool Turned);

    public static IReadOnlyList<Place> Arrange(IReadOnlyList<Vec2> sizes, double paperWidthMm, double gapMm, PlotTurn turn)
    {
        if (turn != PlotTurn.LessPaper) return Pack(sizes, paperWidthMm, gapMm, _ => turn == PlotTurn.Quarter).Places;
        bool Fits(double across) => across <= paperWidthMm + 1e-6;
        // Tres intentos: todas como están, todas giradas, y cada una como quede más atrás. Una que solo cabe de una manera va siempre así,
        // y la que no cabe de ninguna, con su lado estrecho a lo ancho: es el papel que haría falta.
        bool? Forced(int i) => (Fits(sizes[i].Y), Fits(sizes[i].X)) switch { (true, false) => false, (false, true) => true, (false, false) => sizes[i].X < sizes[i].Y, _ => null };
        return new Func<int, bool?>[] { i => Forced(i) ?? false, i => Forced(i) ?? true, Forced }
            .Select(how => Pack(sizes, paperWidthMm, gapMm, how)).MinBy(r => Math.Round(r.Length, 3)).Places;
    }

    private static (IReadOnlyList<Place> Places, double Length) Pack(IReadOnlyList<Vec2> sizes, double paper, double gap, Func<int, bool?> turned)
    {
        // Contorno de lo ya colocado: hasta dónde llega (X) en cada franja del ancho (Y).
        var front = new List<(double From, double To, double X)> { (0, double.PositiveInfinity, 0) };
        var places = new Place[sizes.Count];
        var length = 0.0;
        foreach (var i in Enumerable.Range(0, sizes.Count).OrderByDescending(i => Math.Max(sizes[i].X, sizes[i].Y)).ThenByDescending(i => Math.Min(sizes[i].X, sizes[i].Y)).ThenBy(i => i))
        {
            (double End, double X, double Y, bool Turned)? best = null;
            foreach (var t in turned(i) is bool fixedTurn ? [fixedTurn] : new[] { false, true })
            {
                var (w, h) = t ? (sizes[i].Y, sizes[i].X) : (sizes[i].X, sizes[i].Y);
                foreach (var y in front.Select(f => f.From).Concat(front.Where(f => !double.IsInfinity(f.To)).Select(f => f.To - gap - h)).Where(y => y >= -1e-9).Distinct())
                {
                    if (y > 1e-9 && y + h > paper + 1e-6) continue; // la que no cabe de ancho va sola, desde el borde
                    var x = front.Where(f => f.From < y + h + gap - 1e-9 && f.To > y + 1e-9).Max(f => f.X);
                    var candidate = (End: x + w, X: x, Y: Math.Max(0, y), Turned: t);
                    if (best is not { } b || candidate.End < b.End - 1e-6 || (candidate.End < b.End + 1e-6 && candidate.Y < b.Y - 1e-6)) best = candidate;
                }
            }
            var (end, bx, by, turn) = best!.Value;
            places[i] = new Place(new Vec2(bx, by), turn);
            length = Math.Max(length, end);
            Raise(front, by, by + (turn ? sizes[i].X : sizes[i].Y) + gap, end + gap);
        }
        return (places, length);
    }

    private static void Raise(List<(double From, double To, double X)> front, double from, double to, double x)
    {
        var next = new List<(double From, double To, double X)>();
        foreach (var f in front)
        {
            if (f.From < from) next.Add((f.From, Math.Min(f.To, from), f.X));
            if (f.To > to) next.Add((Math.Max(f.From, to), f.To, f.X));
        }
        next.Add((from, to, x));
        next.RemoveAll(f => f.To - f.From < 1e-9);
        next.Sort((a, b) => a.From.CompareTo(b.From));
        front.Clear();
        front.AddRange(next);
    }
}
