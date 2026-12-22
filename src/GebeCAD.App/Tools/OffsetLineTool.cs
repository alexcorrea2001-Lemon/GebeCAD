using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Línea con desplazamiento X/Y: clic sobre una línea (o en uno de sus puntos) para el inicio; el final sale del
/// inicio más ΔX y ΔY. Campo vacío = lo decide el ratón. «Invertir X / Y» cambian el signo de lo escrito.
/// Con los dos valores escritos, Intro o «Aplicar» crea la línea sin otro clic.
/// </summary>
internal sealed class OffsetLineTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int? ExistingId, Vec2 Position, int? OnLineId)? start;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Línea con desplazamiento",
        ("Desplazamiento X (cm, vacío = con el ratón)", ""),
        ("Desplazamiento Y (cm, vacío = con el ratón)", ""))
    {
        OptionTexts = ["Invertir X (hacia la izquierda)", "Invertir Y (hacia abajo)"],
        ButtonText = "Aplicar",
        Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical")],
    };

    public string Hint => start is null
        ? "Línea con desplazamiento: haz clic sobre una línea (o en uno de sus puntos) donde empieza"
        : Inputs.IsEmpty(0) || Inputs.IsEmpty(1)
            ? "Línea con desplazamiento: haz clic en el final, o escribe ΔX y ΔY y pulsa Intro (Esc cancela)"
            : "Línea con desplazamiento: pulsa Intro o «Aplicar» para crearla (o haz clic)";

    private bool StartIsGone(out (int? ExistingId, Vec2 Position, int? OnLineId) a)
    {
        a = start ?? default;
        return start is null
            || (a.ExistingId is int id && editor.Document.FindPoint(id) is null)
            || (a.OnLineId is int lineId && editor.Document.FindLine(lineId) is null);
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (StartIsGone(out var a))
        {
            var snapped = editor.SnapOnLine(screenPx, worldMm, view());
            if (snapped.ExistingId is null && snapped.OnLineId is null)
            {
                start = null;
                report("Haz clic sobre una línea o en uno de sus puntos: desde ahí se mide el desplazamiento.");
                return;
            }
            start = snapped;
            return;
        }
        cursor = worldMm;
        Create(a, worldMm);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Submit()
    {
        if (StartIsGone(out var a))
        {
            report("Primero haz clic sobre la línea donde empieza.");
            return;
        }
        if (Inputs.IsEmpty(0) && Inputs.IsEmpty(1))
        {
            report("Escribe ΔX y ΔY, o haz clic en el lienzo donde acaba la línea.");
            return;
        }
        Create(a, cursor);
    }

    private void Create((int? ExistingId, Vec2 Position, int? OnLineId) a, Vec2 mouse)
    {
        if (!Inputs.TryGetOptionalMm(0, report, out var dx) || !Inputs.TryGetOptionalMm(1, report, out var dy)) return;
        var end = Construct.OffsetEnd(a.Position, dx, dy, mouse, Inputs.Options[0], Inputs.Options[1]);
        if (EditRun.Run(editor, () => Construct.OffsetLine(a, end), report, _ => { })) start = null;
    }

    /// <summary>Valores exactos junto al cursor: el clic en esa posición; si aún no había inicio y ΔX y ΔY están escritos, crea la línea ya.</summary>
    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        var hadStart = !StartIsGone(out _);
        OnMouseDown(screenPx, worldMm);
        if (!hadStart && !StartIsGone(out var a) && !Inputs.IsEmpty(0) && !Inputs.IsEmpty(1)) Create(a, worldMm);
    }

    public void Finish() => start = null;

    public void Cancel() => start = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (StartIsGone(out var a)) return;
        Inputs.TryGetOptionalMm(0, _ => { }, out var dx);
        Inputs.TryGetOptionalMm(1, _ => { }, out var dy);
        var end = Construct.OffsetEnd(a.Position, dx, dy, cursor, Inputs.Options[0], Inputs.Options[1]);
        // Los dos tramos del desplazamiento (primero X, luego Y) y la línea que se va a crear.
        var corner = new Vec2(end.X, a.Position.Y);
        Preview.Polyline(dc, v, [a.Position, corner, end], Preview.Pen);
        Preview.Polyline(dc, v, [a.Position, end], Preview.Highlight);
        Preview.Marker(dc, v, a.Position);
        var d = end - a.Position;
        var (distance, angle) = Construct.OffsetMeasure(a.Position, end);
        // Recuadro de valores: inicio y fin en X/Y, el desplazamiento (con las inversiones ya puestas), distancia y ángulo.
        var inv = (Inputs.Options[0] ? "X" : "") + (Inputs.Options[1] ? "Y" : "");
        Preview.LabelAt(dc, v, end,
            $"Inicio  X {Units.Format(a.Position.X)}  Y {Units.Format(a.Position.Y)}\n"
            + $"Fin     X {Units.Format(end.X)}  Y {Units.Format(end.Y)}\n"
            + $"ΔX {Units.Format(d.X)} · ΔY {Units.Format(d.Y)} {Units.Symbol}" + (inv.Length > 0 ? $" (invertido {inv})" : "") + "\n"
            + $"{Units.Format(distance)} {Units.Symbol} · {angle:0.#}°");
    }
}
