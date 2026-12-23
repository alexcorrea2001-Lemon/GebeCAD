using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>Borde limpio: los piquetes cortados en el papel y los sitios donde se ha quitado un bulto que no era de la pieza.</summary>
public sealed record CleanOutline(IReadOnlyList<Vec2> Outline, IReadOnlyList<Vec2> Notches, IReadOnlyList<Vec2> Smoothed);

/// <summary>
/// Quita del borde de una pieza lo que interrumpe un lado que por lo demás sigue igual: un corte estrecho hacia dentro es un piquete; lo
/// demás, un reflejo o un trocito de celo.
/// </summary>
public static class OutlineCleaner
{
    /// <summary>Por encima de esto ya es de la pieza (una pestaña, un escalón).</summary>
    private const double TallestMm = 6;

    private const double NotchOpeningMm = 9;

    public static CleanOutline Clean(IReadOnlyList<Vec2> outline)
    {
        var ring = PaperFinder.Even(outline, 0.5);
        var n = ring.Length;
        var inward = Polygon.SignedArea(ring) > 0 ? 1 : -1;
        var (notches, smoothed) = (new List<Vec2>(), new List<Vec2>());
        foreach (var length in new[] { 5, 7, 9, 12, 16, 21, 28, 36, 46 })
        {
            const int side = 24; // 12 mm a cada lado, que tienen que seguir la misma recta
            var span = length * 2;
            if (span + (4 * side) > n) break;
            for (var i = 0; i < n; i++)
            {
                Vec2 At(int k) => ring[(i + k + n) % n];
                var (a, b) = (At(0), At(span));
                var chord = b - a;
                if (chord.Length < length * 0.5) continue;
                var d = chord.Normalized();
                double Off(Vec2 p) => d.Cross(p - a);
                if (Math.Abs(Off(At(-side))) > 0.6 || Math.Abs(Off(At(-side / 2))) > 0.45 || Math.Abs(Off(At(span + side))) > 0.6 || Math.Abs(Off(At(span + (side / 2)))) > 0.45) continue;
                if (d.Dot(a - At(-side)) < side * 0.45 || d.Dot(At(span + side) - b) < side * 0.45) continue;
                var (deep, tip) = (0.0, 0);
                for (var k = 1; k < span; k++) if (Math.Abs(Off(At(k))) > Math.Abs(deep)) (deep, tip) = (Off(At(k)), k);
                if (Math.Abs(deep) is < 0.9 or > TallestMm + 6 || (Math.Abs(deep) > TallestMm && chord.Length > NotchOpeningMm)) continue;
                var place = a + (d * d.Dot(At(tip) - a));
                if (deep * inward >= 1.8 && chord.Length <= NotchOpeningMm) notches.Add(place);
                else if (Math.Abs(deep) >= 1.5) smoothed.Add((a + b) * 0.5);
                for (var k = 1; k < span; k++) ring[(i + k) % n] = a + (chord * ((double)k / span));
                i += span;
            }
        }
        return new CleanOutline(ring, notches, smoothed);
    }
}
