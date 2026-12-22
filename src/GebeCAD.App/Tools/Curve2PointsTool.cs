using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Curva de 2 puntos: clic en el inicio, clic en el final (o largo y ángulo) y clic para lo que se abomba (o la
/// flecha escrita). Campo vacío = lo decide el ratón. Con todo escrito, Intro o «Aplicar» la crea.
/// </summary>
internal sealed class Curve2PointsTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int? ExistingId, Vec2 Position)? start;
    private (int? ExistingId, Vec2 Position)? end;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Curva 2 puntos",
        ("Largo (cm, vacío = con el ratón)", ""),
        ("Ángulo desde la horizontal (°, vacío = con el ratón)", ""),
        ("Flecha: lo que se abomba en el centro (cm, + a la izquierda, − a la derecha; vacío = con el ratón)", ""))
    {
        ButtonText = "Aplicar",
        Map = [(DataField.Dist, "largo"), (DataField.Ang, "ángulo"), null],
    };

    public string Hint => (start, end) switch
    {
        (null, _) => "Curva 2 puntos: haz clic en el inicio",
        (_, null) => "Curva 2 puntos: haz clic en el final (o escribe largo y ángulo)",
        _ => "Curva 2 puntos: mueve el ratón para abombarla y haz clic (o escribe la flecha y pulsa Intro) · Esc cancela",
    };

    private bool Gone((int? ExistingId, Vec2 Position)? c) => c is { ExistingId: int id } && editor.Document.FindPoint(id) is null;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Gone(start) || Gone(end)) (start, end) = (null, null);
        cursor = worldMm;
        if (start is null)
        {
            start = Snap(screenPx, worldMm);
            return;
        }
        if (end is null)
        {
            if (!TryEnd(Snap(screenPx, worldMm), out var e)) return;
            end = e;
            if (!Inputs.IsEmpty(2)) Create();
            return;
        }
        Create();
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = end is null ? Snap(screenPx, worldMm).Position : worldMm;

    public void Submit()
    {
        if (start is null)
        {
            report("Primero haz clic en el inicio de la curva.");
            return;
        }
        if (end is null)
        {
            if (Inputs.IsEmpty(0) || Inputs.IsEmpty(1))
            {
                report("Escribe el largo y el ángulo, o haz clic en el final de la curva.");
                return;
            }
            if (!TryEnd((null, cursor), out var e)) return;
            end = e;
        }
        if (Inputs.IsEmpty(2))
        {
            report("Escribe la flecha, o mueve el ratón para abombarla y haz clic.");
            return;
        }
        Create();
    }

    /// <summary>Final con largo y ángulo escritos (cada uno, si falta, lo pone el ratón).</summary>
    private bool TryEnd((int? ExistingId, Vec2 Position) mouse, out (int? ExistingId, Vec2 Position) e)
    {
        e = mouse;
        if (!Inputs.TryGetOptionalMm(0, report, out var length)) return false;
        double? angle = null;
        if (!Inputs.IsEmpty(1))
        {
            if (!Inputs.TryGetNumber(1, report, out var a)) return false;
            angle = a;
        }
        if (length is null && angle is null) return true;
        var s = start!.Value.Position;
        var d = mouse.Position - s;
        var deg = angle ?? Math.Atan2(d.Y, d.X) * 180 / Math.PI;
        var dir = Construct.EndAtAngle(Vec2.Zero, deg, 1);
        var len = length ?? Math.Abs(d.X * dir.X + d.Y * dir.Y);
        e = (null, Construct.EndAtAngle(s, deg, len));
        return true;
    }

    private void Create()
    {
        if (start is not { } a || end is not { } b) return;
        double bulge;
        if (Inputs.IsEmpty(2)) bulge = Construct.BulgeOf(a.Position, b.Position, cursor);
        else if (!Inputs.TryGetMm(2, report, out bulge)) return;
        GebeCAD.Core.Commands.AddGeometryCommand? command = null;
        if (EditRun.Run(editor, () => command = Construct.Curve2Points(a, b, bulge), report, _ => { }))
        {
            (start, end) = (null, null);
            if (command!.CreatedLineIds.Count > 0) editor.SelectLine(command.CreatedLineIds[0]);
        }
    }

    public void Finish() => (start, end) = (null, null);

    public void Cancel() => (start, end) = (null, null);

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Preview.Marker(dc, v, a.Position);
        var b = end?.Position ?? (TryEnd((null, cursor), out var e) ? e.Position : cursor);
        if (a.Position.DistanceTo(b) < 1e-6) return;
        var bulge = end is null ? 0
            : Inputs.IsEmpty(2) ? Construct.BulgeOf(a.Position, b, cursor)
            : Inputs.TryGetMm(2, _ => { }, out var typed) ? typed : 0;
        var mid = Construct.BulgePoint(a.Position, b, bulge);
        Preview.Polyline(dc, v, Math.Abs(bulge) < 1e-6 ? [a.Position, b] : CatmullRom.Sample([a.Position, mid, b], 24), Preview.Pen);
        var chord = a.Position.DistanceTo(b);
        Preview.LabelAt(dc, v, end is null ? b : mid,
            end is null ? $"{Units.Format(chord)} {Units.Symbol}" : $"Flecha {Units.Format(bulge)} {Units.Symbol} · cuerda {Units.Format(chord)} {Units.Symbol}");
    }

    private (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitPoint(screenPx, view()) is { } p ? (p.Id, p.Position) : (null, worldMm);
}
