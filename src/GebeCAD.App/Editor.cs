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

    public PointEntity? SelectedPoint => SelectedPointId is int id ? Document.FindPoint(id) : null;
    public LineEntity? SelectedLine => SelectedLineId is int id ? Document.FindLine(id) : null;

    /// <summary>Cambió el documento, la selección o el estado de guardado.</summary>
    public event Action? Changed;

    public void Reset(PatternDocument doc)
    {
        if (Document is not null) Document.Changed -= OnDocumentChanged;
        Document = doc;
        Undo = new UndoStack(doc);
        Undo.StateChanged += () => Changed?.Invoke();
        doc.Changed += OnDocumentChanged;
        SelectedPointId = null;
        SelectedLineId = null;
        Changed?.Invoke();
    }

    public void SelectPoint(int? id)
    {
        SelectedPointId = id;
        SelectedLineId = null;
        Changed?.Invoke();
    }

    public void SelectLine(int? id)
    {
        SelectedLineId = id;
        SelectedPointId = null;
        Changed?.Invoke();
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

    public PointEntity? HitPoint(Vec2 screenPx, ViewTransform view, double radiusPx = 8)
    {
        PointEntity? best = null;
        var bestDist = radiusPx;
        foreach (var p in Document.Points)
        {
            var d = view.WorldToScreen(p.Position).DistanceTo(screenPx);
            if (d <= bestDist)
            {
                best = p;
                bestDist = d;
            }
        }
        return best;
    }

    public LineEntity? HitLine(Vec2 screenPx, ViewTransform view, double tolerancePx = 5)
    {
        LineEntity? best = null;
        var bestDist = tolerancePx;
        foreach (var l in Document.Lines)
        {
            var a = view.WorldToScreen(Document.FindPoint(l.StartPointId)!.Position);
            var b = view.WorldToScreen(Document.FindPoint(l.EndPointId)!.Position);
            var d = DistanceToSegment(screenPx, a, b);
            if (d <= bestDist)
            {
                best = l;
                bestDist = d;
            }
        }
        return best;
    }

    private static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        var len2 = ab.X * ab.X + ab.Y * ab.Y;
        if (len2 < 1e-12) return p.DistanceTo(a);
        var t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2, 0, 1);
        return p.DistanceTo(a + ab * t);
    }

    private void OnDocumentChanged()
    {
        if (SelectedPointId is int p && Document.FindPoint(p) is null) SelectedPointId = null;
        if (SelectedLineId is int l && Document.FindLine(l) is null) SelectedLineId = null;
        Changed?.Invoke();
    }
}
