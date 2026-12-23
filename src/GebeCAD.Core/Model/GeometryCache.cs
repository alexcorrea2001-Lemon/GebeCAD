using GebeCAD.Core.Geometry;

namespace GebeCAD.Core.Model;

/// <summary>
/// Curvas y contornos ya calculados, que se aprovechan de un cambio a otro: cada uno guarda de qué ha salido y solo vale si sigue
/// saliendo de lo mismo. Las copias (vistas previas, tallas) miran además en lo del documento del que salen, sin tocarlo.
/// </summary>
internal sealed class GeometryCache(GeometryCache? parent = null)
{
    private sealed record LineShape(LineEntity Line, Vec2[] Vertices, IReadOnlyList<Vec2> Polyline);

    private sealed record Outline(PieceEntity Piece, LineEntity?[] Lines, IReadOnlyList<Vec2>?[] Parts, IReadOnlyList<Vec2> Result);

    private readonly Dictionary<int, LineShape> lines = [];
    private readonly Dictionary<(int Piece, bool Cut), Outline> outlines = [];
    private readonly Dictionary<int, GeometryCache> sizes = [];

    /// <summary>Lo calculado para una talla: se conserva aunque la copia de esa talla se vuelva a hacer.</summary>
    public GeometryCache ForSize(int index)
    {
        if (!sizes.TryGetValue(index, out var own)) sizes[index] = own = new GeometryCache(parent?.ForSize(index));
        return own;
    }

    public IReadOnlyList<Vec2>? Find(LineEntity line, PatternDocument doc)
    {
        for (var c = this; c is not null; c = c.Next)
            if (c.lines.TryGetValue(line.Id, out var known) && ReferenceEquals(known.Line, line) && Unmoved(known, doc)) return known.Polyline;
        return null;
    }

    public void Keep(LineEntity line, IReadOnlyList<Vec2> vertices, IReadOnlyList<Vec2> polyline) => lines[line.Id] = new LineShape(line, [.. vertices], polyline);

    public IReadOnlyList<Vec2>? Find(PieceEntity piece, bool cut, PatternDocument doc)
    {
        for (var c = this; c is not null; c = c.Next)
            if (c.outlines.TryGetValue((piece.Id, cut), out var known) && ReferenceEquals(known.Piece, piece) && SameParts(known, doc)) return known.Result;
        return null;
    }

    public void Keep(PieceEntity piece, bool cut, PatternDocument doc, IReadOnlyList<Vec2> result)
    {
        LineEntity?[] from = [.. LinesOf(piece).Select(doc.FindLine)];
        outlines[(piece.Id, cut)] = new Outline(piece, from, [.. from.Select(l => l is null ? null : doc.LinePolyline(l))], result);
    }

    private readonly Dictionary<int, (PieceEntity From, PieceEntity Sized)> pieces = [];

    /// <summary>La pieza ya puesta en esta talla, si sale igual que la última vez (así sirve lo calculado con ella).</summary>
    public PieceEntity Reuse(PieceEntity from, PieceEntity sized)
    {
        for (var c = this; c is not null; c = c.Next)
            if (c.pieces.TryGetValue(from.Id, out var known) && ReferenceEquals(known.From, from) && known.Sized.Notches.SequenceEqual(sized.Notches) && known.Sized.SeamMm.SequenceEqual(sized.SeamMm))
                return known.Sized;
        pieces[from.Id] = (from, sized);
        return sized;
    }

    private GeometryCache? opened;

    /// <summary>Lo calculado con las piezas simétricas enteras (0.49).</summary>
    public GeometryCache Opened => opened ??= new GeometryCache(this);

    private readonly Dictionary<int, (PieceEntity From, LineEntity?[] Lines, Vec2[] At, WholePiece Made)> wholes = [];

    /// <summary>La pieza simétrica, entera. Si no ha cambiado desde la última vez, la misma (así sirve lo calculado con ella).</summary>
    public WholePiece WholeOf(PatternDocument doc, PieceEntity piece, MirrorIds ids)
    {
        LineEntity?[] lines = [.. LinesOf(piece).Concat(piece.Gathers.SelectMany(g => g.BastingLineIds)).Select(doc.FindLine)];
        Vec2[] at = [.. lines.SelectMany(l => l is null ? [] : doc.LineVertices(l))];
        if (wholes.TryGetValue(piece.Id, out var known) && ReferenceEquals(known.From, piece) && known.Lines.SequenceEqual(lines, ReferenceEqualityComparer.Instance) && known.At.SequenceEqual(at))
            return known.Made;
        var made = WholePiece.Build(doc, piece, ids);
        wholes[piece.Id] = (piece, lines, at, made);
        return made;
    }

    private GeometryCache? Next => parent;

    private static IEnumerable<int> LinesOf(PieceEntity piece) =>
        piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId)).Concat(piece.Pleats.SelectMany(p => p.LineIds));

    private static bool Unmoved(LineShape known, PatternDocument doc)
    {
        var ids = known.Line.PointIds;
        for (var i = 0; i < ids.Count; i++)
            if (doc.FindPoint(ids[i]) is not { } p || p.Position != known.Vertices[i]) return false;
        return true;
    }

    private static bool SameParts(Outline known, PatternDocument doc)
    {
        var i = 0;
        foreach (var id in LinesOf(known.Piece))
        {
            var line = doc.FindLine(id);
            if (!ReferenceEquals(line, known.Lines[i]) || (line is not null && !ReferenceEquals(doc.LinePolyline(line), known.Parts[i]))) return false;
            i++;
        }
        return true;
    }
}
