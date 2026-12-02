using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Seleccionar con un clic; arrastrar un punto para moverlo (vista previa en vivo de líneas y
/// piezas; con Mayús solo en horizontal o vertical). El movimiento se deshace en un solo paso.
/// </summary>
internal sealed class SelectTool(Editor editor, Func<ViewTransform> view) : ITool
{
    private const double DragThresholdPx = 3;

    private int? dragId;
    private Vec2 dragStartScreen;
    private Vec2 dragOrigin;
    private Vec2 dragTarget;
    private bool dragging;

    public bool ActsOnPress => true;

    public string Hint => dragging
        ? "Suelta para dejar el punto. Mayús: solo horizontal o vertical · Esc: cancelar"
        : "Seleccionar: clic en un punto, una línea o dentro de una pieza. Arrastra un punto para moverlo";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPoint(screenPx, view()) is { } p)
        {
            editor.SelectPoint(p.Id);
            dragId = p.Id;
            dragStartScreen = screenPx;
            dragOrigin = dragTarget = p.Position;
            dragging = false;
            return;
        }
        dragId = null;
        if (editor.HitLine(screenPx, view()) is { } l) editor.SelectLine(l.Id);
        else if (editor.Document.PieceAt(worldMm) is { } piece) editor.SelectPiece(piece.Id);
        else editor.ClearSelection();
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (dragId is null || Mouse.LeftButton != MouseButtonState.Pressed) return;
        if (!dragging && screenPx.DistanceTo(dragStartScreen) < DragThresholdPx) return;
        dragging = true;
        var delta = worldMm - view().ScreenToWorld(dragStartScreen);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            delta = Math.Abs(delta.X) >= Math.Abs(delta.Y) ? new Vec2(delta.X, 0) : new Vec2(0, delta.Y);
        dragTarget = dragOrigin + delta;
    }

    public void OnMouseUp(Vec2 screenPx, Vec2 worldMm)
    {
        if (dragId is int id && dragging && !dragTarget.NearlyEquals(dragOrigin))
            editor.TryExecute(new MovePointCommand(id, dragTarget - dragOrigin));
        dragId = null;
        dragging = false;
    }

    public void Cancel()
    {
        dragId = null;
        dragging = false;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (!dragging || dragId is not int id || editor.Document.FindPoint(id) is null) return;
        PatternDocument preview;
        try
        {
            preview = editor.Document.WithPointAt(id, dragTarget);
        }
        catch (ArgumentException)
        {
            return;
        }
        foreach (var line in preview.Lines.Where(l => l.Uses(id)))
            Preview.Polyline(dc, v, preview.LinePolyline(line), Preview.Pen);
        foreach (var piece in preview.Pieces.Where(pc => preview.Lines.Any(l => l.Uses(id) && pc.UsesLine(l.Id))))
        {
            try
            {
                var cut = preview.PieceCutLine(piece);
                Preview.Polyline(dc, v, [.. cut, cut[0]], Preview.Pen);
            }
            catch (ArgumentException)
            {
            }
        }
        Preview.Marker(dc, v, dragTarget);
        var d = dragTarget - dragOrigin;
        Preview.LabelAt(dc, v, dragTarget, $"Δx {Units.Format(d.X)}  Δy {Units.Format(d.Y)} {Units.Symbol}");
    }
}
