using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Rectángulo de ancho × alto: esquina con un clic, o escribiendo X e Y y pulsando «Crear».</summary>
internal sealed class RectangleTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private Vec2 cursor;

    private (int? Id, Vec2 Position)? first;

    public bool DragAsTwoClicks => first is null;

    public Vec2? Anchor => first?.Position;

    /// <summary>¿Se han escrito dos de las tres medidas (ancho, alto, diagonal)? Si no, el tamaño lo marca el ratón.</summary>
    private bool Sized => (Inputs.IsEmpty(0) ? 0 : 1) + (Inputs.IsEmpty(1) ? 0 : 1) + (Inputs.IsEmpty(4) ? 0 : 1) >= 2;

    public ToolInputs Inputs { get; } = new("Rectángulo", ("Ancho (cm, vacío = con el ratón)", ""), ("Alto (cm, vacío = con el ratón)", ""), ("Esquina X (cm)", "0"), ("Esquina Y (cm)", "0"), ("Diagonal (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.X, "ancho"), (DataField.Y, "alto"), null, null, (DataField.Dist, "diagonal")],
        ButtonText = "Aplicar",
        PositionField = 2,
    };

    public string Hint => Sized
        ? "Rectángulo: haz clic en la esquina inferior izquierda, o escribe la posición de la esquina y pulsa «Aplicar»"
        : first is null
            ? "Rectángulo: haz clic en una esquina (o escribe dos medidas a la derecha: ancho, alto o diagonal)"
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

    public double? Live(DataField field)
    {
        Vec2 d;
        if (Sized)
        {
            if (!Size(_ => { }, out var w, out var h)) return null;
            d = new Vec2(w, h);
        }
        else if (first is { } a) d = cursor - a.Position;
        else return null;
        return field switch { DataField.X => Math.Abs(d.X), DataField.Y => Math.Abs(d.Y), DataField.Dist => d.Length, _ => null };
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm);

    public void Submit()
    {
        if (!Sized)
        {
            report("Escribe dos de las tres medidas: ancho (X), alto (Y) o diagonal (Dist).");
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
        (w, h) = (0, 0);
        if (!Inputs.TryGetOptionalMm(0, onError, out var width) || !Inputs.TryGetOptionalMm(1, onError, out var height)
            || !Inputs.TryGetOptionalMm(4, onError, out var diagonal)) return false;
        try
        {
            if (DataEntry.RectangleSize(width, height, diagonal) is not { } size) return false;
            (w, h) = size;
            return true;
        }
        catch (ArgumentException e)
        {
            onError(e.Message);
            return false;
        }
    }

    private Vec2 Snap(Vec2 screenPx, Vec2 worldMm) => editor.HitPoint(screenPx, view())?.Position ?? worldMm;
}
