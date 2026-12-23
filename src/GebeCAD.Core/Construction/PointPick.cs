using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>
/// Formas de situar el siguiente punto (0.28, menú del botón derecho): en medio de una línea, en una de sus marcas,
/// en un cruce, por la perpendicular o la tangente, o a una distancia de otro punto o de un piquete.
/// </summary>
public static class PointPick
{
    public static Vec2 Midpoint(PatternDocument doc, LineEntity line)
    {
        var poly = doc.LinePolyline(line);
        return Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point;
    }

    /// <summary>La marca más cercana al ratón de las que dividen la línea en <paramref name="parts"/> partes iguales.</summary>
    public static Vec2 NearestDivision(PatternDocument doc, LineEntity line, Vec2 near, int parts)
    {
        if (parts is < 2 or > 100) throw new ArgumentException("Escribe en cuántas partes se divide la línea: entre 2 y 100.");
        var poly = doc.LinePolyline(line);
        return Mark(poly, near, Polyline.Length(poly) / parts, parts - 1);
    }

    /// <summary>La marca más cercana al ratón, con una marca cada <paramref name="stepMm"/> desde el inicio de la línea.</summary>
    public static Vec2 NearestStep(PatternDocument doc, LineEntity line, Vec2 near, double stepMm)
    {
        if (!double.IsFinite(stepMm) || stepMm <= 0) throw new ArgumentException("Escribe una distancia mayor que 0.");
        var poly = doc.LinePolyline(line);
        var count = Math.Floor(Polyline.Length(poly) / stepMm + 1e-9);
        if (count < 1) throw new ArgumentException("Esa distancia es más larga que la línea.");
        return Mark(poly, near, stepMm, count);
    }

    private static Vec2 Mark(IReadOnlyList<Vec2> poly, Vec2 near, double step, double last)
    {
        var k = Math.Clamp(Math.Round(Polyline.Closest(poly, near).Along / step), 1, last);
        return Polyline.AtDistance(poly, k * step).Point;
    }

    /// <summary>El cruce de dos líneas más cercano al ratón, o null si no hay ninguno a menos de <paramref name="maxMm"/>.</summary>
    public static Vec2? NearestIntersection(PatternDocument doc, Vec2 near, double maxMm)
    {
        var hidden = doc.UntouchableGeometry().Lines;
        // Solo pueden cruzarse cerca del ratón las líneas que pasan cerca de él.
        var close = doc.Lines.Where(l => !hidden.Contains(l.Id)).Select(l => doc.LinePolyline(l))
            .Where(p => Polyline.Closest(p, near).Distance <= maxMm).ToArray();
        Vec2? best = null;
        for (var i = 0; i < close.Length; i++)
            for (var j = i + 1; j < close.Length; j++)
                foreach (var p in Polyline.Intersections(close[i], close[j]))
                    if (p.DistanceTo(near) <= (best is { } b ? b.DistanceTo(near) : maxMm)) best = p;
        return best;
    }

    /// <summary>El ratón llevado a la perpendicular a la línea que sale de <paramref name="from"/>.</summary>
    public static Vec2 OnPerpendicular(PatternDocument doc, LineEntity line, Vec2 from, Vec2 mouse)
    {
        var t = TangentAt(doc, line, from);
        return Along(from, new Vec2(-t.Y, t.X), mouse);
    }

    /// <summary>El ratón llevado a la recta que sigue la dirección de la línea en <paramref name="from"/>.</summary>
    public static Vec2 OnTangent(PatternDocument doc, LineEntity line, Vec2 from, Vec2 mouse) =>
        Along(from, TangentAt(doc, line, from), mouse);

    private static Vec2 TangentAt(PatternDocument doc, LineEntity line, Vec2 at)
    {
        var poly = doc.LinePolyline(line);
        return Polyline.AtDistance(poly, Polyline.Closest(poly, at).Along).Tangent.Normalized();
    }

    /// <summary>Proyección de <paramref name="p"/> en la recta que pasa por <paramref name="from"/> con esa dirección.</summary>
    internal static Vec2 Along(Vec2 from, Vec2 dir, Vec2 p) => from + dir * (p - from).Dot(dir);

    /// <summary>Sitio de la línea a <paramref name="mm"/> de la referencia (medidos por la línea), hacia el lado del ratón.</summary>
    public static Vec2 AtDistance(PatternDocument doc, LineEntity line, Vec2 reference, double mm, Vec2 side)
    {
        if (!double.IsFinite(mm) || mm < 0) throw new ArgumentException("Escribe una distancia de 0 o más.");
        var poly = doc.LinePolyline(line);
        var from = Polyline.Closest(poly, reference).Along;
        var target = Polyline.Closest(poly, side).Along >= from ? from + mm : from - mm;
        if (target < -1e-6 || target > Polyline.Length(poly) + 1e-6) throw new ArgumentException("A esa distancia se sale de la línea por ese lado.");
        return Polyline.AtDistance(poly, Math.Clamp(target, 0, Polyline.Length(poly))).Point;
    }

    /// <summary>Sitio de la línea bajo el ratón; si hay un punto o un piquete de esa línea a menos de <paramref name="maxMm"/>, ese.</summary>
    public static Vec2 Reference(PatternDocument doc, LineEntity line, Vec2 near, double maxMm)
    {
        var poly = doc.LinePolyline(line);
        var on = Polyline.Closest(poly, near).Point;
        var marks = doc.Points.Select(p => p.Position).Where(p => Polyline.Closest(poly, p).Distance <= LineEdits.SameSpotMm)
            .Concat(doc.Pieces.SelectMany(p => p.Notches).Where(n => n.LineId == line.Id).Select(n => Polyline.AtDistance(poly, n.AlongMm).Point))
            .Where(p => p.DistanceTo(on) <= maxMm).ToArray();
        return marks.Length == 0 ? on : marks.MinBy(p => p.DistanceTo(on));
    }
}
