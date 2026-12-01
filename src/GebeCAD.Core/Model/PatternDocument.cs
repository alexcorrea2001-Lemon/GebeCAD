using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Documento de patronaje. Solo se modifica mediante comandos o el serializador,
/// para que todo cambio sea deshacible y validado.
/// </summary>
public sealed class PatternDocument
{
    private readonly List<PointEntity> points = [];
    private readonly List<LineEntity> lines = [];

    public IReadOnlyList<PointEntity> Points => points;
    public IReadOnlyList<LineEntity> Lines => lines;

    /// <summary>Siguiente identificador libre. Nunca retrocede, así los ids no se reutilizan.</summary>
    public int NextId { get; internal set; } = 1;

    public event Action? Changed;

    public PointEntity? FindPoint(int id) => points.Find(p => p.Id == id);

    public LineEntity? FindLine(int id) => lines.Find(l => l.Id == id);

    /// <summary>Puntos por los que pasa la línea (sus puntos de definición), en orden.</summary>
    public IReadOnlyList<Vec2> LineVertices(LineEntity line) => line.PointIds.Select(id => PointOf(id).Position).ToArray();

    /// <summary>Polilínea que representa la línea: la recta tal cual o la curva muestreada.</summary>
    public IReadOnlyList<Vec2> LinePolyline(LineEntity line) =>
        line.Kind == LineKind.Curve ? CatmullRom.Sample(LineVertices(line)) : LineVertices(line);

    public double LineLength(LineEntity line) => Polyline.Length(LinePolyline(line));

    internal PointEntity PointOf(int id) =>
        FindPoint(id) ?? throw new ArgumentException($"El punto {id} no existe.");

    internal int AllocateId() => NextId++;

    internal void InsertPoint(PointEntity p)
    {
        if (FindPoint(p.Id) is not null || FindLine(p.Id) is not null)
            throw new ArgumentException($"El identificador {p.Id} ya está en uso.");
        points.Add(p);
        if (p.Id >= NextId) NextId = p.Id + 1;
    }

    internal void RemovePoint(int id) => points.RemoveAll(p => p.Id == id);

    internal void InsertLine(LineEntity l)
    {
        if (FindPoint(l.Id) is not null || FindLine(l.Id) is not null)
            throw new ArgumentException($"El identificador {l.Id} ya está en uso.");
        lines.Add(l);
        if (l.Id >= NextId) NextId = l.Id + 1;
    }

    internal void RemoveLine(int id) => lines.RemoveAll(l => l.Id == id);

    internal void SetPosition(int id, Vec2 position) => PointOf(id).Position = position;

    internal void RaiseChanged() => Changed?.Invoke();
}
