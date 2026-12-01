using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Intersección: clic en una línea y luego en otra, cerca del cruce.</summary>
internal sealed class IntersectionTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? firstId;

    private LineEntity? First => firstId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => First is null
        ? "Intersección: haz clic en la primera línea"
        : "Intersección: haz clic en la segunda línea, cerca del cruce (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var line = editor.HitLine(screenPx, view());
        if (line is null)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (First is not { } first)
        {
            firstId = line.Id;
            editor.SelectLine(line.Id);
            return;
        }
        try
        {
            var command = Construct.Intersection(editor.Document, first, line, worldMm);
            if (editor.TryExecute(command) is { } error)
            {
                report(error);
                return;
            }
            firstId = null;
            editor.SelectPoint(command.CreatedPointIds[0]);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void Cancel() => firstId = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (First is { } first) Preview.Polyline(dc, v, editor.Document.LinePolyline(first), Preview.Highlight);
    }
}
