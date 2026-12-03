using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Medir distancia: dos clics (con imán a puntos). No crea nada.</summary>
internal sealed class MeasureTool(Editor editor, Func<ViewTransform> view, Action<string> showResult) : ITool
{
    private Vec2? start;
    private Vec2 cursor;

    public bool DragAsTwoClicks => true;

    public string Hint => start is null
        ? "Medir: haz clic en una línea para ver su largo, o en dos sitios para medir la distancia"
        : "Medir: haz clic en el segundo sitio (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var p = Snap(screenPx, worldMm);
        if (start is not { } a)
        {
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
        showResult("Distancia: " + Describe(a, p));
        start = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm);

    public void Cancel() => start = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Preview.Polyline(dc, v, [a, cursor], Preview.Pen);
        Preview.Label(dc, v.WorldToScreen(cursor), Describe(a, cursor), VisualTreeHelper.GetDpi(Application.Current.MainWindow).PixelsPerDip);
    }

    private static string Describe(Vec2 a, Vec2 b)
    {
        var (d, dx, dy) = Construct.Measure(a, b);
        return $"{Units.Format(d)} {Units.Symbol}   (Δx {Units.Format(dx)}  Δy {Units.Format(dy)})";
    }

    private Vec2 Snap(Vec2 screenPx, Vec2 worldMm) => editor.HitPoint(screenPx, view())?.Position ?? worldMm;
}
