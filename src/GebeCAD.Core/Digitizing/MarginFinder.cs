using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Digitizing;

/// <summary>
/// Mide el margen de costura de cada lado por la raya de lápiz que va paralela al borde (0.50). Una raya sola casi no se ve, pero sumando lo
/// oscuro a lo largo de todo el lado destaca.
/// </summary>
public static class MarginFinder
{
    private const double NearestMm = 4;
    private const double FarthestMm = 45;
    private const double StepMm = 0.25;

    /// <summary>El margen de cada lado en mm (al medio milímetro), o null si no se ve ninguna raya paralela.</summary>
    public static IReadOnlyList<double?> Of(PhotoImage photo, PhotoPlane plane, IReadOnlyList<TracedSide> sides)
    {
        var inward = Polygon.SignedArea([.. sides.SelectMany(s => s.Path.Skip(1))]) > 0 ? 1.0 : -1.0;
        return [.. sides.Select(s => Find(photo, plane, s.Path, inward))];
    }

    /// <summary>
    /// El margen que se propone para cada lado: el papel se corta a mano y baila un milímetro, así que los que se parecen al más repetido
    /// se quedan con él, igual que los que no tienen raya. Null si en ningún lado se ve ninguna.
    /// </summary>
    public static IReadOnlyList<double>? Proposed(IReadOnlyList<double?> found)
    {
        var known = found.OfType<double>().ToArray();
        if (known.Length == 0) return null;
        const double alike = 1.6;
        var most = known.Select(k => known.Where(o => Math.Abs(o - k) <= alike).ToArray()).MaxBy(g => g.Length)!.Order().ToArray();
        var common = Usual((most[(most.Length - 1) / 2] + most[most.Length / 2]) / 2);
        return [.. found.Select(f => f is { } m && Math.Abs(m - common) > alike ? Usual(m) : common)];

        // Los márgenes van de medio en medio centímetro casi siempre; si no, al milímetro.
        static double Usual(double mm) => Math.Round(mm / 5) * 5 is var five && Math.Abs(five - mm) <= 1 ? five : Math.Round(mm);
    }

    private static double? Find(PhotoImage photo, PhotoPlane plane, IReadOnlyList<Vec2> path, double inward)
    {
        var length = Polyline.Length(path);
        // En las puntas se mezclan las rayas de los lados de al lado.
        var margin = Math.Min(28, length * 0.28);
        var columns = (int)((length - (2 * margin)) / 0.8);
        if (columns < 15) return null;
        var rows = (int)((FarthestMm - NearestMm) / StepMm) + 1;
        var dark = new double[rows];
        var seen = new int[rows];
        const int air = 10; // 2,5 mm a cada lado: con eso se sabe el blanco del papel en ese sitio
        for (var c = 0; c < columns; c++)
        {
            var (at, way) = Polyline.AtDistance(path, margin + (c * 0.8));
            var normal = new Vec2(-way.Y, way.X) * inward;
            var light = new double[rows + (2 * air)];
            for (var r = 0; r < light.Length; r++)
            {
                var p = photo.FromOriginal(plane.ToPixel(at + (normal * (NearestMm + ((r - air) * StepMm)))));
                light[r] = photo.At(p.X, p.Y);
            }
            for (var r = 0; r < rows; r++)
            {
                var here = Math.Min(light[r + air], Math.Min(light[r + air - 1], light[r + air + 1]));
                var white = Math.Min((light[r] + light[r + 1] + light[r + 2] + light[r + 3]) / 4, (light[r + (2 * air)] + light[r + (2 * air) - 1] + light[r + (2 * air) - 2] + light[r + (2 * air) - 3]) / 4);
                var drop = white - here;
                dark[r] += Math.Clamp(drop, 0, 25);
                if (drop > 5) seen[r]++;
            }
        }
        for (var r = 0; r < rows; r++) dark[r] /= columns;
        var usual = dark.Order().ElementAt(rows / 2);
        // La primera raya desde el borde que se ve casi todo el lado; si no hay, la que mejor se vea.
        int? best = null;
        for (var r = 1; r < rows - 1; r++)
        {
            if (dark[r] < dark[r - 1] || dark[r] < dark[r + 1] || seen[r] < 0.5 * columns || dark[r] < (2 * usual) + 2.5) continue;
            best = r;
            break;
        }
        if (best is not { } row) return null;
        var (sum, weight) = (0.0, 0.0);
        for (var r = Math.Max(0, row - 3); r <= Math.Min(rows - 1, row + 3); r++)
        {
            var w = Math.Max(0, dark[r] - usual);
            (sum, weight) = (sum + (w * r), weight + w);
        }
        return Math.Round((NearestMm + (sum / weight * StepMm)) * 2) / 2;
    }
}
