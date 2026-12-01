using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

internal sealed class SelectTool(Editor editor, Func<ViewTransform> view) : ITool
{
    public string Hint => "Seleccionar: haz clic en un punto o una línea. Rueda: zoom · botón central o espacio + arrastrar: desplazar";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPoint(screenPx, view()) is { } p) editor.SelectPoint(p.Id);
        else if (editor.HitLine(screenPx, view()) is { } l) editor.SelectLine(l.Id);
        else editor.ClearSelection();
    }
}
