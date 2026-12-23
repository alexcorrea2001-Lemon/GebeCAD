using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;

namespace GebeCAD.Core.Construction;

/// <summary>Líneas nuevas con sus puntos en todas las tallas: guarda solo los que hacen falta y les pone su regla.</summary>
internal sealed class GradedLines(IReadOnlyList<Vec2[]> places, SizeTable sizes, double toleranceMm)
{
    private readonly List<int> vertices = [];
    private readonly List<(LineKind, IReadOnlyList<VertexRef>, IReadOnlyCollection<int>)> lines = [];

    /// <summary>Último punto de una línea que acaba donde empieza (es el mismo que el primero).</summary>
    public int? Loop { get; init; }

    /// <summary>Línea por esos puntos; <paramref name="keep"/> y <paramref name="corners"/> son sitios dentro de <paramref name="run"/>.</summary>
    public void Add(IReadOnlyList<int> run, IReadOnlyList<int> keep, IReadOnlyList<int> corners)
    {
        var chosen = new SortedSet<int>(keep);
        int[] cuts = [0, .. corners, run.Count - 1];
        foreach (var (a, b) in cuts.Zip(cuts.Skip(1)))
        {
            var part = places.Select(p => (IReadOnlyList<Vec2>)[.. Enumerable.Range(a, b - a + 1).Select(i => p[run[i]])]).ToArray();
            foreach (var i in CurveFit.Vertices(part, [.. keep.Where(k => k >= a && k <= b).Select(k => k - a)], toleranceMm)) chosen.Add(a + i);
        }
        var list = chosen.ToArray();
        lines.Add((list.Length == 2 ? LineKind.Straight : LineKind.Curve, [.. list.Select(i => VertexRef.New(Vertex(run[i])))], [.. corners.Select(c => Array.IndexOf(list, c))]));
    }

    private int Vertex(int i)
    {
        if (i == Loop) i = 0;
        var at = vertices.IndexOf(i);
        if (at >= 0) return at;
        vertices.Add(i);
        return vertices.Count - 1;
    }

    public int? IndexOf(int vertex) => vertices.IndexOf(vertex) is >= 0 and var i ? i : null;

    public AddGeometryCommand Create(string text)
    {
        var grades = sizes.StepCount == 0 ? [] : vertices.Select(i => (IReadOnlyList<Vec2>?)NestPieces.StepsOf([.. places.Select(p => p[i])], sizes)).ToArray();
        return AddGeometryCommand.WithCorners([.. vertices.Select(i => places[sizes.BaseIndex][i])], lines, text, grades);
    }
}
