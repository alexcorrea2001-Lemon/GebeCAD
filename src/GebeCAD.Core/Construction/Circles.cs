using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Cómo se marca el centro de un círculo.</summary>
public enum CircleCenter { None, Drill, Mark }

/// <summary>Círculos (0.30): dónde va el centro según lo que se conoce, y crearlos dentro de una pieza o como pieza nueva.</summary>
public static class Circles
{
    /// <summary>Radio de un círculo que mide eso de contorno.</summary>
    public static double RadiusOf(double circumferenceMm) => circumferenceMm / (2 * Math.PI);

    /// <summary>
    /// Crea el círculo. Como pieza nueva, o como línea interna de la pieza donde cae su centro (fuera de las piezas, líneas
    /// sueltas).
    /// </summary>
    public static ICommand Create(PatternDocument doc, Vec2 center, double radiusMm, bool asPiece, CircleCenter mark, double drillMm)
    {
        var circle = Construct.Circle(center, radiusMm);
        var steps = new List<Func<PatternDocument, ICommand>> { _ => circle };
        int? pieceId = doc.PiecesOnTable.FirstOrDefault(p => Polygon.Contains(doc.PieceSewLine(p), center))?.Id;
        CreatePieceCommand? create = null;
        if (asPiece)
            steps.Add(_ => create = new CreatePieceCommand(circle.CreatedLineIds, FreeName(doc)));
        else if (pieceId is int id)
            steps.Add(_ => new ApplyEditCommand("", d =>
            {
                var batch = new EditBatch();
                var p = d.PieceOf(id);
                batch.ReplacedPieces.Add(p.WithInternals([.. p.Internals, .. circle.CreatedLineIds.Select(l => new InternalLine(l, false))]));
                return batch;
            }));
        else if (mark == CircleCenter.Drill)
            throw new ArgumentException("Un taladro va siempre dentro de una pieza: haz el círculo como pieza, o marca el centro con una X.");
        if (mark == CircleCenter.Drill) steps.Add(_ => new AddDrillCommand(create?.CreatedId ?? pieceId!.Value, center, drillMm));
        if (mark == CircleCenter.Mark) steps.Add(_ => new AddMarkCommand(center));
        return steps.Count == 1 ? circle : new SequenceCommand("Círculo", [.. steps]);
    }

    private static string FreeName(PatternDocument doc)
    {
        for (var k = 1; ; k++)
        {
            var name = k == 1 ? "Círculo" : $"Círculo {k}";
            if (doc.Pieces.All(p => p.Name != name)) return name;
        }
    }

    /// <summary>Centro del círculo que pasa por tres puntos.</summary>
    public static Vec2 ThreePoints(Vec2 a, Vec2 b, Vec2 c)
    {
        var (u, v) = (b - a, c - a);
        var d = 2 * u.Cross(v);
        if (Math.Abs(d) < 1e-6 * Math.Max(u.Length * v.Length, 1e-6)) throw new ArgumentException("Los tres puntos están en línea: no hay círculo.");
        var (uu, vv) = (u.Dot(u), v.Dot(v));
        return a + new Vec2((v.Y * uu - u.Y * vv) / d, (u.X * vv - v.X * uu) / d);
    }

    /// <summary>
    /// Centro del círculo que pasa por dos puntos: en la recta que sale perpendicular de la mitad, donde marca el ratón o, con el
    /// radio escrito, hacia el lado del ratón.
    /// </summary>
    public static Vec2 TwoPoints(Vec2 a, Vec2 b, double? radiusMm, Vec2 mouse)
    {
        var chord = b - a;
        if (chord.Length <= LineEdits.SameSpotMm) throw new ArgumentException("Los dos puntos no pueden estar en el mismo sitio.");
        var middle = (a + b) * 0.5;
        var normal = new Vec2(-chord.Y, chord.X).Normalized();
        var side = (mouse - middle).Dot(normal);
        if (radiusMm is not double r) return middle + normal * side;
        if (r < chord.Length / 2 - 1e-9) throw new ArgumentException("Con ese radio el círculo no llega a los dos puntos: escribe uno mayor.");
        return middle + normal * (Math.Sqrt(Math.Max(r * r - chord.Dot(chord) / 4, 0)) * (side >= 0 ? 1 : -1));
    }

    /// <summary>Centro del círculo que toca la línea en ese sitio, por el lado del ratón.</summary>
    public static Vec2 TangentToLine(PatternDocument doc, LineEntity line, double alongMm, double radiusMm, Vec2 mouse)
    {
        Construct.CheckRadius(Vec2.Zero, radiusMm);
        var (at, tangent) = Polyline.AtDistance(doc.LinePolyline(line), alongMm);
        var normal = new Vec2(-tangent.Y, tangent.X);
        return at + normal * (radiusMm * ((mouse - at).Dot(normal) >= 0 ? 1 : -1));
    }

    /// <summary>Centro del círculo que toca las dos líneas: de los que hay, el más cercano al ratón.</summary>
    public static Vec2 TangentToTwo(PatternDocument doc, LineEntity a, LineEntity b, double radiusMm, Vec2 mouse)
    {
        if (a.Id == b.Id) throw new ArgumentException("Elige dos líneas distintas.");
        Construct.CheckRadius(Vec2.Zero, radiusMm);
        var (pa, pb) = (doc.LinePolyline(a), doc.LinePolyline(b));
        var centers = new List<Vec2>();
        foreach (var sa in new[] { radiusMm, -radiusMm })
        foreach (var sb in new[] { radiusMm, -radiusMm })
            centers.AddRange(Polyline.Intersections(Polyline.Offset(pa, sa), Polyline.Offset(pb, sb))
                .Where(c => Math.Abs(Polyline.Closest(pa, c).Distance - radiusMm) < 0.05 && Math.Abs(Polyline.Closest(pb, c).Distance - radiusMm) < 0.05));
        return centers.Count == 0 ? throw new ArgumentException("No hay ningún círculo de ese radio que toque las dos líneas.") : centers.MinBy(c => c.DistanceTo(mouse));
    }
}

/// <summary>Perpendiculares (0.30): media o entera, desde un punto de fuera y entre dos puntos.</summary>
public static class Perpendiculars
{
    /// <summary>Desde un sitio de la línea, hacia el lado del ratón o, entera, lo mismo hacia los dos.</summary>
    public static AddGeometryCommand At(PatternDocument doc, LineEntity line, Vec2 at, int? existingPointId, double lengthMm, Vec2 sideHint, bool whole)
    {
        var half = Construct.Perpendicular(doc, line, at, existingPointId, lengthMm, sideHint);
        if (!whole) return half;
        var from = existingPointId is int id ? doc.PointOf(id).Position : half.NewPoints[0];
        var end = half.NewPoints[^1];
        return Straight((null, from * 2 - end), end, "Perpendicular");
    }

    /// <summary>Desde un punto hasta la línea, a escuadra con ella; entera, lo mismo por el otro lado.</summary>
    public static AddGeometryCommand From(PatternDocument doc, LineEntity line, (int? ExistingId, Vec2 Position) from, bool whole)
    {
        var poly = doc.LinePolyline(line);
        var (along, foot, distance) = Polyline.Closest(poly, from.Position);
        if (distance <= LineEdits.SameSpotMm) throw new ArgumentException("El punto está sobre la línea: elige «En un punto de la línea».");
        var tangent = Polyline.AtDistance(poly, along).Tangent;
        if (Math.Abs(tangent.Dot((from.Position - foot).Normalized())) > 0.02)
            throw new ArgumentException("Desde ese punto, la perpendicular no cae dentro de la línea.");
        return Straight(from, whole ? foot * 2 - from.Position : foot, "Perpendicular");
    }

    /// <summary>La mitad, medida por la línea, entre los sitios de ella más cercanos a esos dos.</summary>
    public static Vec2 Middle(PatternDocument doc, LineEntity line, Vec2 a, Vec2 b)
    {
        var poly = doc.LinePolyline(line);
        var (first, second) = (Polyline.Closest(poly, a).Along, Polyline.Closest(poly, b).Along);
        if (Math.Abs(first - second) <= LineEdits.SameSpotMm) throw new ArgumentException("Los dos puntos no pueden estar en el mismo sitio.");
        return Polyline.AtDistance(poly, (first + second) / 2).Point;
    }

    internal static AddGeometryCommand Straight((int? ExistingId, Vec2 Position) from, Vec2 to, string name)
    {
        if (from.Position.DistanceTo(to) <= LineEdits.SameSpotMm) throw new ArgumentException("La línea no tiene largo.");
        return from.ExistingId is int id
            ? new AddGeometryCommand([to], [(LineKind.Straight, [VertexRef.Existing(id), VertexRef.New(0)])], name)
            : new AddGeometryCommand([from.Position, to], [(LineKind.Straight, [VertexRef.New(0), VertexRef.New(1)])], name);
    }
}

/// <summary>Tangentes a una curva (0.30).</summary>
public static class TangentLines
{
    /// <summary>Recta que sale de ese sitio de la línea siguiendo su dirección, hacia el lado del ratón.</summary>
    public static AddGeometryCommand On(PatternDocument doc, LineEntity line, double alongMm, double lengthMm, Vec2 mouse)
    {
        if (!double.IsFinite(lengthMm) || lengthMm <= LineEdits.SameSpotMm) throw new ArgumentException("La longitud debe ser mayor que 0.");
        var (at, tangent) = Polyline.AtDistance(doc.LinePolyline(line), alongMm);
        return Perpendiculars.Straight((null, at), at + tangent * (lengthMm * ((mouse - at).Dot(tangent) >= 0 ? 1 : -1)), "Tangente");
    }

    /// <summary>Recta desde un punto de fuera hasta donde roza la curva; si hay varias, la más cercana al ratón.</summary>
    public static AddGeometryCommand From(PatternDocument doc, LineEntity line, (int? ExistingId, Vec2 Position) from, Vec2 mouse)
    {
        var poly = Polyline.Dedupe(doc.LinePolyline(line));
        var touches = new List<Vec2>();
        double Turn(int i) => (poly[i + 1] - poly[i]).Normalized().Cross((from.Position - poly[i]).Normalized());
        for (var i = 1; i < poly.Count - 1; i++)
        {
            var (before, after) = (Turn(i - 1), Turn(i));
            if (Math.Abs(before) < 1e-9 && Math.Abs(after) < 1e-9) continue;
            if (before * after <= 0) touches.Add(poly[i]);
        }
        touches.RemoveAll(t => t.DistanceTo(from.Position) <= LineEdits.SameSpotMm);
        if (touches.Count == 0) throw new ArgumentException("Desde ese punto no sale ninguna tangente a esa línea.");
        return Perpendiculars.Straight(from, touches.MinBy(t => t.DistanceTo(mouse)), "Tangente");
    }
}
