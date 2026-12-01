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

    public string Hint => start is null
        ? "Medir: haz clic en el primer punto"
        : "Medir: haz clic en el segundo punto (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var p = Snap(screenPx, worldMm);
        if (start is not { } a)
        {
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
        return $"{InputParser.FormatCm(d)} cm   (Δx {InputParser.FormatCm(dx)}  Δy {InputParser.FormatCm(dy)})";
    }

    private Vec2 Snap(Vec2 screenPx, Vec2 worldMm) => editor.HitPoint(screenPx, view())?.Position ?? worldMm;
}
