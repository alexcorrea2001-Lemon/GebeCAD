using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Cuáles de los dos extremos del tramo llevan también marca.</summary>
public enum SpreadEnds { None, Both, First, Last }

/// <summary>Qué se pone en cada sitio.</summary>
public enum SpreadKind { Notch, Mark, Drill, Point }

/// <summary>Varios puntos, X, piquetes o taladros de una vez (0.29): repartidos por igual o cada cierta distancia.</summary>
public static class Spread
{
    public const int MaxCount = 200;

    /// <summary>
    /// Distancias entre <paramref name="from"/> y <paramref name="to"/>: <paramref name="count"/> sitios repartidos por igual,
    /// o uno cada <paramref name="stepMm"/> desde el principio. Los extremos se añaden aparte.
    /// </summary>
    public static double[] Positions(double from, double to, SpreadEnds ends, int? count, double? stepMm)
    {
        var length = to - from;
        if (!double.IsFinite(length) || length <= LineEdits.SameSpotMm) throw new ArgumentException("El tramo no tiene largo: separa el principio y el final.");
        var list = new List<double>();
        if (stepMm is double step)
        {
            if (!double.IsFinite(step) || step <= 0) throw new ArgumentException("Escribe una distancia mayor que 0.");
            if (length / step > MaxCount) throw new ArgumentException($"Saldrían más de {MaxCount}: escribe una distancia mayor.");
            for (var k = 1; k * step < length - LineEdits.SameSpotMm; k++) list.Add(from + k * step);
        }
        else if (count is int n)
        {
            if (n is < 1 or > MaxCount) throw new ArgumentException($"Escribe cuántos: entre 1 y {MaxCount}.");
            for (var k = 1; k <= n; k++) list.Add(from + length * k / (n + 1));
        }
        else throw new ArgumentException("Escribe cuántos, o la distancia entre ellos.");
        if (ends is SpreadEnds.Both or SpreadEnds.First) list.Insert(0, from);
        if (ends is SpreadEnds.Both or SpreadEnds.Last) list.Add(to);
        if (list.Count == 0) throw new ArgumentException("Con esa distancia no cabe ninguno en el tramo.");
        return [.. list];
    }

    /// <summary>Pone las marcas en esos sitios de la línea. Donde ya hay un piquete no pone otro.</summary>
    public static ICommand OnLine(PatternDocument doc, int lineId, SpreadKind kind, IReadOnlyList<double> alongs, int notchType, double drillMm = 3, int? pieceId = null)
    {
        var poly = doc.LinePolyline(doc.LineOf(lineId));
        var at = alongs.Select(a => Polyline.AtDistance(poly, a).Point).ToArray();
        switch (kind)
        {
            case SpreadKind.Mark:
                return new SequenceCommand("Marcar puntos", at.Select(p => (Func<PatternDocument, ICommand>)(_ => new AddMarkCommand(p))).ToArray());
            case SpreadKind.Point:
                return new SequenceCommand("Repartir puntos", at.Select(p => (Func<PatternDocument, ICommand>)(_ => new AddPointCommand(p))).ToArray());
            case SpreadKind.Drill:
                return DrillsAt(doc, at, drillMm);
        }
        var owners = doc.PiecesOnTable.Where(p => p.UsesLine(lineId)).ToArray();
        var piece = owners.FirstOrDefault(p => p.Id == pieceId) ?? owners.FirstOrDefault()
            ?? throw new ArgumentException("Los piquetes van en el contorno de una pieza: elige una línea del contorno.");
        var taken = piece.Notches.Where(n => doc.FindLine(n.LineId) is not null)
            .Select(n => Polyline.AtDistance(doc.LinePolyline(doc.LineOf(n.LineId)), n.AlongMm).Point).ToArray();
        var free = alongs.Where((_, i) => taken.All(t => t.DistanceTo(at[i]) >= 0.5)).ToArray();
        if (free.Length == 0) throw new ArgumentException("Ya hay un piquete en todos esos sitios.");
        return new SequenceCommand("Repartir piquetes", free.Select(a => (Func<PatternDocument, ICommand>)(_ => new AddNotchCommand(piece.Id, lineId, a, false, notchType))).ToArray());
    }

    /// <summary>Fila de taladros en línea recta entre dos sitios. Los que caen fuera de una pieza no se ponen.</summary>
    public static ICommand Drills(PatternDocument doc, Vec2 start, Vec2 end, SpreadEnds ends, int? count, double? stepMm, double diameterMm)
    {
        var length = start.DistanceTo(end);
        var u = (end - start).Normalized();
        return DrillsAt(doc, Positions(0, length, ends, count, stepMm).Select(a => start + u * a).ToArray(), diameterMm);
    }

    private static SequenceCommand DrillsAt(PatternDocument doc, IReadOnlyList<Vec2> at, double diameterMm)
    {
        var pieces = doc.PiecesOnTable.Reverse().Select(p => (p.Id, p.Drills, Sew: doc.PieceSewLine(p))).ToArray();
        var steps = new List<Func<PatternDocument, ICommand>>();
        foreach (var p in at)
        {
            var owner = pieces.FirstOrDefault(x => Polygon.Contains(x.Sew, p));
            if (owner.Sew is null || owner.Drills.Any(d => d.Position.DistanceTo(p) < 0.5)) continue;
            steps.Add(_ => new AddDrillCommand(owner.Id, p, diameterMm));
        }
        if (steps.Count == 0) throw new ArgumentException("Ninguno cae en un sitio libre dentro de una pieza.");
        return new SequenceCommand("Fila de taladros", [.. steps]);
    }
}
