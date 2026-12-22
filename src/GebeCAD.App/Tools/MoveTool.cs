using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Mover punto: clic en el punto, el punto sigue al ratón y clic donde va (o arrastrarlo). Con Δx / Δy
/// escritos, Intro lo mueve esa distancia exacta.
/// </summary>
internal sealed class MoveTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? pointId;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Mover punto", ("Δx (cm)", ""), ("Δy (cm)", "")) { Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical")], ButtonText = "Aplicar" };

    public bool DragAsTwoClicks => pointId is null;

    private PointEntity? Point => pointId is int id ? editor.Document.FindPoint(id) : null;

    public string Hint => Point is null
        ? "Mover punto: haz clic en el punto que quieres mover"
        : "Mover punto: haz clic donde va (Mayús: horizontal o vertical), o escribe Δx y Δy y pulsa Intro · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Point is not { } p)
        {
            var hit = editor.HitPoint(screenPx, view());
            if (hit is null)
            {
                report("Haz clic sobre un punto.");
                return;
            }
            pointId = hit.Id;
            editor.SelectPoint(hit.Id);
            return;
        }
        Move(p, Target(p, screenPx, worldMm) - p.Position);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (Point is { } p) cursor = Target(p, screenPx, worldMm);
    }

    /// <summary>Destino con imán a otros puntos (no a sí mismo) y Mayús para horizontal o vertical.</summary>
    private Vec2 Target(PointEntity p, Vec2 screenPx, Vec2 worldMm)
    {
        var (id, at) = editor.Snap(screenPx, worldMm, view());
        if (id == p.Id) at = worldMm;
        return Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Editor.ConstrainAngle(p.Position, at) : at;
    }

    /// <summary>Valores exactos sobre un punto: lo elige y lo mueve.</summary>
    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPoint(screenPx, view()) is { } p)
        {
            pointId = p.Id;
            editor.SelectPoint(p.Id);
        }
        Submit();
    }

    public void Submit()
    {
        var p = Point ?? editor.SelectedPoint;
        if (p is null)
        {
            report("Primero haz clic en el punto que quieres mover.");
            return;
        }
        if (Inputs.IsEmpty(0) && Inputs.IsEmpty(1))
        {
            report("Escribe Δx y Δy, o haz clic en el lienzo donde va el punto.");
            return;
        }
        var dx = 0.0;
        var dy = 0.0;
        if (!Inputs.IsEmpty(0) && !Inputs.TryGetMm(0, report, out dx)) return;
        if (!Inputs.IsEmpty(1) && !Inputs.TryGetMm(1, report, out dy)) return;
        Move(p, new Vec2(dx, dy));
    }

    private void Move(PointEntity p, Vec2 delta)
    {
        if (delta.Length <= 1e-9)
        {
            report("El punto ya está ahí.");
            return;
        }
        if (editor.TryExecute(new MovePointCommand(p.Id, delta)) is { } error) report(error);
        else pointId = null;
    }

    public void Cancel() => pointId = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Point is not { } p) return;
        PatternDocument preview;
        try
        {
            preview = editor.Document.WithPointAt(p.Id, cursor);
        }
        catch (ArgumentException)
        {
            return;
        }
        foreach (var l in preview.Lines.Where(l => l.Uses(p.Id)))
            Preview.Polyline(dc, v, preview.LinePolyline(l), Preview.Pen);
        Preview.Marker(dc, v, cursor);
        var d = cursor - p.Position;
        Preview.LabelAt(dc, v, cursor, $"Δx {Units.Format(d.X)}  Δy {Units.Format(d.Y)} {Units.Symbol}");
    }
}
