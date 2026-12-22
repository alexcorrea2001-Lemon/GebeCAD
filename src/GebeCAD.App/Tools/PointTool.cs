using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Punto: clic donde quieras. Si haces clic sobre una línea, el punto se pone exactamente en ella;
/// si haces clic sobre un punto que ya existe, se selecciona (no se duplica).
/// </summary>
internal sealed class PointTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private Vec2? preview;

    public double? Live(DataField field) => field switch { DataField.X => preview?.X, DataField.Y => preview?.Y, _ => null };

    public ToolInputs Inputs { get; } = new("Coordenadas del Punto", ("X (cm, vacío = con el ratón)", ""), ("Y (cm, vacío = con el ratón)", "")) { Map = [(DataField.X, "posición"), (DataField.Y, "posición")], ButtonText = "Aplicar", PositionField = 0 };

    public string Hint => "Punto: clic donde quieras (sobre una línea queda en ella), o escribe X e Y a la derecha y pulsa Intro";

    public void Submit()
    {
        if (Inputs.IsEmpty(0) || Inputs.IsEmpty(1))
        {
            report("Escribe X e Y, o haz clic donde quieres el punto.");
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var x) || !Inputs.TryGetMm(1, report, out var y)) return;
        var command = new AddPointCommand(new Vec2(x, y));
        if (editor.TryExecute(command) is { } error) report(error);
        else editor.SelectPoint(command.CreatedId);
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPoint(screenPx, view()) is { } existing)
        {
            editor.SelectPoint(existing.Id);
            report($"Ya hay un punto aquí ({existing.Name}); lo he seleccionado.");
            return;
        }
        var command = new AddPointCommand(Place(screenPx, worldMm));
        if (editor.TryExecute(command) is { } error) report(error);
        else editor.SelectPoint(command.CreatedId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) =>
        preview = editor.HitPoint(screenPx, view()) is null ? Place(screenPx, worldMm) : null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (preview is { } p) Preview.Marker(dc, v, p);
    }

    private Vec2 Place(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitLine(screenPx, view()) is { } line ? Polyline.Closest(editor.Document.LinePolyline(line), worldMm).Point : worldMm;
}
