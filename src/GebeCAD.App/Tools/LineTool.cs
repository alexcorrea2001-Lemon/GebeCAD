using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Línea: clic en el inicio y clic en el final, en cualquier sitio (con imán a los puntos). Sigue
/// encadenando desde el último punto hasta pulsar Esc, Intro o clic derecho. Mayús: ángulos de 45°.
/// Con «Longitud», el segundo clic solo da la dirección.
/// </summary>
internal sealed class LineTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int? ExistingId, Vec2 Position)? start;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Línea", ("Longitud fija (cm, opcional)", ""));

    public bool UsesFinish => true;

    public string Hint => start is null
        ? "Línea: haz clic en el inicio (sobre un punto o en cualquier sitio)"
        : "Línea: haz clic en el final. Sigue encadenando; Esc, Intro o clic derecho para terminar. Mayús: ángulos de 45°";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var snapped = editor.Snap(screenPx, worldMm, view());
        if (start is not { } a || (a.ExistingId is int id && editor.Document.FindPoint(id) is null))
        {
            start = snapped;
            return;
        }
        if (!Inputs.TryGetOptionalMm(0, report, out var fixedLength)) return;
        var end = Target(a, snapped, fixedLength);
        try
        {
            var command = Construct.Line(a, end);
            if (editor.TryExecute(command) is { } error)
            {
                report(error);
                return;
            }
            var line = editor.Document.FindLine(command.CreatedLineIds[0])!;
            editor.SelectLine(line.Id);
            start = (line.EndPointId, editor.Document.FindPoint(line.EndPointId)!.Position);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.Snap(screenPx, worldMm, view()).Position;

    public void Finish() => start = null;

    public void Cancel() => start = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Inputs.TryGetOptionalMm(0, _ => { }, out var fixedLength);
        var end = Target(a, (null, cursor), fixedLength).Position;
        Preview.Polyline(dc, v, [a.Position, end], Preview.Pen);
        Preview.Marker(dc, v, a.Position);
        var d = end - a.Position;
        var angle = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
        Preview.LabelAt(dc, v, end, $"{Units.Format(d.Length)} {Units.Symbol} · {angle:0.#}°");
    }

    /// <summary>Final de la línea: con Mayús a 45°, y con longitud fija si se ha escrito.</summary>
    private static (int? ExistingId, Vec2 Position) Target((int? ExistingId, Vec2 Position) a, (int? ExistingId, Vec2 Position) b, double? fixedLength)
    {
        var constrained = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (!constrained && fixedLength is null) return b;
        var to = constrained ? Editor.ConstrainAngle(a.Position, b.Position) : b.Position;
        if (fixedLength is double len && (to - a.Position).Length > 1e-9)
            to = a.Position + (to - a.Position) * (len / (to - a.Position).Length);
        return (null, to);
    }
}
