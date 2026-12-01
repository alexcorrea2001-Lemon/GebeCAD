using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Perpendicular: clic en la línea, en el sitio donde nace (si hay un punto de la línea cerca,
/// se usa ese punto), y después clic en el lado hacia el que sale.
/// </summary>
internal sealed class PerpendicularTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? lineId;
    private Vec2 basePos;
    private int? basePointId;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Perpendicular", ("Longitud (cm)", "10"));

    private LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Line is null
        ? "Perpendicular: haz clic en la línea, en el sitio donde nace"
        : "Perpendicular: haz clic en el lado hacia el que sale (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is not { } line)
        {
            var hitPoint = editor.HitPoint(screenPx, view());
            var hitLine = hitPoint is not null
                ? editor.Document.Lines.FirstOrDefault(l => l.Uses(hitPoint.Id)) ?? editor.HitLine(screenPx, view())
                : editor.HitLine(screenPx, view());
            if (hitLine is null)
            {
                report("Haz clic sobre una línea.");
                return;
            }
            lineId = hitLine.Id;
            basePointId = hitPoint is not null && hitLine.Uses(hitPoint.Id) ? hitPoint.Id : null;
            basePos = basePointId is int id
                ? editor.Document.FindPoint(id)!.Position
                : Polyline.Closest(editor.Document.LinePolyline(hitLine), worldMm).Point;
            editor.SelectLine(lineId);
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var length)) return;
        try
        {
            var command = Construct.Perpendicular(editor.Document, line, basePos, basePointId, length, worldMm);
            if (editor.TryExecute(command) is { } error) report(error);
            else
            {
                editor.SelectLine(command.CreatedLineIds[0]);
                lineId = null;
            }
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel() => lineId = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Line is not { } line) return;
        Preview.Marker(dc, v, basePos);
        if (!Inputs.TryGetMm(0, _ => { }, out var length) || length <= 0) return;
        try
        {
            var preview = Construct.Perpendicular(editor.Document, line, basePos, basePointId, length, cursor);
            Preview.Polyline(dc, v, [basePos, preview.NewPoints[^1]], Preview.Pen);
        }
        catch (ArgumentException)
        {
        }
    }
}
