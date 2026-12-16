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
/// Medir distancia: dos clics (con imán a puntos). Con «Dejar la cota dibujada» la medida se queda en el lienzo,
/// enlazada a los puntos (se actualiza si se mueven) y se guarda en el archivo. Mayús+clic en una cota la quita.
/// </summary>
internal sealed class MeasureTool(Editor editor, Func<ViewTransform> view, Action<string> showResult, Action<string> report) : ITool
{
    private DimensionEnd? start;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var inputs = new ToolInputs("Medir") { OptionTexts = ["Dejar la cota dibujada"] };
        inputs.Options[0] = true;
        return inputs;
    }

    public bool HasPopup => false;

    public bool DragAsTwoClicks => start is null;

    public string Hint => start is null
        ? "Medir: haz clic en una línea para ver su largo, o en dos sitios para medir la distancia (clic en una cota la elige; Supr la borra)"
        : "Medir: haz clic en el segundo sitio (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var p = Snap(screenPx, worldMm);
        if (start is not { } a)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                if (editor.Document.DimensionAt(worldMm, 6 / view().PixelsPerMm) is int index)
                {
                    if (editor.TryExecute(new RemoveDimensionCommand(index)) is { } error) report(error);
                }
                else report("Mayús+clic sobre una cota para quitarla.");
                return;
            }
            // Clic sobre una cota (lejos de los puntos): la elige; Supr la borra.
            if (editor.HitPoint(screenPx, view()) is null && editor.Document.DimensionAt(worldMm, 6 / view().PixelsPerMm) is int chosen)
            {
                editor.SelectDimensions([chosen], add: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                showResult("Cota elegida: pulsa Supr para borrarla.");
                return;
            }
            // Clic sobre una línea (lejos de sus puntos): su largo.
            if (editor.HitPoint(screenPx, view()) is null && editor.HitLine(screenPx, view()) is { } line)
            {
                showResult($"Largo de la línea: {Units.Format(editor.Document.LineLength(line))} {Units.Symbol}");
                editor.SelectLine(line.Id);
                return;
            }
            start = p;
            return;
        }
        start = null;
        showResult("Distancia: " + Describe(a.Position, p.Position));
        if (!Inputs.Options[0] || a.Position.DistanceTo(p.Position) <= 1e-6) return;
        if (editor.TryExecute(new AddDimensionCommand(new Dimension(a, p))) is { } failed) report(failed);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm).Position;

    public void Cancel() => start = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Preview.Polyline(dc, v, [a.Position, cursor], Preview.Pen);
        Preview.Label(dc, v.WorldToScreen(cursor), Describe(a.Position, cursor), VisualTreeHelper.GetDpi(Application.Current.MainWindow).PixelsPerDip);
    }

    private static string Describe(Vec2 a, Vec2 b)
    {
        var (d, dx, dy) = Construct.Measure(a, b);
        return $"{Units.Format(d)} {Units.Symbol}   (Δx {Units.Format(dx)}  Δy {Units.Format(dy)})";
    }

    /// <summary>Con imán a los puntos: el extremo queda enlazado al punto; si no, es un sitio suelto.</summary>
    private DimensionEnd Snap(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitPoint(screenPx, view()) is { } point ? new DimensionEnd(point.Id, point.Position) : new DimensionEnd(null, worldMm);
}
