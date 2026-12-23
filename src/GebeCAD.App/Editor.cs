using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App;

/// <summary>Estado de edición: documento, deshacer y selección.</summary>
internal sealed class Editor
{
    public Editor() => Reset(new PatternDocument());

    public PatternDocument Document { get; private set; } = null!;
    public UndoStack Undo { get; private set; } = null!;
    public int? SelectedPointId { get; private set; }
    public int? SelectedLineId { get; private set; }
    public int? SelectedPieceId { get; private set; }

    /// <summary>Radio del imán a puntos, en píxeles (más pequeño si el imán está desactivado en Ajustes).</summary>
    public double SnapRadiusPx { get; set; } = 8;

    public PointEntity? SelectedPoint => SelectedPointId is int id ? Document.FindPoint(id) : null;
    public LineEntity? SelectedLine => SelectedLineId is int id ? Document.FindLine(id) : null;
    public PieceEntity? SelectedPiece => SelectedPieceId is int id ? Document.FindPiece(id) : null;

    /// <summary>Cambió el documento, la selección o el estado de guardado.</summary>
    public event Action? Changed;

    /// <summary>Piezas que han dejado de ser simétricas al quedarse sin lomo (0.49).</summary>
    public event Action<IReadOnlyList<string>>? MirrorLost;

    public void Reset(PatternDocument doc)
    {
        if (Document is not null)
        {
            Document.Changed -= OnDocumentChanged;
            Document.ViewChange -= OnViewChanged;
        }
        Document = doc;
        Undo = new UndoStack(doc);
        // Cada cambio avisa dos veces (el documento y la pila de deshacer): con una basta.
        documentTold = false;
        Undo.StateChanged += () =>
        {
            if (!documentTold) Changed?.Invoke();
            documentTold = false;
        };
        Undo.MirrorLost += names => MirrorLost?.Invoke(names);
        doc.Changed += OnDocumentChanged;
        doc.ViewChange += OnViewChanged;
        SelectedPointId = null;
        SelectedLineId = null;
        SelectedPieceId = null;
        selectedPoints.Clear();
        selectedLines.Clear();
        selectedDimensions.Clear();
        Changed?.Invoke();
    }

    /// <summary>Elegidos con el rectángulo de selección (además del elegido «principal»).</summary>
    public IReadOnlySet<int> SelectedPoints => selectedPoints;
    public IReadOnlySet<int> SelectedLines => selectedLines;
    private readonly HashSet<int> selectedPoints = [];
    private readonly HashSet<int> selectedLines = [];

    /// <summary>Cotas elegidas (por su posición en la lista del documento).</summary>
    public IReadOnlySet<int> SelectedDimensions => selectedDimensions;
    private readonly HashSet<int> selectedDimensions = [];

    /// <summary>Elige cotas; con <paramref name="add"/> se suman a lo ya elegido (con Ctrl+clic, una elegida se quita).</summary>
    public void SelectDimensions(IEnumerable<int> indices, bool add)
    {
        if (!add)
        {
            selectedPoints.Clear();
            selectedLines.Clear();
            selectedDimensions.Clear();
            SelectedPointId = SelectedLineId = SelectedPieceId = null;
        }
        foreach (var i in indices)
            if (!add || !selectedDimensions.Remove(i)) selectedDimensions.Add(i);
        Changed?.Invoke();
    }

    /// <summary>¿Hay varios elementos elegidos con el rectángulo?</summary>
    public bool HasMultiSelection => selectedPoints.Count + selectedLines.Count > 0;

    /// <summary>Elige varios puntos y líneas a la vez (rectángulo). Con <paramref name="add"/> se suman a lo ya elegido.</summary>
    public void SelectMany(IEnumerable<int> points, IEnumerable<int> lines, bool add)
    {
        if (!add)
        {
            selectedPoints.Clear();
            selectedLines.Clear();
        }
        selectedPoints.UnionWith(points);
        selectedLines.UnionWith(lines);
        SelectedPointId = SelectedLineId = SelectedPieceId = null;
        Changed?.Invoke();
    }

    /// <summary>Suma el punto a los elegidos, o lo quita si ya estaba (Ctrl+clic). El punto elegido antes, si lo había, se queda.</summary>
    public void TogglePoint(int id)
    {
        if (SelectedPointId is int single) selectedPoints.Add(single);
        if (!selectedPoints.Remove(id)) selectedPoints.Add(id);
        SelectedPointId = SelectedLineId = SelectedPieceId = null;
        Changed?.Invoke();
    }

    public void SelectPoint(int? id)
    {
        selectedPoints.Clear();
        selectedLines.Clear();
        selectedDimensions.Clear();
        SelectedPointId = id;
        SelectedLineId = null;
        SelectedPieceId = null;
        Changed?.Invoke();
    }

    public void SelectLine(int? id)
    {
        selectedPoints.Clear();
        selectedLines.Clear();
        selectedDimensions.Clear();
        SelectedLineId = id;
        SelectedPointId = null;
        SelectedPieceId = null;
        Changed?.Invoke();
    }

    public void SelectPiece(int? id)
    {
        selectedPoints.Clear();
        selectedLines.Clear();
        selectedDimensions.Clear();
        SelectedPieceId = id;
        SelectedPointId = null;
        SelectedLineId = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Tramo de contorno bajo el cursor: la línea y la pieza que la usa (si la línea es de dos piezas,
    /// la que contiene el clic). Null si no hay contorno de pieza cerca.
    /// </summary>
    public (PieceEntity Piece, LineEntity Line)? HitPieceEdge(Vec2 screenPx, Vec2 worldMm, ViewTransform view)
    {
        var line = HitLine(screenPx, view, 8);
        if (line is null) return null;
        var owners = Document.PiecesInUse.Where(p => p.UsesLine(line.Id)).ToList();
        if (owners.Count == 0) return null;
        var inside = owners.FirstOrDefault(p => Polygon.Contains(Document.PieceSewLine(p), worldMm));
        return (inside ?? owners[^1], line);
    }

    public void ClearSelection() => SelectPoint(null);

    /// <summary>Ejecuta un comando. Devuelve el mensaje de error para el usuario, o null si fue bien.</summary>
    public string? TryExecute(ICommand command)
    {
        try
        {
            Undo.Execute(command);
            return null;
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }

    /// <summary>Imán: el punto existente bajo el cursor (su id y posición) o la posición libre.</summary>
    public (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm, ViewTransform view) =>
        HitPoint(screenPx, view) is { } p ? (p.Id, p.Position) : (null, HitFoldedPoint(screenPx, view) ?? OnGrid(screenPx, worldMm, view));

    /// <summary>Cada cuánto está la rejilla si los puntos se pegan a ella (0.49); null si no se pegan.</summary>
    public double? SnapGridMm { get; set; }

    /// <summary>Cada cuánto está la rejilla.</summary>
    public double GridStepMm { get; set; } = GebeCAD.Core.Construction.PiecePlacing.GridMm;

    /// <summary>El cruce de la rejilla más cercano. Encima de una línea no: ahí se señala un sitio de la línea.</summary>
    private Vec2 OnGrid(Vec2 screenPx, Vec2 worldMm, ViewTransform view) =>
        SnapGridMm is double step && !ExactClick && HitLine(screenPx, view) is null ? GebeCAD.Core.Construction.PiecePlacing.GridPoint(worldMm, step) : worldMm;

    private (PatternDocument Doc, int Version)? foldedFor;
    private readonly Dictionary<int, GebeCAD.Core.Construction.FoldedView?> folded = [];

    /// <summary>Cómo se ve una pieza plegada (0.38), o null si está extendida. Se calcula una vez por cambio del patrón.</summary>
    public GebeCAD.Core.Construction.FoldedView? Folded(PieceEntity piece)
    {
        if (foldedFor is not { } f || !ReferenceEquals(f.Doc, Document) || f.Version != Document.Version)
        {
            folded.Clear();
            foldedFor = (Document, Document.Version);
        }
        if (!folded.TryGetValue(piece.Id, out var seen)) folded[piece.Id] = seen = GebeCAD.Core.Construction.FoldedView.Of(Document, piece);
        return seen;
    }

    /// <summary>Punto de la parte plegada bajo el ratón, donde se ve: sirve para medir con la pieza plegada. No es un punto que se pueda mover.</summary>
    private Vec2? HitFoldedPoint(Vec2 screenPx, ViewTransform view)
    {
        if (ExactClick) return null;
        Vec2? best = null;
        var near = SnapRadiusPx;
        foreach (var piece in Document.PiecesInUse)
            foreach (var at in Folded(piece)?.Points.Values ?? [])
                if (view.WorldToScreen(at).DistanceTo(screenPx) is var d && d <= near) (best, near) = (at, d);
        return best;
    }

    /// <summary>
    /// Imán que también engancha a las líneas: el punto bajo el cursor; si no hay, el sitio más cercano de la
    /// línea bajo el cursor (con su id); si tampoco, la posición libre.
    /// </summary>
    public (int? ExistingId, Vec2 Position, int? OnLineId) SnapOnLine(Vec2 screenPx, Vec2 worldMm, ViewTransform view)
    {
        if (HitPoint(screenPx, view) is { } p) return (p.Id, p.Position, null);
        if (HitFoldedPoint(screenPx, view) is { } seen) return (null, seen, null);
        if (HitLine(screenPx, view) is { } l) return (null, Polyline.Closest(Document.LinePolyline(l), worldMm).Point, l.Id);
        return (null, OnGrid(screenPx, worldMm, view), null);
    }

    /// <summary>Restringe la dirección desde <paramref name="from"/> a múltiplos de 45° (con Mayús).</summary>
    public static Vec2 ConstrainAngle(Vec2 from, Vec2 to)
    {
        var d = to - from;
        if (d.Length < 1e-9) return to;
        var step = Math.PI / 4;
        var angle = Math.Round(Math.Atan2(d.Y, d.X) / step) * step;
        var dir = new Vec2(Math.Cos(angle), Math.Sin(angle));
        var length = d.X * dir.X + d.Y * dir.Y;
        return from + dir * length;
    }

    /// <summary>
    /// El siguiente clic va a un sitio calculado (punto medio, cruce…): el imán no lo mueve a otro punto o línea cercanos.
    /// </summary>
    public bool ExactClick { get; set; }

    public PointEntity? HitPoint(Vec2 screenPx, ViewTransform view, double? radiusPx = null)
    {
        PointEntity? best = null;
        var bestDist = ExactClick ? 0.25 : radiusPx ?? SnapRadiusPx;
        var hidden = Document.UntouchableGeometry().Points;
        foreach (var p in Document.Points)
        {
            if (hidden.Contains(p.Id)) continue;
            var d = view.WorldToScreen(p.Position).DistanceTo(screenPx);
            if (d <= bestDist)
            {
                best = p;
                bestDist = d;
            }
        }
        return best;
    }

    public LineEntity? HitLine(Vec2 screenPx, ViewTransform view, double tolerancePx = 6)
    {
        LineEntity? best = null;
        var bestDist = ExactClick ? 0.25 : tolerancePx;
        var hidden = Document.UntouchableGeometry().Lines;
        var at = view.ScreenToWorld(screenPx);
        foreach (var l in Document.Lines)
        {
            if (hidden.Contains(l.Id)) continue;
            var d = Polyline.Closest(Document.LinePolyline(l), at).Distance * view.PixelsPerMm;
            if (d <= bestDist)
            {
                best = l;
                bestDist = d;
            }
        }
        return best;
    }

    private bool documentTold;

    /// <summary>Lo elegido que ya no se deja tocar (0.48) deja de estar elegido.</summary>
    private void OnViewChanged()
    {
        var (lines, points) = Document.UntouchableGeometry();
        if (SelectedPointId is int p && points.Contains(p)) SelectedPointId = null;
        if (SelectedLineId is int l && lines.Contains(l)) SelectedLineId = null;
        if (SelectedPieceId is int pc && Document.IsOutOfFocus(pc)) SelectedPieceId = null;
        selectedPoints.ExceptWith(points);
        selectedLines.ExceptWith(lines);
        Changed?.Invoke();
    }

    private void OnDocumentChanged()
    {
        documentTold = true;
        if (SelectedPointId is int p && Document.FindPoint(p) is null) SelectedPointId = null;
        if (SelectedLineId is int l && Document.FindLine(l) is null) SelectedLineId = null;
        if (SelectedPieceId is int pc && Document.FindPiece(pc) is null) SelectedPieceId = null;
        Changed?.Invoke();
    }
}
