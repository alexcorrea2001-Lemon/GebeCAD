using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Commands;

/// <summary>
/// Crea a la vez puntos nuevos y líneas (rectas o curvas) que usan puntos nuevos o existentes.
/// Lo valida todo antes de tocar el documento: si algo no es válido, no cambia nada.
/// Se deshace como una sola operación.
/// </summary>
public sealed class AddGeometryCommand(
    IReadOnlyList<Vec2> newPoints,
    IReadOnlyList<(LineKind Kind, IReadOnlyList<VertexRef> Vertices)> lines,
    string description) : ICommand
{
    private readonly Vec2[] points = newPoints.ToArray();
    private readonly (LineKind Kind, VertexRef[] Vertices, int[] Corners)[] lineSpecs = lines.Select(l => (l.Kind, l.Vertices.ToArray(), Array.Empty<int>())).ToArray();

    /// <summary>Como el constructor, pero cada línea indica qué puntos intermedios son esquina.</summary>
    public static AddGeometryCommand WithCorners(
        IReadOnlyList<Vec2> newPoints,
        IReadOnlyList<(LineKind Kind, IReadOnlyList<VertexRef> Vertices, IReadOnlyCollection<int> Corners)> lines,
        string description, IReadOnlyList<IReadOnlyList<Vec2>?>? grades = null)
    {
        var command = new AddGeometryCommand(newPoints, lines.Select(l => (l.Kind, l.Vertices)).ToArray(), description) { Grades = grades ?? [] };
        for (var i = 0; i < lines.Count; i++) command.lineSpecs[i].Corners = lines[i].Corners.ToArray();
        return command;
    }
    /// <summary>Regla de escalado de cada punto nuevo (null = no escala); vacía si ninguno escala.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>?> Grades { get; init; } = [];

    private int[] pointIds = [];
    private int[] lineIds = [];

    public string Description => description;

    /// <summary>Posiciones de los puntos que creará (sirve para la vista previa sin ejecutar).</summary>
    public IReadOnlyList<Vec2> NewPoints => points;
    public IReadOnlyList<int> CreatedPointIds => pointIds;
    public IReadOnlyList<int> CreatedLineIds => lineIds;

    public void Do(PatternDocument doc)
    {
        Validate(doc);
        if (pointIds.Length == 0 && lineIds.Length == 0)
        {
            pointIds = points.Select(_ => doc.AllocateId()).ToArray();
            lineIds = lineSpecs.Select(_ => doc.AllocateId()).ToArray();
        }
        for (var i = 0; i < points.Length; i++)
            doc.InsertPoint(new PointEntity(pointIds[i], $"P{pointIds[i]}", points[i]) { Grade = i < Grades.Count ? Grades[i] : null });
        for (var i = 0; i < lineSpecs.Length; i++)
            doc.InsertLine(new LineEntity(lineIds[i], lineSpecs[i].Vertices.Select(Resolve).ToArray(), lineSpecs[i].Kind, lineSpecs[i].Corners));
    }

    public void Undo(PatternDocument doc)
    {
        foreach (var id in lineIds) doc.RemoveLine(id);
        foreach (var id in pointIds) doc.RemovePoint(id);
    }

    private int Resolve(VertexRef v) => v.IsNew ? pointIds[v.Value] : v.Value;

    private void Validate(PatternDocument doc)
    {
        if (points.Any(p => !p.IsWithinLimits))
            throw new ArgumentException("Hay coordenadas no válidas o demasiado lejos.");

        var newStraights = new List<(int, int)>();
        foreach (var (kind, vertices, corners) in lineSpecs)
        {
            if (LineEntity.ValidatePointCount(kind, vertices.Length) is { } error) throw new ArgumentException(error);
            if (corners.Any(c => c < 1 || c > vertices.Length - 2))
                throw new ArgumentException("Solo los puntos intermedios de una línea pueden ser esquina.");
            foreach (var v in vertices)
            {
                if (v.IsNew ? v.Value < 0 || v.Value >= points.Length : doc.FindPoint(v.Value) is null)
                    throw new ArgumentException("Una línea usa un punto que no existe.");
            }
            for (var i = 1; i < vertices.Length; i++)
            {
                if (Position(doc, vertices[i - 1]).NearlyEquals(Position(doc, vertices[i])))
                    throw new ArgumentException("Una línea no puede pasar dos veces seguidas por el mismo sitio.");
            }
            // Nada duplicado: una línea que pasa exactamente por los mismos sitios que otra ya existente.
            var shape = vertices.Select(v => Position(doc, v)).ToArray();
            foreach (var other in doc.Lines)
            {
                if (other.PointIds.Count != shape.Length || other.Kind != kind || !other.Corners.SetEquals(corners)) continue;
                var pts = doc.LineVertices(other);
                bool Same(bool reversed) => shape.Select((p, i) => p.NearlyEquals(pts[reversed ? pts.Count - 1 - i : i], 0.01)).All(x => x);
                if (Same(false) || Same(true)) throw new ArgumentException("Ya hay una línea igual en ese sitio.");
            }
            if (kind == LineKind.Straight)
            {
                var (a, b) = (vertices[0], vertices[1]);
                if (!a.IsNew && !b.IsNew)
                {
                    if (doc.Lines.Any(l => l.Connects(a.Value, b.Value)) || newStraights.Contains((Math.Min(a.Value, b.Value), Math.Max(a.Value, b.Value))))
                        throw new ArgumentException("Ya existe una línea entre esos dos puntos.");
                    newStraights.Add((Math.Min(a.Value, b.Value), Math.Max(a.Value, b.Value)));
                }
            }
        }
    }

    private Vec2 Position(PatternDocument doc, VertexRef v) => v.IsNew ? points[v.Value] : doc.PointOf(v.Value).Position;
}
