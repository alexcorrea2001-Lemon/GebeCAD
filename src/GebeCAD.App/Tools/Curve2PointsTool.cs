using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Curva de 2 puntos: clic en el inicio, clic en el final (o largo y ángulo) y clic por donde pasa. Va libre, a cualquier lado (0.53); también se puede
/// llevar recta por el centro, con su flecha, como «Along midpoint perpendicular» en AccuMark.
/// </summary>
internal sealed class Curve2PointsTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int Length = 0, Angle = 1, Way = 2, X = 3, Y = 4, Arrow = 5;

    private (int? ExistingId, Vec2 Position)? start;
    private (int? ExistingId, Vec2 Position)? end;
    private Vec2 cursor;

    // Primero hace falta dónde acaba; después, por dónde pasa.
    public ToolInputs Inputs { get; } = new("Curva 2 puntos",
        ("Largo (cm, vacío = con el ratón)", ""),
        ("Ángulo desde la horizontal (°, vacío = con el ratón)", ""),
        ("Cómo se curva", "0"),
        ("X desde el inicio (cm, vacío = con el ratón)", ""),
        ("Y desde el inicio (cm, vacío = con el ratón)", ""),
        ("Flecha: lo que se abomba en el centro (cm, + a la izquierda, − a la derecha; vacío = con el ratón)", ""))
    {
        ButtonText = "Aplicar",
        Map = [(DataField.Dist, "largo"), (DataField.Ang, "ángulo"), null, (DataField.X, "por dónde pasa, desde el inicio"), (DataField.Y, ""), null],
        Choices = [(Way, () => ["Libre: pasa por donde hagas clic", "Recta por el centro (flecha)"])],
        ShowIf =
        [
            (Length, x => x.Step == 0), (Angle, x => x.Step == 0),
            (X, x => x.Step == 1 && x.Choice(Way) == 0), (Y, x => x.Step == 1 && x.Choice(Way) == 0), (Arrow, x => x.Step == 1 && x.Choice(Way) == 1),
        ],
    };

    private bool Free => Inputs.Choice(Way) == 0;

    public Vec2? Anchor => start?.Position;

    public string Hint => (start, end) switch
    {
        (null, _) => "Curva 2 puntos: haz clic en el inicio",
        (_, null) => "Curva 2 puntos: haz clic en el final (o escribe largo y ángulo)",
        _ => Free ? "Curva 2 puntos: haz clic por donde pasa la curva, a cualquier lado (o escribe X e Y y pulsa Intro) · Esc cancela"
            : "Curva 2 puntos: mueve el ratón para abombarla y haz clic (o escribe la flecha y pulsa Intro) · Esc cancela",
    };

    private bool Gone((int? ExistingId, Vec2 Position)? c) => c is { ExistingId: int id } && editor.Document.FindPoint(id) is null;

    private void Set((int? ExistingId, Vec2 Position)? from, (int? ExistingId, Vec2 Position)? to)
    {
        (start, end) = (from, to);
        Inputs.Step = to is null ? 0 : 1;
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Gone(start) || Gone(end)) Set(null, null);
        cursor = worldMm;
        if (start is not { } a) Set(Snap(screenPx, worldMm), null);
        else if (end is not null) Create();
        else if (TryEnd(Snap(screenPx, worldMm), report, out var e)) Set(a, e);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = end is null ? Snap(screenPx, worldMm).Position : worldMm;

    public void Submit()
    {
        if (start is not { } a) report("Primero haz clic en el inicio de la curva.");
        else if (end is null)
        {
            if (Inputs.IsEmpty(Length) || Inputs.IsEmpty(Angle)) report("Escribe el largo y el ángulo, o haz clic en el final de la curva.");
            else if (TryEnd((null, cursor), report, out var e)) Set(a, e);
        }
        else if (Free ? Inputs.IsEmpty(X) && Inputs.IsEmpty(Y) : Inputs.IsEmpty(Arrow)) report(Free ? "Escribe X e Y, o haz clic por donde pasa la curva." : "Escribe la flecha, o mueve el ratón para abombarla y haz clic.");
        else Create();
    }

    /// <summary>Final con largo y ángulo escritos (cada uno, si falta, lo pone el ratón).</summary>
    private bool TryEnd((int? ExistingId, Vec2 Position) mouse, Action<string> onError, out (int? ExistingId, Vec2 Position) e)
    {
        e = mouse;
        if (!Inputs.TryGetOptionalMm(Length, onError, out var length)) return false;
        double? angle = null;
        if (!Inputs.IsEmpty(Angle))
        {
            if (!Inputs.TryGetNumber(Angle, onError, out var a)) return false;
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

    /// <summary>Por dónde pasa: lo escrito o el ratón.</summary>
    private Vec2? Through(Vec2 a, Vec2 b, Action<string> onError)
    {
        if (!Free)
        {
            if (Inputs.IsEmpty(Arrow)) return Construct.BulgePoint(a, b, Construct.BulgeOf(a, b, cursor));
            return Inputs.TryGetMm(Arrow, onError, out var bulge) ? Construct.BulgePoint(a, b, bulge) : null;
        }
        return Inputs.TryGetOptionalMm(X, onError, out var x) && Inputs.TryGetOptionalMm(Y, onError, out var y) ? a + DataEntry.Offset(x, y, cursor - a) : null;
    }

    private void Create()
    {
        if (start is not { } a || end is not { } b || Through(a.Position, b.Position, report) is not { } through) return;
        AddGeometryCommand? command = null;
        if (!EditRun.Run(editor, () => command = Construct.CurveThrough(a, b, through), report, _ => { })) return;
        Set(null, null);
        Inputs.ClearTyped();
        if (command!.CreatedLineIds.Count > 0) editor.SelectLine(command.CreatedLineIds[0]);
    }

    public void Finish() => Set(null, null);

    public void Cancel() => Set(null, null);

    public double? Live(DataField field)
    {
        if (start is not { } a) return null;
        if (end is not { } b)
        {
            if (!TryEnd((null, cursor), _ => { }, out var e)) return null;
            var d = e.Position - a.Position;
            return field switch { DataField.Dist => d.Length, DataField.Ang => Math.Atan2(d.Y, d.X) * 180 / Math.PI, _ => null };
        }
        if (Through(a.Position, b.Position, _ => { }) is not { } through) return null;
        return field switch { DataField.X => through.X - a.Position.X, DataField.Y => through.Y - a.Position.Y, _ => null };
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Preview.Marker(dc, v, a.Position);
        if (end is not { } b)
        {
            if (!TryEnd((null, cursor), _ => { }, out var e) || a.Position.DistanceTo(e.Position) < 1e-6) return;
            Preview.Polyline(dc, v, [a.Position, e.Position], Preview.Pen);
            Preview.LabelAt(dc, v, e.Position, $"{Units.Format(a.Position.DistanceTo(e.Position))} {Units.Symbol}");
            return;
        }
        Preview.Marker(dc, v, b.Position);
        if (Through(a.Position, b.Position, _ => { }) is not { } through) return;
        var straight = Polyline.Closest([a.Position, b.Position], through).Distance <= 1e-6 || through.DistanceTo(a.Position) <= 0.1 || through.DistanceTo(b.Position) <= 0.1;
        Preview.Polyline(dc, v, straight ? [a.Position, b.Position] : CatmullRom.Sample([a.Position, through, b.Position], 24), Preview.Pen);
        Preview.Marker(dc, v, through);
        var from = through - a.Position;
        Preview.LabelAt(dc, v, through, Free ? $"X {Units.Format(from.X)}  Y {Units.Format(from.Y)} {Units.Symbol}"
            : $"Flecha {Units.Format(Construct.BulgeOf(a.Position, b.Position, through))} {Units.Symbol}");
    }

    private (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitPoint(screenPx, view()) is { } p ? (p.Id, p.Position) : (null, worldMm);
}
