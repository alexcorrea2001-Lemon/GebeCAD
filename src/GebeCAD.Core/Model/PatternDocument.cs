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
    private readonly List<PieceEntity> pieces = [];

    public IReadOnlyList<PointEntity> Points => points;
    public IReadOnlyList<LineEntity> Lines => lines;
    public IReadOnlyList<PieceEntity> Pieces => pieces;

    /// <summary>Siguiente identificador libre. Nunca retrocede, así los ids no se reutilizan.</summary>
    public int NextId { get; internal set; } = 1;

    private GebeCAD.Core.Markers.Marker? marker;

    /// <summary>Marcada del proyecto (la de por defecto si aún no se ha definido ninguna).</summary>
    public GebeCAD.Core.Markers.Marker Marker => marker ?? GebeCAD.Core.Markers.Marker.CreateDefault(Sizes);

    internal void SetMarker(GebeCAD.Core.Markers.Marker m) => marker = m;

    /// <summary>Tallas del proyecto.</summary>
    public SizeTable Sizes { get; internal set; } = SizeTable.Default;

    /// <summary>Posición de un punto en una talla: la base más los incrementos de su regla hasta esa talla.</summary>
    public Vec2 GradedPosition(PointEntity point, int sizeIndex)
    {
        if (sizeIndex < 0 || sizeIndex >= Sizes.Count) throw new ArgumentOutOfRangeException(nameof(sizeIndex));
        if (point.Grade is not { } steps || steps.Count != Sizes.StepCount) return point.Position;
        var delta = Vec2.Zero;
        for (var i = Sizes.BaseIndex; i < sizeIndex; i++) delta += steps[i];
        for (var i = sizeIndex; i < Sizes.BaseIndex; i++) delta -= steps[i];
        return point.Position + delta;
    }

    /// <summary>Copia del documento con un punto en otra posición (vista previa al arrastrar). El documento no cambia.</summary>
    public PatternDocument WithPointAt(int pointId, Vec2 position)
    {
        var copy = ForSize(Sizes.BaseIndex);
        copy.PointOf(pointId).Position = position;
        return copy;
    }

    /// <summary>Copia del documento con los puntos en la talla indicada (para dibujar y medir esa talla).</summary>
    public PatternDocument ForSize(int sizeIndex)
    {
        var copy = new PatternDocument { Sizes = Sizes };
        foreach (var p in points)
            copy.points.Add(new PointEntity(p.Id, p.Name, GradedPosition(p, sizeIndex)) { Grade = p.Grade });
        copy.lines.AddRange(lines);
        copy.pieces.AddRange(pieces);
        copy.NextId = NextId;
        copy.marker = marker;
        return copy;
    }

    public event Action? Changed;

    public PatternDocument() { }

    /// <summary>Documento nuevo con una tabla de tallas concreta (la de los ajustes del usuario).</summary>
    public PatternDocument(SizeTable sizes) => Sizes = sizes;

    public PointEntity? FindPoint(int id) => points.Find(p => p.Id == id);

    public LineEntity? FindLine(int id) => lines.Find(l => l.Id == id);

    public PieceEntity? FindPiece(int id) => pieces.Find(p => p.Id == id);

    /// <summary>Polilínea de cada tramo del contorno, en el sentido en que la pieza los recorre.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> PieceEdgePolylines(PieceEntity piece) =>
        piece.Edges.Select(e =>
        {
            var poly = LinePolyline(LineOf(e.LineId));
            return e.Reversed ? (IReadOnlyList<Vec2>)poly.Reverse().ToArray() : poly;
        }).ToArray();

    /// <summary>Línea de costura (contorno) como polígono cerrado.</summary>
    public IReadOnlyList<Vec2> PieceSewLine(PieceEntity piece) => SeamOutline.SewLine(PieceEdgePolylines(piece));

    /// <summary>Línea de corte (contorno más el margen de cada tramo) como polígono cerrado.</summary>
    public IReadOnlyList<Vec2> PieceCutLine(PieceEntity piece) => SeamOutline.Build(PieceEdgePolylines(piece), piece.SeamMm);

    /// <summary>Extremos del corte de un piquete: en la línea de corte y 5 mm hacia dentro.</summary>
    public (Vec2 Outer, Vec2 Inner) NotchGeometry(PieceEntity piece, Notch notch)
    {
        var edgeIndex = piece.EdgeIndexOf(notch.LineId);
        if (edgeIndex < 0) throw new ArgumentException("El piquete no está en el contorno de la pieza.");
        var poly = LinePolyline(LineOf(notch.LineId));
        var along = Math.Clamp(notch.AlongMm, 0, Polyline.Length(poly));
        var (point, tangent) = Polyline.AtDistance(poly, along);
        if (piece.Edges[edgeIndex].Reversed) tangent = tangent * -1;
        var ccw = Polygon.SignedArea(PieceSewLine(piece)) >= 0;
        var outward = ccw ? new Vec2(tangent.Y, -tangent.X) : new Vec2(-tangent.Y, tangent.X);
        var outer = point + outward * piece.SeamMm[edgeIndex];
        return (outer, outer - outward * PieceEntity.NotchDepthMm);
    }

    /// <summary>La pieza (la más reciente) cuya línea de corte contiene el punto, o null.</summary>
    public PieceEntity? PieceAt(Vec2 p)
    {
        for (var i = pieces.Count - 1; i >= 0; i--)
            if (Polygon.Contains(PieceCutLine(pieces[i]), p)) return pieces[i];
        return null;
    }

    /// <summary>Puntos por los que pasa la línea (sus puntos de definición), en orden.</summary>
    public IReadOnlyList<Vec2> LineVertices(LineEntity line) => line.PointIds.Select(id => PointOf(id).Position).ToArray();

    /// <summary>Polilínea que representa la línea: la recta tal cual o la curva muestreada.</summary>
    public IReadOnlyList<Vec2> LinePolyline(LineEntity line) =>
        line.Kind == LineKind.Curve ? CatmullRom.Sample(LineVertices(line)) : LineVertices(line);

    public double LineLength(LineEntity line) => Polyline.Length(LinePolyline(line));

    internal LineEntity LineOf(int id) =>
        FindLine(id) ?? throw new ArgumentException($"La línea {id} no existe.");

    internal PieceEntity PieceOf(int id) =>
        FindPiece(id) ?? throw new ArgumentException($"La pieza {id} no existe.");

    internal PointEntity PointOf(int id) =>
        FindPoint(id) ?? throw new ArgumentException($"El punto {id} no existe.");

    internal int AllocateId() => NextId++;

    internal void InsertPoint(PointEntity p)
    {
        if (FindPoint(p.Id) is not null || FindLine(p.Id) is not null || FindPiece(p.Id) is not null)
            throw new ArgumentException($"El identificador {p.Id} ya está en uso.");
        points.Add(p);
        if (p.Id >= NextId) NextId = p.Id + 1;
    }

    internal void RemovePoint(int id) => points.RemoveAll(p => p.Id == id);

    internal void InsertLine(LineEntity l)
    {
        if (FindPoint(l.Id) is not null || FindLine(l.Id) is not null || FindPiece(l.Id) is not null)
            throw new ArgumentException($"El identificador {l.Id} ya está en uso.");
        lines.Add(l);
        if (l.Id >= NextId) NextId = l.Id + 1;
    }

    internal void RemoveLine(int id) => lines.RemoveAll(l => l.Id == id);

    internal void InsertPiece(PieceEntity p)
    {
        if (FindPoint(p.Id) is not null || FindLine(p.Id) is not null || FindPiece(p.Id) is not null)
            throw new ArgumentException($"El identificador {p.Id} ya está en uso.");
        pieces.Add(p);
        if (p.Id >= NextId) NextId = p.Id + 1;
    }

    internal void RemovePiece(int id) => pieces.RemoveAll(p => p.Id == id);

    internal void ReplacePiece(PieceEntity p)
    {
        var i = pieces.FindIndex(x => x.Id == p.Id);
        if (i < 0) throw new ArgumentException($"La pieza {p.Id} no existe.");
        pieces[i] = p;
    }

    internal void SetPosition(int id, Vec2 position) => PointOf(id).Position = position;

    internal void RaiseChanged() => Changed?.Invoke();
}
