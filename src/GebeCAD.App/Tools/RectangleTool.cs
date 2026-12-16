using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Rectángulo de ancho × alto: esquina con un clic, o escribiendo X e Y y pulsando «Crear».</summary>
internal sealed class RectangleTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private Vec2 cursor;

    private (int? Id, Vec2 Position)? first;

    public bool DragAsTwoClicks => first is null;

    public Vec2? Anchor => first?.Position;

    /// <summary>¿Se han escrito ancho y alto? Si no, el tamaño lo marca el ratón (esquina y esquina opuesta).</summary>
    private bool Sized => !Inputs.IsEmpty(0) && !Inputs.IsEmpty(1);

    public ToolInputs Inputs { get; } = new("Rectángulo", ("Ancho (cm, vacío = con el ratón)", ""), ("Alto (cm, vacío = con el ratón)", ""), ("Esquina X (cm)", "0"), ("Esquina Y (cm)", "0"))
    {
        ButtonText = "Aplicar",
        PositionField = 2,
    };

    public string Hint => Sized
        ? "Rectángulo: haz clic en la esquina inferior izquierda, o escribe X e Y y pulsa «Crear»"
        : first is null
            ? "Rectángulo: haz clic en una esquina (o escribe ancho y alto a la derecha)"
            : "Rectángulo: haz clic en la esquina opuesta (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var (id, corner) = editor.Snap(screenPx, worldMm, view());
        if (Sized)
        {
            Create(corner, id);
            return;
        }
        if (first is not { } a)
        {
            first = (id, corner);
            return;
        }
        var size = corner - a.Position;
        try
        {
            var command = Construct.Rectangle(a.Position, size.X, size.Y, a.Id);
            if (editor.TryExecute(command) is { } error) report(error);
            else
            {
                editor.ClearSelection();
                first = null;
            }
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void Cancel() => first = null;

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm);

    public void Submit()
    {
        if (!Sized)
        {
            report("Para crear con X e Y, escribe también el ancho y el alto.");
            return;
        }
        if (Inputs.TryGetMm(2, report, out var x) && Inputs.TryGetMm(3, report, out var y)) Create(new Vec2(x, y), null);
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (!Sized)
        {
            if (first is not { } a) return;
            var c = a.Position;
            var d = cursor - c;
            Preview.Polyline(dc, v, [c, new Vec2(cursor.X, c.Y), cursor, new Vec2(c.X, cursor.Y), c], Preview.Pen);
            Preview.LabelAt(dc, v, cursor, $"{Units.Format(Math.Abs(d.X))} × {Units.Format(Math.Abs(d.Y))} {Units.Symbol}");
            return;
        }
        if (!Size(_ => { }, out var w, out var h)) return;
        Preview.Polyline(dc, v, [cursor, cursor + new Vec2(w, 0), cursor + new Vec2(w, h), cursor + new Vec2(0, h), cursor], Preview.Pen);
        Preview.LabelAt(dc, v, cursor + new Vec2(w, 0), $"{Units.Format(Math.Abs(w))} × {Units.Format(Math.Abs(h))} {Units.Symbol}");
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
