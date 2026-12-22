using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.View;

/// <summary>
/// Una línea del patrón pasada a la pantalla sin los puntos que no se notan (0.37.2): en una curva vista de lejos hay muchos por píxel, y trazarlos
/// todos es lo que más tarda. Las esquinas y las puntas se quedan siempre.
/// </summary>
public static class ScreenPath
{
    /// <summary>Más juntos que esto (píxeles) y sin cambiar casi de dirección, sobra.</summary>
    private const double NearPx = 3;

    /// <summary>Coseno del giro a partir del que un punto cuenta como esquina (unos 8°).</summary>
    private const double Straight = 0.99;

    public static List<Vec2> Of(IReadOnlyList<Vec2> world, ViewTransform view)
    {
        var path = new List<Vec2>(Math.Min(world.Count, 256));
        if (world.Count == 0) return path;
        var last = view.WorldToScreen(world[0]);
        path.Add(last);
        if (world.Count == 1) return path;
        var next = view.WorldToScreen(world[1]);
        for (var i = 1; i < world.Count - 1; i++)
        {
            var at = next;
            next = view.WorldToScreen(world[i + 1]);
            var (into, outof) = (at - last, next - at);
            var (a, b) = (into.Length, outof.Length);
            if (a < NearPx && (a < 0.05 || b < 0.05 || into.Dot(outof) > Straight * a * b)) continue;
            path.Add(at);
            last = at;
        }
        path.Add(next);
        return path;
    }
}
