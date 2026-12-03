using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Paralela: clic en la línea y luego clic en el lado donde quieres la paralela.</summary>
internal sealed class ParallelTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? lineId;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Paralela", ("Distancia (cm)", "1"));

    private LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Line is null
        ? "Paralela: haz clic en la línea o curva"
        : "Paralela: haz clic en el lado donde la quieres (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is not { } line)
        {
            lineId = editor.HitLine(screenPx, view())?.Id;
            if (lineId is null) report("Haz clic sobre una línea.");
            else editor.SelectLine(lineId);
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var d)) return;
        try
        {
            var command = Construct.Parallel(editor.Document, line, d, worldMm);
            if (editor.TryExecute(command) is { } error) report(error);
            else editor.SelectLine(command.CreatedLineIds[0]);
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
        if (Line is not { } line || !Inputs.TryGetMm(0, _ => { }, out var d) || d <= 0) return;
        try
        {
            var preview = Construct.Parallel(editor.Document, line, d, cursor);
            var pts = preview.NewPoints;
            Preview.Polyline(dc, v, GebeCAD.Core.Geometry.LineGeometry.Sample(pts, line.Corners, 24), Preview.Pen);
        }
        catch (ArgumentException)
        {
        }
    }
}
