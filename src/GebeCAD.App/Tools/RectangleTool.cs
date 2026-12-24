using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Rectángulo (0.53, como en AccuMark): un clic en una esquina, que ya no se mueve, y otro en la contraria, o el ancho (X) y el alto (Y) escritos. Lo que
/// se escribe va hacia el lado donde está el ratón; lo que falte lo da él. Con las dos medidas ya escritas, basta un clic donde va la esquina.
/// </summary>
internal sealed class RectangleTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int Width = 0, Height = 1;

    private Vec2 cursor;
    private (int? Id, Vec2 Position)? first;

    public ToolInputs Inputs { get; } = new("Rectángulo", ("Ancho (cm, vacío = con el ratón)", ""), ("Alto (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.X, "ancho"), (DataField.Y, "alto")],
        ButtonText = "Aplicar",
    };

    public bool DragAsTwoClicks => first is null && !Sized;

    public Vec2? Anchor => first?.Position;

    /// <summary>¿Están escritas las dos medidas? Si no, lo que falta lo marca el ratón.</summary>
    private bool Sized => !Inputs.IsEmpty(Width) && !Inputs.IsEmpty(Height);

    public string Hint => (first is null, Sized) switch
    {
        (true, false) => "Rectángulo: haz clic en una esquina",
        (true, true) => "Rectángulo: haz clic donde va la esquina de abajo a la izquierda; sale con las medidas escritas",
        (false, false) => "Rectángulo: haz clic en la esquina contraria, o escribe el ancho (X) y el alto (Y) · Esc cancela",
        _ => "Rectángulo: pulsa Intro o «Aplicar», o haz clic hacia el lado en el que va · Esc cancela",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var at = editor.Snap(screenPx, worldMm, view());
        cursor = at.Position;
        if (first is { } a) Create(a, cursor);
        else if (Sized) Create(at, cursor);
        else first = at;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.Snap(screenPx, worldMm, view()).Position;

    public void Submit()
    {
        if (first is not { } a) report("Primero haz clic en una esquina del rectángulo.");
        else if (Inputs.IsEmpty(Width) && Inputs.IsEmpty(Height)) report("Escribe el ancho (X) y el alto (Y), o haz clic en la esquina contraria.");
        else Create(a, cursor);
    }

    public void Cancel() => first = null;

    private Vec2? Sides(Vec2 from, Vec2 mouse, Action<string> onError) =>
        Inputs.TryGetOptionalMm(Width, onError, out var w) && Inputs.TryGetOptionalMm(Height, onError, out var h) ? DataEntry.RectangleSides(w, h, mouse - from) : null;

    private void Create((int? Id, Vec2 Position) corner, Vec2 mouse)
    {
        if (Sides(corner.Position, mouse, report) is not { } side) return;
        if (!EditRun.Run(editor, () => Construct.Rectangle(corner.Position, side.X, side.Y, corner.Id), report, _ => { })) return;
        editor.ClearSelection();
        // Lo escrito era para este; si se escribió antes de empezar, es para poner varios iguales.
        if (first is not null) Inputs.ClearTyped();
        first = null;
    }

    public double? Live(DataField field)
    {
        if (first is not { } a || Sides(a.Position, cursor, _ => { }) is not { } side) return null;
        return field switch { DataField.X => Math.Abs(side.X), DataField.Y => Math.Abs(side.Y), _ => null };
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is null && !Sized) return;
        var a = first?.Position ?? cursor;
        if (Sides(a, cursor, _ => { }) is not { } side) return;
        Preview.Marker(dc, v, a);
        Preview.Polyline(dc, v, [a, a + new Vec2(side.X, 0), a + side, a + new Vec2(0, side.Y), a], Preview.Pen);
        Preview.LabelAt(dc, v, a + side, $"{Units.Format(Math.Abs(side.X))} × {Units.Format(Math.Abs(side.Y))} {Units.Symbol}");
    }
}
