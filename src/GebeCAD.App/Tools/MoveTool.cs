using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Mover punto: clic en el punto y después el desplazamiento exacto.</summary>
internal sealed class MoveTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    public ToolInputs Inputs { get; } = new("Mover punto", ("Δx (cm)", "0"), ("Δy (cm)", "0")) { ButtonText = "Mover" };

    public string Hint => editor.SelectedPointId is null
        ? "Mover: haz clic en el punto que quieres mover"
        : "Mover: escribe el desplazamiento a la derecha (cm) y pulsa Intro";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm) =>
        editor.SelectPoint(editor.HitPoint(screenPx, view())?.Id);

    public void Submit()
    {
        if (editor.SelectedPointId is not int id)
        {
            report("Primero haz clic en el punto que quieres mover.");
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var dx) || !Inputs.TryGetMm(1, report, out var dy)) return;
        if (editor.TryExecute(new MovePointCommand(id, new Vec2(dx, dy))) is { } error) report(error);
    }
}
