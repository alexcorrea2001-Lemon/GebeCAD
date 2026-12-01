using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;

namespace GebeCAD.App.Tools;

internal sealed class PointTool(Editor editor, Action<string> report) : ITool
{
    public string Hint => "Punto: haz clic donde quieras el punto, o escribe X e Y a la derecha y pulsa Intro";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var command = new AddPointCommand(worldMm);
        if (editor.TryExecute(command) is { } error) report(error);
        else editor.SelectPoint(command.CreatedId);
    }
}
