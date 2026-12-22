using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Dirección obligada del siguiente tramo.</summary>
public enum SegmentLock { None, Horizontal, Vertical, Perpendicular, Follow }

/// <summary>
/// Línea por tramos (0.28): cada punto nuevo añade un tramo recto o curvo. Los curvos seguidos forman una sola curva;
/// cada recto es una línea. Los tramos comparten sus puntos y todo se deshace de una vez.
/// </summary>
public sealed class LineChain
{
    private readonly List<(int? ExistingId, Vec2 Position, int? OnLineId)> nodes = [];

    /// <summary>¿Es curvo el tramo que llega al punto i? (el primero no cuenta).</summary>
    private readonly List<bool> curved = [];

    /// <summary>El siguiente tramo es curvo.</summary>
    public bool Curve { get; set; }

    /// <summary>Dirección obligada, solo para el siguiente tramo.</summary>
    public SegmentLock Lock { get; set; }

    public int Count => nodes.Count;
    public IReadOnlyList<(int? ExistingId, Vec2 Position, int? OnLineId)> Nodes => nodes;
    public (int? ExistingId, Vec2 Position, int? OnLineId)? Last => nodes.Count == 0 ? null : nodes[^1];

    public void Clear()
    {
        nodes.Clear();
        curved.Clear();
        Lock = SegmentLock.None;
    }

    /// <summary>El ratón, llevado a la dirección obligada (si la hay).</summary>
    public Vec2 Constrain(Vec2 p)
    {
        if (nodes.Count == 0) return p;
        var from = nodes[^1].Position;
        switch (Lock)
        {
            case SegmentLock.Horizontal: return new Vec2(p.X, from.Y);
            case SegmentLock.Vertical: return new Vec2(from.X, p.Y);
            case SegmentLock.Perpendicular or SegmentLock.Follow when nodes.Count > 1:
                var d = (from - nodes[^2].Position).Normalized();
                return PointPick.Along(from, Lock == SegmentLock.Follow ? d : new Vec2(-d.Y, d.X), p);
            default: return p;
        }
    }

    /// <summary>Añade un punto. False si es el mismo sitio que el anterior (no se añade).</summary>
    public bool Add((int? ExistingId, Vec2 Position, int? OnLineId) node)
    {
        var at = Constrain(node.Position);
        if (!at.NearlyEquals(node.Position)) node = (null, at, null);
        if (nodes.Count > 0 && nodes[^1].Position.NearlyEquals(node.Position)) return false;
        nodes.Add(node);
        curved.Add(Curve);
        Lock = SegmentLock.None;
        return true;
    }

    public void RemoveLast()
    {
        if (nodes.Count == 0) return;
        nodes.RemoveAt(nodes.Count - 1);
        curved.RemoveAt(curved.Count - 1);
    }

    /// <summary>Tramos como listas de posiciones (índices de punto), cada uno con su tipo.</summary>
    private List<(LineKind Kind, List<int> At)> Runs(int count, Func<int, bool> isCurve)
    {
        var runs = new List<(LineKind Kind, List<int> At)>();
        for (var i = 1; i < count; i++)
        {
            var kind = isCurve(i) ? LineKind.Curve : LineKind.Straight;
            if (kind == LineKind.Curve && runs.Count > 0 && runs[^1].Kind == LineKind.Curve) runs[^1].At.Add(i);
            else runs.Add((kind, [i - 1, i]));
        }
        return runs;
    }

    /// <summary>Dibujo de lo que se lleva hecho, con el tramo hasta el ratón.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> Shapes(Vec2? cursor)
    {
        var pts = nodes.Select(n => n.Position).ToList();
        if (cursor is { } c && pts.Count > 0 && !pts[^1].NearlyEquals(c)) pts.Add(c);
        return Runs(pts.Count, i => i < curved.Count ? curved[i] : Curve)
            .Select(r =>
            {
                Vec2[] p = r.At.Select(i => pts[i]).ToArray();
                return r.Kind == LineKind.Curve && p.Length > 2 ? CatmullRom.Sample(p, 24) : (IReadOnlyList<Vec2>)p;
            }).ToArray();
    }

    /// <summary>Crea las líneas; con <paramref name="close"/>, con un último tramo hasta el primer punto.</summary>
    public ICommand Build(bool close)
    {
        if (nodes.Count < 2) throw new ArgumentException("Una línea necesita al menos dos puntos.");
        if (close && nodes.Count < 3) throw new ArgumentException("Para cerrar hacen falta al menos tres puntos.");
        // Volver a hacer clic en el primer punto también cierra.
        if (nodes.Count > 3 && nodes[0].Position.NearlyEquals(nodes[^1].Position))
        {
            close = true;
            RemoveLast();
        }
        var at = nodes.ToArray();
        var kinds = curved.ToArray();
        var closingCurve = Curve;
        return Construct.TouchingEnds(at[0], at[^1], (start, end) =>
        {
            var points = new List<Vec2>();
            var refs = at.Select((n, i) =>
            {
                var id = i == 0 ? start.Id : i == at.Length - 1 ? end.Id : n.ExistingId;
                if (id is int existing) return VertexRef.Existing(existing);
                points.Add(i == 0 ? start.Position : i == at.Length - 1 ? end.Position : n.Position);
                return VertexRef.New(points.Count - 1);
            }).ToList();
            if (close) refs.Add(refs[0]);
            var lines = Runs(refs.Count, i => i < kinds.Length ? kinds[i] : closingCurve)
                .Select(r => (r.Kind == LineKind.Curve && r.At.Count > 2 ? LineKind.Curve : LineKind.Straight,
                    (IReadOnlyList<VertexRef>)r.At.Select(i => refs[i]).ToArray())).ToArray();
            return new AddGeometryCommand(points, lines, "Línea");
        });
    }
}
