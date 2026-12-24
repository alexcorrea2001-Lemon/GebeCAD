using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Piezas simétricas (0.49), como en AccuMark: se guarda y se trabaja media pieza, y la otra mitad se hace sola. Todo lo que sale de aquí (papel,
/// marcada, tela, DXF) usa <see cref="Whole"/>, el mismo patrón con esas piezas enteras.
/// </summary>
public sealed partial class PatternDocument
{
    /// <summary>Lo que puede separarse del lomo un punto que está en él (mm).</summary>
    private const double OnFoldMm = 0.05;

    public bool IsMirrored(PieceEntity piece) => piece.MirrorLineId != 0;

    /// <summary>¿La línea va entera por la recta de <paramref name="a"/> a <paramref name="b"/>?</summary>
    internal bool RunsAlong(int lineId, Vec2 a, Vec2 b)
    {
        if (a.DistanceTo(b) < 1e-9 || FindLine(lineId) is not { } line) return false;
        var u = (b - a).Normalized();
        return LinePolyline(line).All(p => Math.Abs(u.Cross(p - a)) <= OnFoldMm);
    }

    /// <summary>La recta del lomo, de punta a punta de su línea; null si la pieza no es simétrica.</summary>
    public (Vec2 A, Vec2 B)? MirrorAxis(PieceEntity piece)
    {
        if (piece.MirrorLineId == 0 || FindLine(piece.MirrorLineId) is not { } line) return null;
        var (a, b) = (PointOf(line.StartPointId).Position, PointOf(line.EndPointId).Position);
        return a.DistanceTo(b) < 1e-9 ? null : (a, b);
    }

    /// <summary>Tramos seguidos del contorno que hacen de lomo (uno, o varios si su línea se ha partido). Ahí no hay costura.</summary>
    public IReadOnlyList<int> MirrorEdges(PieceEntity piece)
    {
        if (MirrorAxis(piece) is not { } axis) return [];
        return RunOf(piece, piece.EdgeIndexOf(piece.MirrorLineId), axis.A, axis.B);
    }

    internal IReadOnlyList<int> RunOf(PieceEntity piece, int index, Vec2 a, Vec2 b)
    {
        var n = piece.Edges.Count;
        var (first, last) = (index, index);
        while ((last + 1) % n != first && RunsAlong(piece.Edges[(last + 1) % n].LineId, a, b)) last = (last + 1) % n;
        while ((first - 1 + n) % n != last && RunsAlong(piece.Edges[(first - 1 + n) % n].LineId, a, b)) first = (first - 1 + n) % n;
        return [.. Enumerable.Range(0, (last - first + n) % n + 1).Select(i => (first + i) % n)];
    }

    /// <summary>Cómo pasa la mitad dibujada a la otra; null si la pieza no es simétrica.</summary>
    public Affine2? MirrorMap(PieceEntity piece)
    {
        if (MirrorAxis(piece) is not { } axis) return null;
        var u = (axis.B - axis.A).Normalized();
        var (c, s) = (u.X * u.X - u.Y * u.Y, 2 * u.X * u.Y);
        var turn = new Affine2(c, s, s, -c, Vec2.Zero);
        return turn with { T = axis.A - turn.Apply(axis.A) };
    }

    /// <summary>El corte de la otra mitad, para verla; vacío si la pieza no es simétrica.</summary>
    public IReadOnlyList<Vec2> OtherHalf(PieceEntity piece) => MirrorMap(piece) is { } map ? [.. PieceCutLine(piece).Select(map.Apply)] : [];

    /// <summary>La pieza simétrica cuya otra mitad está ahí.</summary>
    public PieceEntity? OtherHalfAt(Vec2 at) =>
        PiecesInUse.LastOrDefault(p => p.MirrorLineId != 0 && MirrorProblem(p) is null && MirrorMap(p) is { } map && Polygon.Contains(PieceSewLine(p), map.Apply(at)));

    /// <summary>Por qué no se puede sacar entera (el lomo se ha torcido o el contorno pasa al otro lado), o null.</summary>
    public string? MirrorProblem(PieceEntity piece)
    {
        if (piece.MirrorLineId == 0) return null;
        if (MirrorAxis(piece) is not { } axis || !RunsAlong(piece.MirrorLineId, axis.A, axis.B))
            return $"«{piece.Name}» es simétrica y su lomo tiene que ser una recta.";
        var u = (axis.B - axis.A).Normalized();
        var (low, high) = (0.0, 0.0);
        foreach (var e in piece.Edges)
            foreach (var p in LinePolyline(LineOf(e.LineId)))
            {
                var side = u.Cross(p - axis.A);
                (low, high) = (Math.Min(low, side), Math.Max(high, side));
            }
        if (high <= OnFoldMm && low >= -OnFoldMm) return $"«{piece.Name}» no tiene nada fuera del lomo.";
        return high > OnFoldMm && low < -OnFoldMm ? $"«{piece.Name}» es simétrica: su contorno no puede pasar al otro lado del lomo." : null;
    }

    /// <summary>Márgenes de la pieza tal como cuentan: en el lomo, ninguno.</summary>
    private IReadOnlyList<double> SeamsOf(PieceEntity piece)
    {
        if (piece.MirrorLineId == 0) return piece.SeamMm;
        var seams = piece.SeamMm.ToArray();
        foreach (var i in MirrorEdges(piece)) seams[i] = 0;
        return seams;
    }

    // ---------- El patrón con las piezas enteras ----------

    private (int Version, PatternDocument Doc)? whole;

    /// <summary>Números que se dan a lo que solo existe en la otra mitad. Los comparten las copias: el mismo punto tiene el mismo número en todas las tallas.</summary>
    private MirrorIds mirrorIds = new();

    /// <summary>
    /// Este patrón con las piezas simétricas enteras, o él mismo si no hay ninguna. Es de solo lectura. Para otra talla, primero la talla y después
    /// entera (<c>ForSize(k).Whole</c>): el lomo de cada talla está en su sitio.
    /// </summary>
    public PatternDocument Whole
    {
        get
        {
            if (pieces.All(p => p.MirrorLineId == 0)) return this;
            if (whole is { } known && known.Version == Version) return known.Doc;
            var copy = Copied(geometry.Opened, p => p.Position, p => p);
            foreach (var piece in pieces.Where(p => p.MirrorLineId != 0 && MirrorProblem(p) is null)) copy.Open(geometry.Opened.WholeOf(this, piece, mirrorIds));
            whole = (Version, copy);
            return copy;
        }
    }

    private void Open(WholePiece made)
    {
        foreach (var (id, name, at, from) in made.Points)
        {
            if (FindPoint(id) is null) AddPointDirect(new PointEntity(id, name, at));
            // El tramo que se separa en la marcada (0.54) sale también en la otra mitad, que se recorre al revés: la B pasa a Q y la Q a B.
            var turned = new string([.. InfoOfPoint(from).Attributes.Where(c => c is 'B' or 'Q').Select(c => c == 'B' ? 'Q' : 'B').Order()]);
            if (turned.Length > 0) pointInfos = pointInfos.SetItem(id, new PointInfo(null, turned));
        }
        foreach (var line in made.Lines) if (FindLine(line.Id) is null) AddLineDirect(line);
        ReplacePiece(made.Piece);
    }
}

/// <summary>Una pieza simétrica ya abierta: lo que se añade para la otra mitad, y la pieza entera.</summary>
internal sealed record WholePiece(IReadOnlyList<(int Id, string Name, Vec2 At, int From)> Points, IReadOnlyList<LineEntity> Lines, PieceEntity Piece)
{
    public static WholePiece Build(PatternDocument doc, PieceEntity piece, MirrorIds ids)
    {
        var batch = new EditBatch();
        PieceEdits.Unfold(doc, batch, piece, piece.MirrorLineId, (kind, id) => ids.Of(piece.Id, kind, id), graded: false);
        return new WholePiece([.. batch.AddedPoints.Select(p => (p.Id, doc.PointOf(batch.Turned[p.Id].From).Name + "'", p.Position, batch.Turned[p.Id].From))], batch.AddedLines, batch.ReplacedPieces[0]);
    }
}

/// <summary>Reparte números para lo que solo existe en la otra mitad de una pieza simétrica, siempre los mismos para lo mismo.</summary>
internal sealed class MirrorIds
{
    /// <summary>Muy por encima de los del patrón: no se cruzan con ellos.</summary>
    private const int First = 1 << 29;

    private readonly Dictionary<(int Piece, char Kind, int Id), int> known = [];

    public int Of(int piece, char kind, int id)
    {
        lock (known)
        {
            if (known.TryGetValue((piece, kind, id), out var number)) return number;
            return known[(piece, kind, id)] = First + known.Count;
        }
    }
}
