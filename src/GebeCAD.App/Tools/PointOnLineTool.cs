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

    public ToolInputs Inputs { get; } = new("Punto en línea",
        ("Distancia (cm o %, vacío = donde hagas clic)", ""),
        ("Número de puntos (vacío = 1)", "")) { OptionTexts = ["Es un porcentaje (%) de la línea"] };

    public string Hint => !Inputs.IsEmpty(1) && Inputs.IsEmpty(0)
        ? "Punto en línea: haz clic en la línea para repartir los puntos en partes iguales"
        : Inputs.IsEmpty(0)
        ? "Punto en línea: haz clic en la línea donde quieres el punto (o escribe una distancia a la derecha)"
        : "Punto en línea: haz clic en la línea, cerca del extremo desde el que se mide la distancia";

    private Vec2 hoverWorld;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var line = editor.HitLine(screenPx, view());
        if (line is null)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (Build(line, FromStart(line, worldMm), report, worldMm) is not { } command) return;
        if (editor.TryExecute(command) is { } error) report(error);
        else editor.SelectPoint(command.CreatedPointIds[0]);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        hover = editor.HitLine(screenPx, view());
        hoverWorld = worldMm;
        if (hover is not null) hoverFromStart = FromStart(hover, worldMm);
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (PopupLine is { } popupLine && editor.Document.FindLine(popupLine.Id) is not null)
        {
            var fromStart = FromStartOverride ?? true;
            var target = Build(popupLine, fromStart, _ => { })?.NewPoints[0];
            Preview.DirectionArrow(dc, v, editor.Document.LinePolyline(popupLine), fromStart, target);
            if (Build(popupLine, fromStart, _ => { }) is { NewPoints.Count: > 1 } many)
                foreach (var p in many.NewPoints) Preview.Marker(dc, v, p);
            return;
        }
        if (hover is null || editor.Document.FindLine(hover.Id) is null) return;
        Preview.Marker(dc, v, editor.Document.FindPoint(hoverFromStart ? hover.StartPointId : hover.EndPointId)!.Position);
        if (Build(hover, hoverFromStart, _ => { }, hoverWorld) is { NewPoints.Count: > 1 } several)
        {
            foreach (var p in several.NewPoints) Preview.Marker(dc, v, p);
            Preview.LabelAt(dc, v, several.NewPoints[^1], $"{several.NewPoints.Count} puntos");
        }
        else if (Build(hover, hoverFromStart, _ => { }, hoverWorld) is { } preview)
        {
            var at = preview.NewPoints[0];
            Preview.Marker(dc, v, at);
            var poly = editor.Document.LinePolyline(hover);
            var along = Polyline.Closest(poly, at).Along;
            var from = hoverFromStart ? along : Polyline.Length(poly) - along;
            Preview.LabelAt(dc, v, at, $"{Units.Format(from)} {Units.Symbol} desde {(hoverFromStart ? "Ini" : "Fin")}");
        }
    }

    private GebeCAD.Core.Commands.AddGeometryCommand? Build(LineEntity line, bool fromStart, Action<string> onError, Vec2? clicked = null)
    {
        try
        {
            if (Count(onError) is not int count) return null;
            if (count > 1)
            {
                // Varios puntos: vacío = partes iguales; con valor = cada tantos cm (o %) desde el extremo.
                if (Inputs.IsEmpty(0)) return Construct.PointsOnLine(editor.Document, line, fromStart, null, count);
                if (Inputs.Option)
                    return Inputs.TryGetNumber(0, onError, out var p) ? Construct.PointsOnLine(editor.Document, line, fromStart, editor.Document.LineLength(line) * p / 100, count) : null;
                return Inputs.TryGetMm(0, onError, out var step) ? Construct.PointsOnLine(editor.Document, line, fromStart, step, count) : null;
            }
            // Sin valor: el punto va donde se hace clic (medido desde el extremo más cercano).
            if (Inputs.IsEmpty(0) && PopupLine is null && clicked is { } c)
            {
                var poly = editor.Document.LinePolyline(line);
                var along = Polyline.Closest(poly, c).Along;
                return Construct.PointOnLine(editor.Document, line, fromStart, fromStart ? along : Polyline.Length(poly) - along);
            }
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

    /// <summary>Número de puntos escrito (1 si está vacío).</summary>
    private int? Count(Action<string> onError)
    {
        if (Inputs.IsEmpty(1)) return 1;
        if (Inputs.TryGetNumber(1, onError, out var n) && n >= 1 && n <= 100 && Math.Abs(n - Math.Round(n)) < 1e-9) return (int)Math.Round(n);
        onError("El número de puntos debe ser un número entero entre 1 y 100.");
        return null;
    }

    public bool MeasuresFromStart => FromStartOverride ?? hoverFromStart;

    public double? Live(GebeCAD.Core.Input.DataField field) =>
        LineLive.Of(editor.Document, PopupLine ?? hover, MeasuresFromStart, Inputs, PopupLine is null ? hoverWorld : null, field);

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
        if (Inputs.IsEmpty(0)) FromStartOverride = null;
        PopupLine = null;
    }

    private bool FromStart(LineEntity line, Vec2 worldMm) => FromStartOverride ?? NearestIsStart(line, worldMm);
}
