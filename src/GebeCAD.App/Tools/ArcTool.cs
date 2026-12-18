using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Arco (0.20; más fácil en 0.26). Se elige el modo con botones de opción: por tres puntos (inicio, paso y fin), por
/// centro y radio, o circunferencia completa. Por centro, el arco gira hacia donde mueves el ratón (horario o
/// antihorario) y Mayús lleva los ángulos de 15 en 15°. Campo vacío = con el ratón; con todo escrito, el clic en el
/// centro lo crea.
/// </summary>
internal sealed class ArcTool : ITool
{
    private readonly Editor editor;
    private readonly Func<ViewTransform> view;
    private readonly Action<string> report;
    private readonly PreviewCache previews = new();
    private readonly List<(int? ExistingId, Vec2 Position)> clicks = [];
    private double? radius;
    private ArcSweep? sweep;
    private Vec2 cursor;

    public ArcTool(Editor editor, Func<ViewTransform> view, Action<string> report)
    {
        (this.editor, this.view, this.report) = (editor, view, report);
        Inputs.SelectOption(0);
    }

    public ToolInputs Inputs { get; } = new("Arco",
        ("Radio (cm, vacío = con el ratón)", ""),
        ("Ángulo inicial (°, solo por centro; vacío = con el ratón)", ""),
        ("Ángulo final (°, solo por centro; vacío = con el ratón)", ""))
    {
        OptionTexts = ["Por tres puntos (inicio, un punto de paso y fin)", "Por centro y radio", "Circunferencia completa"],
        ExclusiveOptions = true,
        ButtonText = "Aplicar",
    };

    private int Mode => Math.Max(0, Inputs.SelectedOption);
    private bool ByCenter => Mode >= 1;
    private bool FullCircle => Mode == 2;

    private static bool Shift => (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0;

    public string Hint
    {
        get
        {
            if (!ByCenter)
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
            if (clicks.Count == 0) return "Arco por centro · paso 1 de 3: haz clic en el centro";
            return sweep is null
                ? "Arco por centro · paso 2 de 3: haz clic donde empieza (da el radio) · Mayús: de 15 en 15° · Esc cancela"
                : "Arco por centro · paso 3 de 3: lleva el ratón hacia donde quieres que gire y haz clic donde acaba · Mayús: de 15 en 15°";
        }
    }

    private (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm) => editor.Snap(screenPx, worldMm, view());

    private static double AngleOf(Vec2 center, Vec2 p) => Math.Atan2(p.Y - center.Y, p.X - center.X) * 180 / Math.PI;

    /// <summary>Ángulo del cursor desde el centro (con Mayús, redondeado a 15°).</summary>
    private double CursorAngle(Vec2 center, Vec2 p) => ArcSweep.Snap(AngleOf(center, p), Shift ? 15 : 0);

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

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var at = Snap(screenPx, worldMm);
        cursor = at.Position;
        if (!ByCenter)
        {
            clicks.Add(at);
            if (clicks.Count == 3) Run(() => Construct.ArcThrough(clicks[0], clicks[1], clicks[2]));
            return;
        }
        if (!Field(0, out var r) || !Field(1, out var a0) || !Field(2, out var a1)) return;
        if (clicks.Count == 0)
        {
            clicks.Add(at);
            radius = r;
            if (FullCircle ? r is not null : r is not null && a0 is not null && a1 is not null)
            {
                sweep = new ArcSweep(a0 ?? 0);
                Finish(a1);
            }
            return;
        }
        var center = clicks[0].Position;
        if (FullCircle)
        {
            radius ??= center.DistanceTo(at.Position);
            Finish(null);
            return;
        }
        if (sweep is null)
        {
            radius ??= center.DistanceTo(at.Position);
            sweep = new ArcSweep(a0 ?? CursorAngle(center, at.Position));
            if (a1 is not null) Finish(a1);
            return;
        }
        sweep.Follow(CursorAngle(center, at.Position));
        Finish(a1);
    }

    /// <summary>
    /// Giro final: con el ángulo final escrito, hacia él en el sentido en que se movía el ratón (antihorario si no se
    /// movía); sin escribir, lo que ha girado el ratón.
    /// </summary>
    private double SweepTo(double? endDeg)
    {
        if (endDeg is not double end) return sweep!.Sweep;
        var ccw = ((end - sweep!.StartDeg) % 360 + 360) % 360;
        return sweep.Sweep < 0 && ccw > 0 ? ccw - 360 : ccw;
    }

    /// <summary>Crea el arco (o la circunferencia) con el centro, el radio y los ángulos que ya se tienen.</summary>
    private void Finish(double? endDeg)
    {
        var (center, r) = (clicks[0].Position, radius!.Value);
        if (FullCircle) Run(() => Construct.Circle(center, r));
        else
        {
            var turn = SweepTo(endDeg);
            Run(() => Construct.ArcSweepFrom(center, r, sweep!.StartDeg, turn));
        }
    }

    private void Run(Func<ICommand> make)
    {
        if (EditRun.Run(editor, make, report, _ => { })) Cancel();
        else if (!ByCenter && clicks.Count == 3) clicks.RemoveAt(2);
    }

    public void Submit()
    {
        if (!ByCenter || clicks.Count == 0)
        {
            report(ByCenter ? "Primero haz clic en el centro." : "Haz clic en el inicio, en un punto de paso y en el final.");
            return;
        }
        if (!Field(0, out var r) || !Field(1, out var a0) || !Field(2, out var a1)) return;
        radius ??= r;
        if (sweep is null && (FullCircle || a0 is not null)) sweep = new ArcSweep(a0 ?? 0);
        if (radius is null || (!FullCircle && (sweep is null || a1 is null)))
        {
            report(FullCircle ? "Escribe el radio, o haz clic para darlo." : "Escribe el radio y los dos ángulos, o dalos con clics.");
            return;
        }
        Finish(a1);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        cursor = Snap(screenPx, worldMm).Position;
        if (ByCenter && !FullCircle && sweep is not null && clicks.Count > 0) sweep.Follow(CursorAngle(clicks[0].Position, cursor));
    }

    public void Cancel()
    {
        clicks.Clear();
        (radius, sweep) = (null, null);
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (clicks.Count == 0) return;
        Preview.Marker(dc, v, clicks[0].Position);
        var doc = editor.Document;
        if (!ByCenter)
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
        var center = clicks[0].Position;
        Field(0, out var rField);
        Field(2, out var a1Field);
        if (FullCircle)
        {
            var r = rField ?? center.DistanceTo(cursor);
            if (r > 0.5) previews.Draw(dc, v, doc, $"c|{r:0.###}", _ => Construct.Circle(center, r));
            Preview.Polyline(dc, v, [center, cursor], Preview.Pen);
            Preview.LabelAt(dc, v, cursor, $"Radio {Units.Format(r)} {Units.Symbol}");
            return;
        }
        if (sweep is null)
        {
            var angle = CursorAngle(center, cursor);
            var r = rField ?? center.DistanceTo(cursor);
            var start = center + new Vec2(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180)) * r;
            Preview.Polyline(dc, v, [center, start], Preview.Pen);
            Preview.LabelAt(dc, v, cursor, $"Radio {Units.Format(r)} {Units.Symbol} · empieza a {angle:0.#}°");
            return;
        }
        var (rad, s0, turn) = (radius!.Value, sweep.StartDeg, SweepTo(a1Field));
        Preview.Polyline(dc, v, [center, center + new Vec2(Math.Cos(s0 * Math.PI / 180), Math.Sin(s0 * Math.PI / 180)) * rad], Preview.Pen);
        if (Math.Abs(turn) >= 0.5) previews.Draw(dc, v, doc, $"a|{s0:0.##}|{turn:0.##}", _ => Construct.ArcSweepFrom(center, rad, s0, turn));
        var sense = turn >= 0 ? "antihorario" : "horario";
        Preview.LabelAt(dc, v, cursor, $"Gira {Math.Abs(turn):0.#}° ({sense}) · radio {Units.Format(rad)} {Units.Symbol}");
    }
}
