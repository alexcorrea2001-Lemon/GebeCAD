using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

internal sealed class MoveTool(Editor editor, Func<ViewTransform> view) : ITool
{
    public string Hint => editor.SelectedPointId is null
        ? "Mover: haz clic en el punto que quieres mover"
        : "Mover: escribe el desplazamiento a la derecha (cm) y pulsa Intro";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm) =>
        editor.SelectPoint(editor.HitPoint(screenPx, view())?.Id);
}
