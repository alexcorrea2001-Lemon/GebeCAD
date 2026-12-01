using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Rectángulo de ancho × alto: esquina con un clic, o escribiendo X e Y y pulsando «Crear».</summary>
internal sealed class RectangleTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Rectángulo", ("Ancho (cm)", "20"), ("Alto (cm)", "30"), ("Esquina X (cm)", "0"), ("Esquina Y (cm)", "0"))
    {
        ButtonText = "Crear en X, Y",
    };

    public string Hint => "Rectángulo: haz clic en la esquina inferior izquierda, o escribe X e Y y pulsa «Crear»";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var (id, corner) = editor.Snap(screenPx, worldMm, view());
        Create(corner, id);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm);

    public void Submit()
    {
        if (Inputs.TryGetMm(2, report, out var x) && Inputs.TryGetMm(3, report, out var y)) Create(new Vec2(x, y), null);
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (!Size(_ => { }, out var w, out var h)) return;
        Preview.Polyline(dc, v, [cursor, cursor + new Vec2(w, 0), cursor + new Vec2(w, h), cursor + new Vec2(0, h), cursor], Preview.Pen);
        Preview.LabelAt(dc, v, cursor + new Vec2(w, 0), $"{GebeCAD.Core.Input.InputParser.FormatCm(Math.Abs(w))} × {GebeCAD.Core.Input.InputParser.FormatCm(Math.Abs(h))} cm");
    }

    private void Create(Vec2 corner, int? cornerPointId)
    {
        if (!Size(report, out var w, out var h)) return;
        try
        {
            var command = Construct.Rectangle(corner, w, h, cornerPointId);
            if (editor.TryExecute(command) is { } error) report(error);
            else editor.ClearSelection();
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    private bool Size(Action<string> onError, out double w, out double h)
    {
        h = 0;
        return Inputs.TryGetMm(0, onError, out w) & Inputs.TryGetMm(1, onError, out h);
    }

    private Vec2 Snap(Vec2 screenPx, Vec2 worldMm) => editor.HitPoint(screenPx, view())?.Position ?? worldMm;
}
