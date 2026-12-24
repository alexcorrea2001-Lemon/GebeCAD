using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>Margen de costura (0.31): cuñas, esquinas especiales, sus piquetes y la tabla de costuras.</summary>
public sealed partial class PatternDocument
{
    private IReadOnlyList<SeamRow> seamTable = [];

    /// <summary>Tabla de costuras: el margen que lleva cada línea según su nombre.</summary>
    public IReadOnlyList<SeamRow> SeamTable => seamTable;

    internal void SetSeamTable(IReadOnlyList<SeamRow> rows)
    {
        seamTable = rows;
        Version++;
    }

    /// <summary>Margen de cada tramo en cuña, en el sentido en que lo recorre la pieza; null si es igual en todo el tramo.</summary>
    private IReadOnlyList<(double Start, double End)?>? TapersOf(PieceEntity piece) =>
        piece.Style.Tapers.Count == 0 ? null
        : piece.Edges.Select(e => piece.Style.TaperOf(e.LineId) is { } t ? e.Reversed ? (t.EndMm, t.StartMm) : (t.StartMm, t.EndMm) : ((double, double)?)null).ToArray();

    /// <summary>Margen de un tramo en un sitio de su línea (0 = en su inicio, 1 = en su final).</summary>
    public double SeamAt(PieceEntity piece, int edgeIndex, double t) =>
        piece.MirrorLineId != 0 && MirrorEdges(piece).Contains(edgeIndex) ? 0
        : piece.Style.TaperOf(piece.Edges[edgeIndex].LineId) is { } taper ? taper.StartMm + (taper.EndMm - taper.StartMm) * Math.Clamp(t, 0, 1) : piece.SeamMm[edgeIndex];

    /// <summary>Índice del tramo que llega a ese punto, o −1 si no es una esquina del contorno.</summary>
    public int CornerIndex(PieceEntity piece, int pointId) =>
        piece.Edges.ToList().FindIndex(e => FindLine(e.LineId) is { } l && (e.Reversed ? l.StartPointId : l.EndPointId) == pointId);

    /// <summary>Las esquinas especiales de la pieza, listas para dibujar (ninguna si están quitadas).</summary>
    private IReadOnlyList<CornerShape> CornerShapes(PieceEntity piece) =>
        piece.Style.CornersOff || piece.Style.Corners.Count == 0 ? []
        : piece.Style.Corners.Select(c => ShapeOf(piece, c, follow: true)).OfType<CornerShape>().ToArray();

    private CornerShape? ShapeOf(PieceEntity piece, SeamCorner c, bool follow)
    {
        var i = CornerIndex(piece, c.PointId);
        if (i < 0 || c.Kind == CornerKind.Regular) return null;
        var at = PointOf(c.PointId).Position;
        var onPrevious = c.LineId == 0 || piece.Edges[(i + 1) % piece.Edges.Count].LineId != c.LineId;
        if (!c.IsMatch) return new CornerShape(at, c.Kind, c.SizeMm, c.Size2Mm, onPrevious);
        // La otra pieza manda: si su margen cambia, este también. Su esquina no puede depender a su vez de otra.
        if (!follow || FindPiece(c.MatchPieceId) is not { } other || ReferenceEquals(other, piece)) return null;
        var k = CornerIndex(other, c.MatchPointId);
        if (k < 0) return null;
        var own = other.Style.CornersOff ? null : other.Style.Corners.Where(x => x.PointId == c.MatchPointId).Select(x => ShapeOf(other, x, false)).FirstOrDefault();
        var (a, b, cutA, cutB, outward) = CornerSides(other, k);
        var theirs = other.Edges[(k + 1) % other.Edges.Count].LineId != c.MatchLineId;
        if (CornerCut.Profile(a, b, cutA, cutB, outward, own, theirs) is not { } profile) return null;
        return new CornerShape(at, c.Kind, c.Kind == CornerKind.MatchSquared ? profile[^1].X : 0, 0, onPrevious, profile);
    }

    private (IReadOnlyList<Vec2> A, IReadOnlyList<Vec2> B, List<Vec2> CutA, List<Vec2> CutB, double Outward) CornerSides(PieceEntity piece, int edgeIndex)
    {
        var polys = PieceEdgePolylines(piece);
        var outward = Polygon.SignedArea(PieceSewLine(piece)) >= 0 ? -1.0 : 1.0;
        var j = (edgeIndex + 1) % polys.Count;
        var tapers = TapersOf(piece);
        var cuts = SeamOutline.Offsets([polys[edgeIndex], polys[j]], [piece.SeamMm[edgeIndex], piece.SeamMm[j]], tapers is null ? null : [tapers[edgeIndex], tapers[j]], outward);
        return (polys[edgeIndex], polys[j], cuts[0], cuts[1], outward);
    }

    /// <summary>¿Se puede dibujar esa esquina en esa pieza?</summary>
    internal bool CornerWorks(PieceEntity piece, SeamCorner corner)
    {
        if (CornerIndex(piece, corner.PointId) is not (>= 0 and var i)) return false;
        if (corner.Kind == CornerKind.Regular) return true;
        if (ShapeOf(piece, corner, true) is not { } shape) return false;
        var (a, b, cutA, cutB, outward) = CornerSides(piece, i);
        return CornerCut.Build(a, b, cutA, cutB, outward, shape) is not null;
    }

    /// <summary>¿El espejo recortado quita algo de lo que quitaría el espejo?</summary>
    internal bool CornerTrims(PieceEntity piece, SeamCorner corner)
    {
        if (CornerIndex(piece, corner.PointId) is not (>= 0 and var i) || ShapeOf(piece, corner, true) is not { } shape) return false;
        var (a, b, cutA, cutB, outward) = CornerSides(piece, i);
        return CornerCut.Build(a, b, cutA, cutB, outward, shape) is { } trimmed && CornerCut.Build(a, b, cutA, cutB, outward, shape with { Kind = CornerKind.Mirrored }) is { } whole
            && (!trimmed.P1.NearlyEquals(whole.P1, 0.01) || !trimmed.P2.NearlyEquals(whole.P2, 0.01) || trimmed.Middle.Count != whole.Middle.Count);
    }

    /// <summary>¿El contorno dobla hacia fuera en ese punto? (Las esquinas especiales son para esas.)</summary>
    internal bool IsOuterCorner(PieceEntity piece, int pointId)
    {
        if (CornerIndex(piece, pointId) is not (>= 0 and var i)) return false;
        var (a, b, _, _, outward) = CornerSides(piece, i);
        var (ca, cb) = (Polyline.Dedupe(a), Polyline.Dedupe(b));
        return ca.Count > 1 && cb.Count > 1 && (ca[^1] - ca[^2]).Normalized().Cross((cb[1] - cb[0]).Normalized()) * -outward >= 0.2;
    }

    /// <summary>
    /// Piquetes de las esquinas del margen. Uno que cae en un trozo recortado no sale.
    /// </summary>
    public IReadOnlyList<(Vec2 Outer, IReadOnlyList<IReadOnlyList<Vec2>> Lines)> CornerNotches(PieceEntity piece)
    {
        var corners = piece.Style.Corners.Where(c => c.Notch != CornerNotch.None).ToArray();
        if (corners.Length == 0 || piece.Style.CornersOff) return [];
        var cut = PieceCutLine(piece);
        IReadOnlyList<Vec2> closed = [.. cut, cut[0]];
        var result = new List<(Vec2, IReadOnlyList<IReadOnlyList<Vec2>>)>();
        foreach (var c in corners)
        {
            var i = CornerIndex(piece, c.PointId);
            if (i < 0) continue;
            var (a, b, cutA, cutB, outward) = CornerSides(piece, i);
            var (ca, cb) = (Polyline.Dedupe(a), Polyline.Dedupe(b));
            if (ca.Count < 2 || cb.Count < 2 || cutA.Count < 2 || cutB.Count < 2) continue;
            var p = ca[^1];
            var (ta, tb) = ((ca[^1] - ca[^2]).Normalized(), (cb[1] - cb[0]).Normalized());
            Vec2 Out(Vec2 t) => new Vec2(-t.Y, t.X) * outward;
            Vec2? onA = cutA[^1], onB = cutB[0];
            if (c.Notch == CornerNotch.Extension)
            {
                var slant = CornerCut.Build(a, b, cutA, cutB, outward, new CornerShape(p, CornerKind.Slant, 0, 0, true));
                (onA, onB) = (slant?.P1, slant?.P2);
            }
            var type = notchTypes[Math.Clamp(c.NotchType, 1, notchTypes.Count) - 1];
            foreach (var (at, t) in new[] { (onA, ta), (onB, tb) })
                if (at is { } outer && outer.DistanceTo(p) > 0.01 && Polyline.Closest(closed, outer).Distance <= 0.05)
                    result.Add((outer, NotchShapeLines(outer, Out(t) * -1, t, type)));
        }
        return result;
    }
}
