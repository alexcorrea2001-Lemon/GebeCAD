using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Arco (0.20). Por tres puntos: inicio, punto de paso y fin. Por centro y radio: clic en el centro y después el
/// radio y los ángulos (campo vacío = con el ratón; con todo escrito, el clic en el centro lo crea). Con
/// «Circunferencia completa», el centro y el radio bastan. Los ángulos van desde la horizontal, en sentido antihorario.
/// </summary>
internal sealed class ArcTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private readonly List<(int? ExistingId, Vec2 Position)> clicks = [];
    private double? radius;
    private double? startDeg;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Arco",
        ("Radio (cm, vacío = con el ratón)", ""),
        ("Ángulo inicial (°, vacío = con el ratón)", ""),
        ("Ángulo final (°, vacío = con el ratón)", ""))
    {
        OptionTexts = ["Por centro y radio (si no, por tres puntos)", "Circunferencia completa"],
        ButtonText = "Aplicar",
    };

    private bool ByCenter => Inputs.Options[0] || Inputs.Options[1];
    private bool FullCircle => Inputs.Options[1];

    public string Hint
    {
        get
        {
            if (!ByCenter)
                return clicks.Count switch
                {
                    0 => "Arco: haz clic en el inicio (o marca «Por centro y radio»)",
                    1 => "Arco: haz clic en un punto por donde pasa",
                    _ => "Arco: haz clic en el final · Esc cancela",
                };
            if (clicks.Count == 0) return FullCircle ? "Circunferencia: haz clic en el centro" : "Arco: haz clic en el centro";
            if (FullCircle) return "Circunferencia: haz clic para el radio (o escríbelo y pulsa Intro) · Esc cancela";
            return radius is null
                ? "Arco: haz clic donde empieza (da el radio y el ángulo inicial) · Esc cancela"
                : "Arco: haz clic donde acaba (gira en sentido antihorario) · Esc cancela";
        }
    }

    private (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm) => editor.Snap(screenPx, worldMm, view());

    private static double AngleOf(Vec2 center, Vec2 p) => Math.Atan2(p.Y - center.Y, p.X - center.X) * 180 / Math.PI;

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
            (radius, startDeg) = (r, a0);
            if (FullCircle ? r is not null : r is not null && a0 is not null && a1 is not null) Finish(a1);
            return;
        }
        var center = clicks[0].Position;
        if (FullCircle)
        {
            radius ??= center.DistanceTo(at.Position);
            Finish(null);
            return;
        }
        if (radius is null || startDeg is null)
        {
            radius ??= center.DistanceTo(at.Position);
            startDeg ??= AngleOf(center, at.Position);
            if (a1 is not null) Finish(a1);
            return;
        }
        Finish(a1 ?? AngleOf(center, at.Position));
    }

    /// <summary>Crea el arco (o la circunferencia) con el centro, el radio y los ángulos que ya se tienen.</summary>
    private void Finish(double? endDeg)
    {
        var (center, r) = (clicks[0].Position, radius!.Value);
        if (FullCircle) Run(() => Construct.Circle(center, r));
        else Run(() => Construct.ArcCenter(center, r, startDeg!.Value, endDeg!.Value));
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
        startDeg ??= a0;
        if (radius is null || (!FullCircle && (startDeg is null || a1 is null)))
        {
            report(FullCircle ? "Escribe el radio, o haz clic para darlo." : "Escribe el radio y los dos ángulos, o dalos con clics.");
            return;
        }
        Finish(a1);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm).Position;

    public void Cancel()
    {
        clicks.Clear();
        (radius, startDeg) = (null, null);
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
            Preview.LabelAt(dc, v, cursor, $"Radio {Units.Format(r)} {Units.Symbol}");
            return;
        }
        if (radius is null || startDeg is null)
        {
            Preview.Polyline(dc, v, [center, cursor], Preview.Pen);
            Preview.LabelAt(dc, v, cursor, $"Radio {Units.Format(center.DistanceTo(cursor))} {Units.Symbol} · {AngleOf(center, cursor):0.#}°");
            return;
        }
        var (rad, s0, s1) = (radius.Value, startDeg.Value, a1Field ?? AngleOf(center, cursor));
        previews.Draw(dc, v, doc, $"a|{s1:0.##}", _ => Construct.ArcCenter(center, rad, s0, s1));
        Preview.LabelAt(dc, v, cursor, $"De {s0:0.#}° a {s1:0.#}° · radio {Units.Format(rad)} {Units.Symbol}");
    }
}
