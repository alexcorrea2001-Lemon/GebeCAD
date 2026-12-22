using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Paralela: clic en la línea y luego clic en el lado donde quieres la paralela.</summary>
internal sealed class ParallelTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? lineId;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Paralela",
        ("Distancia (cm, vacío = con el ratón)", ""),
        ("Número de copias (vacío = 1)", "")) { Map = [(DataField.Dist, "distancia"), null] };

    /// <summary>Copias escritas (1 si está vacío). Cada una a la distancia de la anterior.</summary>
    private int? Copies(Action<string> onError)
    {
        if (Inputs.IsEmpty(1)) return 1;
        if (Inputs.TryGetNumber(1, onError, out var n) && n >= 1 && n <= 100 && Math.Abs(n - Math.Round(n)) < 1e-9) return (int)Math.Round(n);
        onError("El número de copias debe ser un número entero entre 1 y 100.");
        return null;
    }

    public bool DragAsTwoClicks => lineId is null;

    /// <summary>Distancia: la escrita o, si no hay, la del ratón a la línea.</summary>
    private double? Distance(LineEntity line, Vec2 at, Action<string> onError)
    {
        if (Inputs.IsEmpty(0)) return Polyline.Closest(editor.Document.LinePolyline(line), at).Distance;
        return Inputs.TryGetMm(0, onError, out var d) ? d : null;
    }

    private LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Line is null
        ? "Paralela: haz clic en la línea o curva"
        : Inputs.IsEmpty(0)
            ? "Paralela: haz clic donde quieres la paralela (o escribe la distancia a la derecha) · Esc cancela"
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
        if (Distance(line, worldMm, report) is not double d || Copies(report) is not int copies) return;
        try
        {
            var command = Construct.Parallels(editor.Document, line, d, worldMm, copies);
            if (editor.TryExecute(command) is { } error) report(error);
            else
            {
                // Hecha la paralela, se vuelve a empezar: así no se apilan copias en el mismo sitio.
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
        Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        if (Distance(line, cursor, _ => { }) is not double d || d <= 0) return;
        var copies = Copies(_ => { }) ?? 1;
        try
        {
            var preview = Construct.Parallels(editor.Document, line, d, cursor, copies);
            var each = preview.NewPoints.Count / copies;
            for (var k = 0; k < copies; k++)
                Preview.Polyline(dc, v, GebeCAD.Core.Geometry.LineGeometry.Sample(preview.NewPoints.Skip(k * each).Take(each).ToArray(), line.Corners, 24), Preview.Pen);
            Preview.LabelAt(dc, v, cursor, copies == 1 ? $"{Units.Format(d)} {Units.Symbol}" : $"{copies} × {Units.Format(d)} {Units.Symbol}");
        }
        catch (ArgumentException)
        {
        }
    }
}
