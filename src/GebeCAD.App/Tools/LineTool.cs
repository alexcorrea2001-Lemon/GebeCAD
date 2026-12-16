using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Línea: clic en el inicio y clic en el final (o arrastrar), en cualquier sitio, con imán a los
/// puntos. Si un extremo cae sobre otra línea, esa línea se parte ahí y comparten el punto. Mayús: ángulos de 45°.
/// Con «Longitud», el segundo clic solo da la dirección.
/// </summary>
internal sealed class LineTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int? ExistingId, Vec2 Position, int? OnLineId)? start;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Línea",
        ("Longitud (cm, vacío = con el ratón)", ""),
        ("Ángulo desde la horizontal (°, vacío = con el ratón)", ""));

    public bool DragAsTwoClicks => start is null;

    public Vec2? Anchor => start?.Position;

    public string Hint => start is null
        ? "Línea: haz clic en el inicio (sobre un punto, sobre una línea o en cualquier sitio)"
        : "Línea: haz clic en el final (Mayús: ángulos de 45° · Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var snapped = editor.SnapOnLine(screenPx, worldMm, view());
        if (start is not { } a
            || (a.ExistingId is int id && editor.Document.FindPoint(id) is null)
            || (a.OnLineId is int lineId && editor.Document.FindLine(lineId) is null))
        {
            start = snapped;
            return;
        }
        if (!Inputs.TryGetOptionalMm(0, report, out var fixedLength) || !TryAngle(report, out var angle)) return;
        var end = Target(a, snapped, fixedLength, angle);
        try
        {
            var command = Construct.LineTouching(a, end);
            if (editor.TryExecute(command) is { } error)
            {
                report(error);
                return;
            }
            var created = command is SequenceCommand sequence ? (AddGeometryCommand)sequence.Steps[^1] : (AddGeometryCommand)command;
            var line = editor.Document.FindLine(created.CreatedLineIds[0])!;
            editor.SelectLine(line.Id);
            start = null;
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.SnapOnLine(screenPx, worldMm, view()).Position;

    public void Finish() => start = null;

    public void Cancel() => start = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Inputs.TryGetOptionalMm(0, _ => { }, out var fixedLength);
        TryAngle(_ => { }, out var fixedAngle);
        var end = Target(a, (null, cursor, null), fixedLength, fixedAngle).Position;
        Preview.Polyline(dc, v, [a.Position, end], Preview.Pen);
        Preview.Marker(dc, v, a.Position);
        var d = end - a.Position;
        var angle = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
        Preview.LabelAt(dc, v, end, $"{Units.Format(d.Length)} {Units.Symbol} · {angle:0.#}°");
    }

    /// <summary>Ángulo escrito (grados), o null si el campo está vacío.</summary>
    private bool TryAngle(Action<string> onError, out double? angle)
    {
        angle = null;
        if (Inputs.IsEmpty(1)) return true;
        if (!Inputs.TryGetNumber(1, onError, out var value)) return false;
        angle = value;
        return true;
    }

    /// <summary>
    /// Final de la línea: con ángulo escrito sale en esa dirección (la longitud, la escrita o la del ratón
    /// medida en esa dirección); si no, con Mayús a 45°, y con longitud fija si se ha escrito.
    /// </summary>
    private static (int? ExistingId, Vec2 Position, int? OnLineId) Target(
        (int? ExistingId, Vec2 Position, int? OnLineId) a, (int? ExistingId, Vec2 Position, int? OnLineId) b, double? fixedLength, double? angle)
    {
        if (angle is double deg)
        {
            var dir = Construct.EndAtAngle(Vec2.Zero, deg, 1);
            var len = fixedLength ?? Math.Abs((b.Position.X - a.Position.X) * dir.X + (b.Position.Y - a.Position.Y) * dir.Y);
            if (len < 1e-6) len = (b.Position - a.Position).Length;
            return (null, Construct.EndAtAngle(a.Position, deg, len), null);
        }
        var constrained = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (!constrained && fixedLength is null) return b;
        var to = constrained ? Editor.ConstrainAngle(a.Position, b.Position) : b.Position;
        if (fixedLength is double len2 && (to - a.Position).Length > 1e-9)
            to = a.Position + (to - a.Position) * (len2 / (to - a.Position).Length);
        return (null, to, null);
    }
}
