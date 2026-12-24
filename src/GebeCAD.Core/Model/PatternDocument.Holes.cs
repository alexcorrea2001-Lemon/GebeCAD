using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Hueco dentro de una pieza (0.54): sus líneas en orden, el margen que lleva y sus dos contornos cerrados (sin repetir el primer punto). El margen va
/// hacia dentro del hueco: lo que se corta es más pequeño que lo que se cose. <c>Problem</c>: por qué ese margen no cabe; entonces se corta por la costura.
/// </summary>
public sealed record Hole(IReadOnlyList<int> LineIds, double SeamMm, IReadOnlyList<Vec2> Sew, IReadOnlyList<Vec2> Cut, string? Problem);

/// <summary>Huecos de dentro de una pieza: las líneas de dentro con la etiqueta H que cierran una vuelta.</summary>
public sealed partial class PatternDocument
{
    /// <summary>Lo que puede separarse el final de una línea del hueco del principio de la siguiente (mm).</summary>
    private const double HoleGapMm = 0.05;

    private readonly Dictionary<int, (PieceEntity Piece, IReadOnlyList<Hole> Holes)> holes = [];

    /// <summary>Los huecos de la pieza que están cerrados.</summary>
    public IReadOnlyList<Hole> HolesOf(PieceEntity piece)
    {
        if (holes.TryGetValue(piece.Id, out var known) && ReferenceEquals(known.Piece, piece)) return known.Holes;
        var lines = piece.Internals.Select(i => FindLine(i.LineId)).OfType<LineEntity>().Where(l => l.Label == LineLabels.Hole).ToList();
        IReadOnlyList<Hole> found = [];
        if (lines.Count > 0)
        {
            var list = new List<Hole>();
            while (lines.Count > 0) if (NextLoop(lines) is { } loop) list.Add(HoleOf(loop, loop.Max(l => piece.Style.HoleSeamOf(l.Line.Id))));
            found = list;
        }
        holes[piece.Id] = (piece, found);
        return found;
    }

    /// <summary>
    /// Los huecos de la pieza entera, tal como se cortan: en una pieza simétrica salen los de las dos mitades, y también los que el lomo parte por medio.
    /// </summary>
    public IReadOnlyList<Hole> WholeHolesOf(PieceEntity piece) =>
        piece.MirrorLineId != 0 && MirrorProblem(piece) is null && ReferenceEquals(FindPiece(piece.Id), piece) ? Whole.HolesOf(Whole.PieceOf(piece.Id)) : HolesOf(piece);

    /// <summary>Saca de la lista las líneas que siguen a la primera; null si no vuelven a su principio.</summary>
    private List<(LineEntity Line, bool Reversed)>? NextLoop(List<LineEntity> lines)
    {
        bool Touch(int a, int b) => a == b || PointOf(a).Position.DistanceTo(PointOf(b).Position) <= HoleGapMm;
        var first = lines[0];
        lines.RemoveAt(0);
        var loop = new List<(LineEntity Line, bool Reversed)> { (first, false) };
        var end = first.EndPointId;
        while (!Touch(end, first.StartPointId))
        {
            var k = lines.FindIndex(l => Touch(l.StartPointId, end) || Touch(l.EndPointId, end));
            if (k < 0) return null;
            var back = !Touch(lines[k].StartPointId, end);
            loop.Add((lines[k], back));
            end = back ? lines[k].StartPointId : lines[k].EndPointId;
            lines.RemoveAt(k);
        }
        return loop;
    }

    internal Hole HoleOf(IReadOnlyList<(LineEntity Line, bool Reversed)> loop, double seamMm)
    {
        var edges = loop.Select(x => x.Reversed ? LinePolyline(x.Line).Reverse().ToArray() : LinePolyline(x.Line)).ToList();
        int[] ids = [.. loop.Select(x => x.Line.Id)];
        // Una sola línea cerrada (un círculo) se parte por la mitad: cada tramo necesita su principio y su fin.
        if (edges.Count == 1)
        {
            var (a, b) = Polyline.Split(edges[0], Polyline.Length(edges[0]) / 2);
            edges = [a, b];
        }
        var sew = SeamOutline.SewLine(edges);
        if (sew.Count < 3 || Math.Abs(Polygon.SignedArea(sew)) < 1) return new Hole(ids, seamMm, sew, sew, "El hueco no encierra nada.");
        if (seamMm <= 0) return new Hole(ids, 0, sew, sew, null);
        var cut = SeamOutline.Build(edges, [.. edges.Select(_ => seamMm)], inward: true);
        // Si el margen no cabe, el corte se da la vuelta o se acerca a la costura por el otro lado.
        Vec2[] ring = [.. sew, sew[0]];
        var fits = cut.Count >= 3 && Polygon.SignedArea(cut) * Polygon.SignedArea(sew) > 0
            && cut.All(p => Polygon.Contains(sew, p) && Polyline.Closest(ring, p).Distance >= seamMm * 0.98 - 0.02) && !Verification.PieceCheck.SelfCrossing([.. cut, cut[0]]);
        return fits ? new Hole(ids, seamMm, sew, cut, null) : new Hole(ids, seamMm, sew, sew, "El hueco es demasiado pequeño para ese margen.");
    }
}
