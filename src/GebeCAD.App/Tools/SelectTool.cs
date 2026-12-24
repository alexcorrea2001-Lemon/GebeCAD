using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Seleccionar: clic en un punto, una línea o una pieza. Arrastrar un punto o una línea la mueve
/// (con vista previa); arrastrar en vacío dibuja un rectángulo que elige todo lo que queda dentro
/// (Mayús suma a lo ya elegido). Ctrl+clic en un punto lo suma o lo quita de lo elegido. Supr borra lo elegido.
/// </summary>
internal sealed class SelectTool(Editor editor, Func<ViewTransform> view) : ITool
{
    private const double DragThresholdPx = 3;

    private enum Drag
    {
        None,
        Point,
        Line,
        Box,
    }

    private readonly PreviewCache previews = new();
    private Drag mode;
    private int dragId;
    private Vec2 pressScreen;
    private Vec2 pressWorld;
    private Vec2 currentScreen;
    private Vec2 currentWorld;
    private bool moved;

    public bool ActsOnPress => true;

    public string Hint => (mode, moved) switch
    {
        (Drag.Point, true) => "Suelta para dejar el punto. Mayús: solo horizontal o vertical · Esc: cancelar",
        (Drag.Line, true) => "Suelta para dejar la línea. Mayús: solo horizontal o vertical · Esc: cancelar",
        (Drag.Box, true) => "Suelta para elegir lo que queda dentro del rectángulo (Mayús: sumar a lo elegido)",
        _ => editor.HasMultiSelection
            ? $"{editor.SelectedPoints.Count} puntos y {editor.SelectedLines.Count} líneas elegidos · Supr para borrarlos"
            : "Seleccionar: clic en un punto, una línea o una pieza. Arrastra para mover, o en vacío para elegir un área. Ctrl+clic: sumar puntos",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        pressScreen = currentScreen = screenPx;
        pressWorld = currentWorld = worldMm;
        moved = false;
        if (editor.HitPoint(screenPx, view()) is { } p)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                editor.TogglePoint(p.Id);
                mode = Drag.None;
                return;
            }
            editor.SelectPoint(p.Id);
            (mode, dragId) = (Drag.Point, p.Id);
            return;
        }
        if (editor.HitLine(screenPx, view()) is { } l)
        {
            editor.SelectLine(l.Id);
            (mode, dragId) = (Drag.Line, l.Id);
            return;
        }
        // Cota dibujada: se elige (Ctrl+clic suma o quita) y Supr la borra.
        if (editor.Document.DimensionAt(worldMm, 6 / view().PixelsPerMm) is int dimension)
        {
            editor.SelectDimensions([dimension], Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            mode = Drag.None;
            return;
        }
        mode = Drag.Box;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (mode == Drag.None) return;
        if (!moved && screenPx.DistanceTo(pressScreen) < DragThresholdPx) return;
        moved = true;
        currentScreen = screenPx;
        currentWorld = worldMm;
    }

    public void OnMouseUp(Vec2 screenPx, Vec2 worldMm)
    {
        // Soltar justo donde se pulsó no es arrastrar.
        var (m, id, wasMoved) = (mode, dragId, moved && screenPx != pressScreen);
        var delta = Delta();
        mode = Drag.None;
        moved = false;
        switch (m)
        {
            case Drag.Point when wasMoved && delta is { } d && d.Length > 0:
                editor.TryExecute(new MovePointCommand(id, d));
                break;
            case Drag.Line when wasMoved && delta is { } d && d.Length > LineEdits.SameSpotMm:
                editor.TryExecute(LineEdits.Translate(editor.Document, id, d));
                break;
            case Drag.Box when wasMoved:
                SelectBox(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                break;
            case Drag.Box:
                if ((editor.Document.PieceAt(worldMm) ?? editor.Document.OtherHalfAt(worldMm)) is { } piece) editor.SelectPiece(piece.Id);
                else editor.ClearSelection();
                break;
        }
    }

    private Vec2? Delta()
    {
        var d = currentWorld - pressWorld;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            d = Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vec2(d.X, 0) : new Vec2(0, d.Y);
        // Un punto arrastrado cae en la rejilla, si se pega a ella (0.49).
        else if (mode == Drag.Point && editor.SnapGridMm is double step && editor.Document.FindPoint(dragId) is { } point)
            d = PiecePlacing.GridPoint(point.Position + d, step) - point.Position;
        return d;
    }

    private void SelectBox(bool add)
    {
        var (min, max) = Box();
        bool Inside(Vec2 p) => p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y;
        var doc = editor.Document;
        var (awayLines, awayPoints) = doc.UntouchableGeometry();
        var points = doc.Points.Where(p => !awayPoints.Contains(p.Id) && Inside(p.Position)).Select(p => p.Id).ToArray();
        var lines = doc.Lines.Where(l => !awayLines.Contains(l.Id) && doc.LinePolyline(l).All(Inside)).Select(l => l.Id).ToArray();
        editor.SelectMany(points, lines, add);
        var dimensions = doc.DimensionsInside(min, max);
        if (dimensions.Count > 0) editor.SelectDimensions(dimensions, add: true);
    }

    private (Vec2 Min, Vec2 Max) Box() =>
        (new Vec2(Math.Min(pressWorld.X, currentWorld.X), Math.Min(pressWorld.Y, currentWorld.Y)),
         new Vec2(Math.Max(pressWorld.X, currentWorld.X), Math.Max(pressWorld.Y, currentWorld.Y)));

    public void Cancel()
    {
        mode = Drag.None;
        moved = false;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (!moved) return;
        if (mode == Drag.Box)
        {
            dc.DrawRectangle(BoxFill, Preview.Pen, new Rect(Preview.P(pressScreen), Preview.P(currentScreen)));
            return;
        }
        if (Delta() is not { } d) return;
        var doc = editor.Document;
        if (mode == Drag.Line && doc.FindLine(dragId) is not null)
        {
            // Cómo quedará todo: la línea movida y las que la siguen por compartir sus puntos.
            var (id, delta) = (dragId, d);
            if (delta.Length > LineEdits.SameSpotMm)
                previews.Draw(dc, v, doc, $"{id}|{delta.X:0.##}|{delta.Y:0.##}", pd => LineEdits.Translate(pd, id, delta));
            Preview.LabelAt(dc, v, currentWorld, $"Δx {Units.Format(d.X)}  Δy {Units.Format(d.Y)} {Units.Symbol}");
            return;
        }
        if (mode != Drag.Point || doc.FindPoint(dragId) is not { } point) return;
        var target = point.Position + d;
        PatternDocument preview;
        try
        {
            preview = doc.WithPointAt(dragId, target);
        }
        catch (ArgumentException)
        {
            return;
        }
        foreach (var l in preview.Lines.Where(l => l.Uses(dragId)))
            Preview.Polyline(dc, v, preview.LinePolyline(l), Preview.Pen);
        foreach (var piece in preview.Pieces.Where(pc => preview.Lines.Any(l => l.Uses(dragId) && pc.UsesLine(l.Id))))
        {
            try
            {
                var cut = preview.PieceCutLine(piece);
                Preview.Polyline(dc, v, [.. cut, cut[0]], Preview.Pen);
                if (preview.OtherHalf(piece) is { Count: > 0 } other) Preview.Polyline(dc, v, [.. other, other[0]], Preview.Pen);
            }
            catch (ArgumentException)
            {
            }
        }
        Preview.Marker(dc, v, target);
        Preview.LabelAt(dc, v, target, $"Δx {Units.Format(d.X)}  Δy {Units.Format(d.Y)} {Units.Symbol}");
    }

    private static readonly Brush BoxFill = Frozen(Color.FromArgb(0x18, 0x1F, 0xA3, 0x9A));

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
