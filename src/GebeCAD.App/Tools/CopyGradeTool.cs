using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Copiar escalado: clic en el punto de origen (con regla) y después en cada punto de destino.</summary>
internal sealed class CopyGradeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private int? sourceId;

    public ToolInputs Inputs { get; } = new("Copiar escalado") { OptionTexts = ["Invertir X (simetría izquierda-derecha)", "Invertir Y (simetría arriba-abajo)"] };

    public string Hint => sourceId is null
        ? "Copiar escalado: haz clic en el punto que ya tiene la regla"
        : "Copiar escalado: haz clic en cada punto que debe recibirla (Esc para elegir otro origen)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var hit = editor.HitPoint(screenPx, view());
        if (hit is null)
        {
            report("Haz clic sobre un punto.");
            return;
        }
        if (sourceId is not int source || editor.Document.FindPoint(source) is null)
        {
            if (hit.Grade is null)
            {
                report("Ese punto no tiene regla de escalado. Elige uno que la tenga.");
                return;
            }
            sourceId = hit.Id;
            editor.SelectPoint(hit.Id);
            return;
        }
        if (editor.TryExecute(new CopyGradeCommand(source, hit.Id, Inputs.Options[0], Inputs.Options[1])) is { } error) report(error);
        else showResult($"Regla copiada a {hit.Name}.");
    }

    public void Cancel() => sourceId = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (sourceId is int id && editor.Document.FindPoint(id) is { } p) Preview.Marker(dc, v, p.Position);
    }
}
