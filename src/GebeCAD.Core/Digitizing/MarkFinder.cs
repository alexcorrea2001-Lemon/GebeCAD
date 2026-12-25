using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Rayitas a lápiz o a boli que entran a escuadra desde el borde del papel y se quedan en el margen, sueltas o rematadas en T (1.1.0): suelen
/// marcar un piquete que no se ha cortado. Solo se proponen.
/// </summary>
internal static class MarkFinder
{
    private const double AlongMm = 0.5, DeepMm = 0.4;

    /// <summary>Dónde está cada una, en el borde. <paramref name="margins"/>: el margen de cada lado (la costura no es una rayita).</summary>
    public static IReadOnlyList<Vec2> Of(PhotoImage photo, PhotoPlane plane, IReadOnlyList<TracedSide> sides, IReadOnlyList<double> margins)
    {
        var margin = margins.Order().ElementAt(margins.Count / 2);
        if (margin < 6) return [];
        var inward = Polygon.SignedArea([.. sides.SelectMany(s => s.Path.Skip(1))]) > 0 ? 1.0 : -1.0;
        // Todo el borde seguido: una rayita puede caer justo en un quiebro suave.
        Vec2[] ring = PaperFinder.Even([.. sides.SelectMany(s => s.Path.SkipLast(1))], AlongMm);
        var n = ring.Length;
        const int air = 5; // 2,5 mm a cada lado: el blanco del papel ahí
        Vec2 At(int s) => ring[((s % n) + n) % n];
        // Lo que hay hasta la esquina de verdad más cercana: junto a ella, la costura del otro lado suele seguir hasta el borde.
        var tips = sides.Select((side, i) => (At: side.Path[0], Turn: Turn(sides[(i + sides.Count - 1) % sides.Count].Path, side.Path))).Where(t => t.Turn > 25).Select(t => t.At).ToArray();
        // Hasta un poco más allá de la costura, para saber si la raya sigue por dentro de la pieza.
        var rows = (int)((margin + 9) / DeepMm);
        var light = new double[n, rows];
        for (var s = 0; s < n; s++)
        {
            var way = (At(s + 10) - At(s - 10)).Normalized();
            var normal = new Vec2(-way.Y, way.X) * inward;
            for (var r = 0; r < rows; r++)
            {
                var q = photo.FromOriginal(plane.ToPixel(ring[s] + (normal * (r * DeepMm))));
                light[s, r] = photo.At(q.X, q.Y);
            }
        }
        // Lo oscuro que es cada sitio frente al papel de sus dos lados, a lo largo del borde (rayas que entran) o hacia dentro (rayas a la par).
        double Light(int s, int r) => light[((s % n) + n) % n, r];
        double Entering(int s, int r) => Math.Clamp(Math.Min(Light(s - air, r), Light(s + air, r)) - Math.Min(Light(s, r), Math.Min(Light(s - 1, r), Light(s + 1, r))), 0, 60);
        double Beside(int s, int r) => r < 5 || r >= rows - 5 ? 0 : Math.Clamp(Math.Min(Light(s, r - 5), Light(s, r + 5)) - Light(s, r), 0, 60);
        double Mean(int s, double fromMm, double toMm)
        {
            var (a, b, sum) = ((int)(fromMm / DeepMm), Math.Min(rows - 1, (int)(toMm / DeepMm)), 0.0);
            for (var r = a; r <= b; r++) sum += Entering(s, r);
            return b < a ? 0 : sum / (b - a + 1);
        }

        var score = new double[n];
        for (var s = 0; s < n; s++)
        {
            // Lo que se ve del trazo: entra casi desde el borde y mide al menos 3 mm.
            var (run, best, start) = (0, 0, 0);
            for (var r = 2; r < (margin - 1.5) / DeepMm; r++)
            {
                run = Entering(s, r) > 8 ? run + 1 : 0;
                if (run > best) (best, start) = (run, r - run + 1);
            }
            if (best * DeepMm < 2.8 || start * DeepMm > 3.2) continue;
            var (stroke, inside) = (Mean(s, start * DeepMm, (start + best) * DeepMm), Mean(s, margin + 2, margin + 8));
            // El remate en T: a la par del borde, a los dos lados del trazo y sin llegar a la costura.
            var bar = 0.0;
            for (var r = (int)(2.4 / DeepMm); r < (margin - 1.8) / DeepMm; r++)
            {
                double Arm(int side) => Enumerable.Range(2, 2).Min(k => Enumerable.Range(-1, 3).Max(d => Beside(s + (side * k), r + d)));
                bar = Math.Max(bar, Math.Min(Arm(-1), Arm(1)));
            }
            // Una raya que sigue por dentro es del dibujo (el doblez del bajo, la cintura), salvo que lleve su remate. Sin él, tiene que verse bien.
            var corner = tips.Length == 0 ? double.MaxValue : tips.Min(t => t.DistanceTo(ring[s]));
            if (corner < 3) continue;
            var ends = stroke > 2.6 * inside && stroke > (corner < 1.5 * margin ? 47 : 24);
            var barred = bar > 14 && stroke > 13;
            if ((ends && !FollowsSeam(sides, margins, ring[s])) || barred) score[s] = stroke + bar;
        }
        var found = new List<Vec2>();
        for (var s = 0; s < n; s++)
        {
            if (score[s] <= 0) continue;
            var top = true;
            for (var d = 1; d <= 8 && top; d++) top = score[(s - d + n) % n] < score[s] && score[(s + d) % n] <= score[s];
            if (top) found.Add(ring[s]);
        }
        return found;
    }

    /// <summary>
    /// La costura de un lado, alargada, llega hasta el borde del de al lado: ahí va siempre a su margen del suyo, y no es un piquete.
    /// </summary>
    public static bool FollowsSeam(IReadOnlyList<TracedSide> sides, IReadOnlyList<double> margins, Vec2 at)
    {
        var own = Enumerable.Range(0, sides.Count).MinBy(i => Polyline.Closest(sides[i].Path, at).Distance);
        var (path, along) = (sides[own].Path, Polyline.Closest(sides[own].Path, at).Along);
        var way = (Polyline.AtDistance(path, Math.Min(Polyline.Length(path), along + 5)).Point - Polyline.AtDistance(path, Math.Max(0, along - 5)).Point).Normalized();
        var normal = new Vec2(-way.Y, way.X) * (Polygon.SignedArea([.. sides.SelectMany(s => s.Path.Skip(1))]) > 0 ? 1.0 : -1.0);
        return Enumerable.Range(0, sides.Count).Any(i => i != own && margins[i] > 3
            && new[] { 1.5, margins[own] * 0.7 }.All(deep => Math.Abs(Polyline.Closest(sides[i].Path, at + (normal * deep)).Distance - margins[i]) < 1.8));
    }

    /// <summary>Los grados que gira el borde de un lado al siguiente, sin contar la punta.</summary>
    private static double Turn(IReadOnlyList<Vec2> before, IReadOnlyList<Vec2> after)
    {
        var (a, b) = (Polyline.Length(before), Polyline.Length(after));
        var (u, v) = (before[^1] - Polyline.AtDistance(before, Math.Max(0, a - 12)).Point, Polyline.AtDistance(after, Math.Min(b, 12)).Point - after[0]);
        return Math.Abs(Math.Atan2(u.Cross(v), u.Dot(v))) * 180 / Math.PI;
    }
}
