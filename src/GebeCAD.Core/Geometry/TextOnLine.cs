namespace GebeCAD.Core.Geometry;

/// <summary>Letras puestas una a una por una línea (0.54).</summary>
public static class TextOnLine
{
    /// <summary>
    /// Centro y giro de cada letra. El texto va centrado en <paramref name="at"/> (0 = principio de la línea, 1 = final), se lee de izquierda a derecha (o
    /// de abajo arriba) vaya como vaya la línea, y se separa de ella <paramref name="gap"/> hacia el lado que diga <paramref name="side"/>: 1, a la
    /// izquierda de la línea según se recorre; −1, a la derecha. Si no cabe, las letras se juntan lo justo.
    /// </summary>
    public static IReadOnlyList<(Vec2 At, double AngleDeg)> Place(IReadOnlyList<Vec2> line, IReadOnlyList<double> widths, double height, double at, double gap, int side)
    {
        var length = Polyline.Length(line);
        var total = widths.Sum();
        if (widths.Count == 0 || length < 1e-6 || total <= 0) return [];
        var squeeze = Math.Min(1, length / total);
        var half = total * squeeze / 2;
        var middle = Math.Clamp(at * length, half, length - half);
        // Hacia dónde se lee: como va la línea por el centro del texto, o al revés si así quedaría boca abajo.
        var heading = Polyline.AtDistance(line, middle).Tangent;
        var forward = heading.X > 1e-6 || (Math.Abs(heading.X) <= 1e-6 && heading.Y > 0);
        var walked = 0.0;
        var result = new List<(Vec2, double)>(widths.Count);
        foreach (var width in widths)
        {
            var along = middle + (forward ? 1 : -1) * (walked + width * squeeze / 2 - half);
            var (point, tangent) = Polyline.AtDistance(line, Math.Clamp(along, 0, length));
            var u = tangent.Normalized();
            var reading = forward ? u : u * -1;
            result.Add((point + new Vec2(-u.Y, u.X) * (side * (gap + height / 2)), Math.Atan2(reading.Y, reading.X) * 180 / Math.PI));
            walked += width * squeeze;
        }
        return result;
    }
}
