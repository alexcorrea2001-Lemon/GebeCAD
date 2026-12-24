using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Arco (0.20; más fácil en 0.26; inicio-centro-fin en 0.27). Se elige el modo con botones de opción: por tres puntos
/// (inicio, paso y fin), por inicio, centro y fin (el segundo punto es el centro, confirmado el 21 dic), o
/// circunferencia completa. Desde el centro, el arco gira hacia donde mueves el ratón (horario o antihorario) y Mayús
/// lleva el giro de 15 en 15°. Campo vacío = con el ratón.
/// </summary>
internal sealed class ArcTool : ITool
{
    private readonly Editor editor;
    private readonly Func<ViewTransform> view;
    private readonly Action<string> report;
    private readonly PreviewCache previews = new();
    private readonly List<(int? ExistingId, Vec2 Position)> clicks = [];
    private Vec2? center;
    private ArcSweep? sweep;
    private Vec2 cursor;

    public ArcTool(Editor editor, Func<ViewTransform> view, Action<string> report)
    {
        (this.editor, this.view, this.report) = (editor, view, report);
        Inputs.SelectOption(0);
    }

    public ToolInputs Inputs { get; } = new("Arco",
        ("Radio (cm, vacío = con el ratón)", ""),
        ("Giro (°, + antihorario, − horario; vacío = con el ratón)", ""))
    {
        OptionTexts = ["Por tres puntos (inicio, un punto de paso y fin)", "Por inicio, centro y fin", "Circunferencia completa"],
        ExclusiveOptions = true,
        ButtonText = "Aplicar",
        Map = [(DataField.Dist, "radio"), (DataField.Ang, "giro")],
        // Por tres puntos lo dicen los clics; la circunferencia entera solo tiene radio.
        ShowIf = [(0, x => x.SelectedOption != 0), (1, x => x.SelectedOption == 1)],
    };

    private int Mode => Math.Max(0, Inputs.SelectedOption);
    private bool ByThree => Mode == 0;
    private bool FullCircle => Mode == 2;

    private static bool Shift => (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0;

    public string Hint
    {
        get
        {
            if (ByThree)
                return clicks.Count switch
                {
                    0 => "Arco por tres puntos · paso 1 de 3: haz clic donde empieza",
                    1 => "Arco por tres puntos · paso 2 de 3: haz clic en un punto por donde pasa · Esc cancela",
                    _ => "Arco por tres puntos · paso 3 de 3: haz clic donde acaba · Esc cancela",
                };
            if (FullCircle)
                return clicks.Count == 0
                    ? "Circunferencia · paso 1 de 2: haz clic en el centro"
                    : "Circunferencia · paso 2 de 2: haz clic para dar el radio (o escríbelo y pulsa Intro) · Esc cancela";
            if (clicks.Count == 0) return "Arco por inicio, centro y fin · paso 1 de 3: haz clic donde empieza";
            return center is null
                ? "Arco por inicio, centro y fin · paso 2 de 3: haz clic en el centro (da el radio) · Esc cancela"
                : "Arco por inicio, centro y fin · paso 3 de 3: lleva el ratón hacia donde quieres que gire y haz clic donde acaba · Mayús: de 15 en 15°";
        }
    }

    private (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm) => editor.Snap(screenPx, worldMm, view());

    private static double AngleOf(Vec2 c, Vec2 p) => Math.Atan2(p.Y - c.Y, p.X - c.X) * 180 / Math.PI;

    private bool Field(int i, out double? value)
    {
        value = null;
        if (Inputs.IsEmpty(i)) return true;
        if (i == 0)
        {
            if (!Inputs.TryGetMm(0, report, out var mm)) return false;
            value = mm;
            return true;
        }
        if (!Inputs.TryGetNumber(i, report, out var n)) return false;
        value = n;
        return true;
    }

    /// <summary>Centro desde el inicio hacia <paramref name="toward"/>: a la distancia escrita en Radio, o en el clic.</summary>
    private static Vec2 CenterToward(Vec2 start, Vec2 toward, double? r)
    {
        var d = toward - start;
        return r is double rr && d.Length > 1e-9 ? start + d * (rr / d.Length) : toward;
    }

    /// <summary>El centro marcado; si después se escribe el radio, se corre hasta que lo cumpla (0.53).</summary>
    private Vec2? Middle
    {
        get
        {
            if (center is not { } c || clicks.Count == 0) return null;
            var typed = !Inputs.IsEmpty(0) && Inputs.TryGetMm(0, _ => { }, out var mm) ? mm : (double?)null;
            return CenterToward(clicks[0].Position, c, typed);
        }
    }

    /// <summary>Giro actual: con Mayús, de 15 en 15°.</summary>
    private double Turn => ArcSweep.Snap(sweep!.Sweep, Shift ? 15 : 0);

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var at = Snap(screenPx, worldMm);
        cursor = at.Position;
        if (ByThree)
        {
            clicks.Add(at);
            if (clicks.Count == 3) Run(() => Construct.ArcThrough(clicks[0], clicks[1], clicks[2]));
            return;
        }
        if (!Field(0, out var r) || !Field(1, out var turn)) return;
        if (FullCircle)
        {
            if (clicks.Count == 0)
            {
                clicks.Add(at);
                if (r is double typed) Run(() => Construct.Circle(clicks[0].Position, typed));
                return;
            }
            var c = clicks[0].Position;
            Run(() => Construct.Circle(c, r ?? c.DistanceTo(at.Position)));
            return;
        }
        if (clicks.Count == 0)
        {
            clicks.Add(at);
            return;
        }
        var start = clicks[0];
        if (Middle is not { } c0)
        {
            c0 = CenterToward(start.Position, at.Position, r);
            center = c0;
            sweep = new ArcSweep(AngleOf(c0, start.Position));
            if (turn is double t) Run(() => Construct.ArcStartCenter(start, c0, t));
            return;
        }
        sweep!.Follow(AngleOf(c0, at.Position));
        var final = turn ?? Turn;
        Run(() => Construct.ArcStartCenter(start, c0, final));
    }

    public void Submit()
    {
        if (ByThree)
        {
            report("Haz clic en el inicio, en un punto de paso y en el final.");
            return;
        }
        if (!Field(0, out var r) || !Field(1, out var turn)) return;
        if (FullCircle)
        {
            if (clicks.Count == 0 || r is not double rr)
            {
                report(clicks.Count == 0 ? "Primero haz clic en el centro." : "Escribe el radio, o haz clic para darlo.");
                return;
            }
            var c = clicks[0].Position;
            Run(() => Construct.Circle(c, rr));
            return;
        }
        if (clicks.Count == 0 || Middle is not { } c0 || turn is not double t)
        {
            report(clicks.Count == 0 ? "Primero haz clic donde empieza el arco." : center is null ? "Haz clic en el centro." : "Escribe el giro, o haz clic donde acaba.");
            return;
        }
        var start = clicks[0];
        Run(() => Construct.ArcStartCenter(start, c0, t));
    }

    private void Run(Func<ICommand> make)
    {
        if (EditRun.Run(editor, make, report, _ => { })) Cancel();
        else if (ByThree && clicks.Count == 3) clicks.RemoveAt(2);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        cursor = Snap(screenPx, worldMm).Position;
        if (!ByThree && !FullCircle && Middle is { } c) sweep?.Follow(AngleOf(c, cursor));
    }

    public double? Live(DataField field)
    {
        if (ByThree || clicks.Count == 0) return null;
        var from = clicks[0].Position;
        if (field == DataField.Dist) return FullCircle ? from.DistanceTo(cursor) : from.DistanceTo(Middle ?? cursor);
        return field == DataField.Ang && !FullCircle && Middle is not null ? Turn : null;
    }

    public void Cancel()
    {
        clicks.Clear();
        (center, sweep) = (null, null);
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (clicks.Count == 0) return;
        Preview.Marker(dc, v, clicks[0].Position);
        var doc = editor.Document;
        if (ByThree)
        {
            if (clicks.Count == 1)
            {
                Preview.Polyline(dc, v, [clicks[0].Position, cursor], Preview.Pen);
                return;
            }
            Preview.Marker(dc, v, clicks[1].Position);
            var (a, b, c) = (clicks[0], clicks[1], cursor);
            previews.Draw(dc, v, doc, $"3|{c}", _ => Construct.ArcThrough(a, b, (null, c)));
            return;
        }
        Field(0, out var rField);
        Field(1, out var turnField);
        if (FullCircle)
        {
            var cc = clicks[0].Position;
            var r = rField ?? cc.DistanceTo(cursor);
            if (r > 0.5) previews.Draw(dc, v, doc, $"c|{r:0.###}", _ => Construct.Circle(cc, r));
            Preview.Polyline(dc, v, [cc, cursor], Preview.Pen);
            Preview.LabelAt(dc, v, cursor, $"Radio {Units.Format(r)} {Units.Symbol}");
            return;
        }
        var start = clicks[0];
        if (Middle is not { } c0)
        {
            var guess = CenterToward(start.Position, cursor, rField);
            Preview.Polyline(dc, v, [start.Position, guess], Preview.Pen);
            Preview.Marker(dc, v, guess);
            Preview.LabelAt(dc, v, cursor, $"Centro · radio {Units.Format(start.Position.DistanceTo(guess))} {Units.Symbol}");
            return;
        }
        var turn = turnField ?? Turn;
        var rad = c0.DistanceTo(start.Position);
        Preview.Marker(dc, v, c0);
        Preview.Polyline(dc, v, [c0, start.Position], Preview.Pen);
        if (Math.Abs(turn) >= 0.5 && Math.Abs(turn) < 360 - 1e-6)
            previews.Draw(dc, v, doc, $"a|{start.Position}|{c0}|{turn:0.##}", _ => Construct.ArcStartCenter(start, c0, turn));
        var sense = turn >= 0 ? "antihorario" : "horario";
        Preview.LabelAt(dc, v, cursor, $"Gira {Math.Abs(turn):0.#}° ({sense}) · radio {Units.Format(rad)} {Units.Symbol}");
    }
}
