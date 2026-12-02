using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Punto en línea: clic en la línea cerca del extremo desde el que se mide.</summary>
internal sealed class PointOnLineTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ILineMeasureTool
{
    private LineEntity? hover;
    private bool hoverFromStart;

    public ToolInputs Inputs { get; } = new("Punto en línea", ("Distancia (cm o %)", "5")) { OptionTexts = ["Es un porcentaje (%) de la línea"] };

    public string Hint => "Punto en línea: haz clic en la línea, cerca del extremo desde el que quieres medir";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var line = editor.HitLine(screenPx, view());
        if (line is null)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (Build(line, FromStart(line, worldMm), report) is not { } command) return;
        if (editor.TryExecute(command) is { } error) report(error);
        else editor.SelectPoint(command.CreatedPointIds[0]);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        hover = editor.HitLine(screenPx, view());
        if (hover is not null) hoverFromStart = FromStart(hover, worldMm);
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (PopupLine is { } popupLine && editor.Document.FindLine(popupLine.Id) is not null)
        {
            var fromStart = FromStartOverride ?? true;
            var target = Build(popupLine, fromStart, _ => { })?.NewPoints[0];
            Preview.DirectionArrow(dc, v, editor.Document.LinePolyline(popupLine), fromStart, target);
            return;
        }
        if (hover is null || editor.Document.FindLine(hover.Id) is null) return;
        Preview.Marker(dc, v, editor.Document.FindPoint(hoverFromStart ? hover.StartPointId : hover.EndPointId)!.Position);
        if (Build(hover, hoverFromStart, _ => { }) is { } preview) Preview.Marker(dc, v, preview.NewPoints[0]);
    }

    private GebeCAD.Core.Commands.AddGeometryCommand? Build(LineEntity line, bool fromStart, Action<string> onError)
    {
        try
        {
            if (Inputs.Option)
                return Inputs.TryGetNumber(0, onError, out var pct) ? Construct.PointOnLinePercent(editor.Document, line, fromStart, pct) : null;
            return Inputs.TryGetMm(0, onError, out var mm) ? Construct.PointOnLine(editor.Document, line, fromStart, mm) : null;
        }
        catch (ArgumentException e)
        {
            onError(e.Message);
            return null;
        }
    }

    public bool? FromStartOverride { get; set; }

    public LineEntity? PopupLine { get; set; }

    public LineEntity? LineAt(Vec2 screenPx) => editor.HitLine(screenPx, view());

    public bool NearestIsStart(LineEntity line, Vec2 worldMm)
    {
        var poly = editor.Document.LinePolyline(line);
        return Polyline.Closest(poly, worldMm).Along <= Polyline.Length(poly) / 2;
    }

    public void Cancel()
    {
        FromStartOverride = null;
        PopupLine = null;
    }

    private bool FromStart(LineEntity line, Vec2 worldMm) => FromStartOverride ?? NearestIsStart(line, worldMm);
}
