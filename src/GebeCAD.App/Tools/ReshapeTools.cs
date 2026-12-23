using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Líneas elegidas una detrás de otra, de una o de varias piezas (0.47): se numeran y se ve por dónde se unen las que no se tocan.</summary>
internal sealed class LinePicks
{
    private readonly List<int> lines = [];
    private PatternDocument? from;

    /// <summary>Las que siguen estando. Al abrir otro patrón, ninguna: sus líneas pueden llevar los mismos números.</summary>
    public IReadOnlyList<int> Of(PatternDocument doc)
    {
        if (!ReferenceEquals(from, doc)) lines.Clear();
        from = doc;
        lines.RemoveAll(id => doc.FindLine(id) is null);
        return lines;
    }

    /// <summary>Añade la línea, o la quita si ya estaba.</summary>
    public void Toggle(PatternDocument doc, int lineId)
    {
        Of(doc);
        if (!lines.Remove(lineId)) lines.Add(lineId);
    }

    public void Clear() => lines.Clear();

    public void Draw(DrawingContext dc, ViewTransform v, PatternDocument doc, bool numbers)
    {
        var all = Of(doc);
        for (var i = 0; i < all.Count; i++)
        {
            var poly = doc.LinePolyline(doc.FindLine(all[i])!);
            Preview.Polyline(dc, v, poly, Preview.Highlight);
            if (numbers && all.Count > 1) Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, $"{i + 1}");
        }
        if (all.Count > 1)
            foreach (var (from, to) in CurveReshape.Gaps(doc, all)) Preview.Polyline(dc, v, [from, to], Preview.Pen);
    }
}

/// <summary>Lo común de las dos herramientas que cambian una curva: elegir sus líneas, el punto y hacia dónde va.</summary>
internal abstract class ReshapeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    protected const int X = 0, Y = 1, Way = 2;

    private (int Version, string Key)? measured;
    private double? length;

    /// <summary>El punto que ya se está moviendo.</summary>
    protected abstract PointEntity? Moving { get; }

    public override Vec2? Anchor => Moving?.Position;

    /// <summary>El punto de esas líneas que hay bajo el ratón (donde se tocan dos piezas hay dos en el mismo sitio).</summary>
    protected int? PointOf(IReadOnlyList<int> lines, Vec2 screenPx)
    {
        var best = lines.SelectMany(l => Doc.FindLine(l)!.PointIds).Distinct().Select(id => (Id: id, Px: View.WorldToScreen(Doc.FindPoint(id)!.Position).DistanceTo(screenPx))).OrderBy(p => p.Px).FirstOrDefault();
        return best.Id != 0 && best.Px <= 12 ? best.Id : null;
    }

    /// <summary>Cuánto se mueve: lo escrito manda y lo demás lo da el ratón.</summary>
    protected Vec2 Shift(bool withMouse)
    {
        var from = Moving!.Position;
        var to = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && Inputs.Choice(Way) == 0 ? Editor.ConstrainAngle(from, Cursor) : Cursor;
        var mouse = withMouse ? to - from : Vec2.Zero;
        var (x, y) = (EditRun.OptionalMm(Inputs, X) ?? mouse.X, EditRun.OptionalMm(Inputs, Y) ?? mouse.Y);
        return Inputs.Choice(Way) switch { 1 => new Vec2(x, 0), 2 => new Vec2(0, y), _ => new Vec2(x, y) };
    }

    public override double? Live(DataField field)
    {
        if (Moving is null) return null;
        try
        {
            var d = Shift(withMouse: true);
            return field switch { DataField.X => d.X, DataField.Y => d.Y, DataField.Dist => d.Length, _ => null };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Lo que medirían esas líneas con el cambio (se calcula una vez por sitio del ratón); null si no se puede hacer.</summary>
    protected double? LengthAfter(string key, IReadOnlyList<int> lines, Func<PatternDocument, ICommand> make)
    {
        var now = (Doc.Version, key + "|" + Typed);
        if (measured == now) return length;
        measured = now;
        try
        {
            var copy = Doc.CloneForPreview();
            make(copy).Do(copy);
            length = CurveReshape.Length(copy, lines);
        }
        catch (ArgumentException)
        {
            length = null;
        }
        return length;
    }
}

/// <summary>Curva en varias piezas (0.47: «Reshape Curve»): una sisa o un escote hechos con varias piezas se retocan como una sola línea.</summary>
internal sealed class ReshapeCurveTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ReshapeTool(editor, view, report, note), ITool
{
    private const int StillStart = 3, StillEnd = 4;

    private readonly LinePicks picks = new();
    private bool ready;
    private int? pointId;

    public override ToolInputs Inputs { get; } = new("Curva en varias piezas", ("Δx (cm)", ""), ("Δy (cm)", ""), ("Hacia dónde", "0"),
        ("No cambian los primeros (cm, vacío = cambia todo)", ""), ("No cambian los últimos (cm, vacío = cambia todo)", ""))
    {
        Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), null, null, null],
        Choices = [(Way, () => ["En cualquier dirección", "En horizontal", "En vertical"])],
        ButtonText = "Aplicar",
    };

    protected override PointEntity? Moving => pointId is int id ? Doc.FindPoint(id) : null;

    public override bool HasPopup => false;

    public override bool UsesFinish => !ready;

    public override string Hint => !ready ? "Curva en varias piezas: haz clic en las líneas de la curva, en orden, y pulsa Intro (otro clic la quita)"
        : Moving is null ? "Curva en varias piezas: haz clic en el punto que se mueve · Esc para elegir otras líneas"
        : "Curva en varias piezas: haz clic donde va (Mayús: recto), o escribe Δx y Δy y pulsa Intro · Esc cancela";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (!ready)
        {
            if (LineUnder(screenPx) is { } line) picks.Toggle(Doc, line.Id);
            return;
        }
        if (Moving is null)
        {
            if (PointOf(picks.Of(Doc), screenPx) is int id) pointId = id;
            else Say("Haz clic en un punto de la curva.");
            return;
        }
        Apply(withMouse: true);
    }

    private ICommand Make(PatternDocument d, Vec2 shift) =>
        CurveReshape.Make(d, [.. picks.Of(Doc)], pointId!.Value, shift, EditRun.OptionalMm(Inputs, StillStart), EditRun.OptionalMm(Inputs, StillEnd));

    private void Apply(bool withMouse)
    {
        if (Run(() => Make(Doc, Shift(withMouse)))) pointId = null;
    }

    public override void Finish()
    {
        if (ready) return;
        if (picks.Of(Doc).Count == 0) Say("Haz clic en las líneas de la curva.");
        else ready = true;
    }

    public override void Submit()
    {
        if (!ready) Finish();
        else if (Moving is null) Say("Haz clic en el punto que se mueve.");
        else if (Inputs.IsEmpty(X) && Inputs.IsEmpty(Y)) Say("Escribe Δx y Δy, o haz clic donde va el punto.");
        else Apply(withMouse: false);
    }

    public void Leave()
    {
        pointId = null;
        Cancel();
    }

    /// <summary>Esc va hacia atrás: primero suelta el punto y luego, las líneas.</summary>
    public override void Cancel()
    {
        if (pointId is not null)
        {
            pointId = null;
            return;
        }
        ready = false;
        picks.Clear();
        Previews.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (!ready) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        picks.Draw(dc, v, Doc, numbers: !ready);
        var lines = picks.Of(Doc);
        if (lines.Count == 0) (ready, pointId) = (false, null);
        if (!ready) return;
        if (Moving is not { } point)
        {
            foreach (var id in lines.SelectMany(l => Doc.FindLine(l)!.PointIds).Distinct()) Preview.Marker(dc, v, Doc.FindPoint(id)!.Position);
            return;
        }
        Preview.Marker(dc, v, point.Position);
        var at = Cursor;
        Ghost(dc, v, $"{at}|{point.Id}", d => Make(d, Shift(withMouse: true)));
        var before = CurveReshape.Length(Doc, lines);
        if (LengthAfter($"{at}|{point.Id}", lines, d => Make(d, Shift(withMouse: true))) is double after)
            Preview.LabelAt(dc, v, at, $"Curva: {Units.Format(before)} → {Cm(after)}");
    }
}

/// <summary>
/// Sisa y manga (0.47: «Armhole/Sleevecap»): se elige la sisa (de una o varias piezas) y su punto, la copa de la manga y el suyo, y las dos se mueven a la
/// vez. Sin escribir cuánto, la copa crece lo mismo que la sisa.
/// </summary>
internal sealed class ArmholeSleeveTool : ReshapeTool, ITool
{
    public ArmholeSleeveTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : base(editor, view, report, note) => Inputs.Options[0] = true;

    private const int CapWay = 3, Percent = 4;

    private readonly LinePicks armhole = new(), cap = new();
    private int step;
    private int armPoint, capPoint;

    public override ToolInputs Inputs { get; } = new("Sisa y manga", ("Δx de la sisa (cm)", ""), ("Δy de la sisa (cm)", ""), ("La sisa se mueve", "0"), ("La copa se mueve", "0"),
        ("Cuánto se mueve la copa (% de la sisa; vacío = lo que haga falta para que crezca igual)", ""))
    {
        Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), null, null, null],
        Choices =
        [
            (Way, () => ["En cualquier dirección", "En horizontal", "En vertical"]),
            (CapWay, () => ["Hacia donde va la sisa", "Solo en horizontal", "Solo en vertical"]),
        ],
        OptionTexts = ["Si es una punta de la copa (la axila), mover las dos a la vez"],
        ButtonText = "Aplicar",
    };

    protected override PointEntity? Moving => step == 4 ? Doc.FindPoint(armPoint) : null;

    public override bool HasPopup => false;

    public override bool UsesFinish => step is 0 or 2;

    public override string Hint => step switch
    {
        0 => "Sisa y manga (1 de 5): haz clic en las líneas de la sisa, en orden, y pulsa Intro",
        1 => "Sisa y manga (2 de 5): haz clic en el punto de la sisa que se mueve · Esc vuelve atrás",
        2 => "Sisa y manga (3 de 5): haz clic en las líneas de la copa de la manga y pulsa Intro · Esc vuelve atrás",
        3 => "Sisa y manga (4 de 5): haz clic en el punto de la copa que acompaña a la sisa · Esc vuelve atrás",
        _ => "Sisa y manga (5 de 5): haz clic donde va el punto de la sisa, o escribe Δx y Δy y pulsa Intro · Esc vuelve atrás",
    };

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        switch (step)
        {
            case 0 or 2:
                if (LineUnder(screenPx) is not { } line) return;
                if (step == 2 && armhole.Of(Doc).Contains(line.Id)) Say("Esa línea es de la sisa: elige las de la manga.");
                else (step == 0 ? armhole : cap).Toggle(Doc, line.Id);
                return;
            case 1 or 3:
                if (PointOf((step == 1 ? armhole : cap).Of(Doc), screenPx) is not int id)
                {
                    Say(step == 1 ? "Haz clic en un punto de la sisa." : "Haz clic en un punto de la copa.");
                    return;
                }
                if (step == 1) armPoint = id;
                else capPoint = id;
                step++;
                return;
            default:
                Apply(withMouse: true);
                return;
        }
    }

    public override void Finish()
    {
        if (step is not (0 or 2)) return;
        if ((step == 0 ? armhole : cap).Of(Doc).Count == 0) Say(step == 0 ? "Haz clic en las líneas de la sisa." : "Haz clic en las líneas de la copa.");
        else step++;
    }

    public override void Submit()
    {
        if (step is 0 or 2) Finish();
        else if (Moving is null) Say("Haz clic en el punto que se mueve.");
        else if (Inputs.IsEmpty(X) && Inputs.IsEmpty(Y)) Say("Escribe Δx y Δy, o haz clic donde va el punto.");
        else Apply(withMouse: false);
    }

    private ICommand Make(PatternDocument d, Vec2 shift) => CurveReshape.ArmholeSleeve(d, new CurveGroup([.. armhole.Of(Doc)], armPoint), new CurveGroup([.. cap.Of(Doc)], capPoint, BothEnds: Inputs.Option), shift,
        (SleeveWay)Inputs.Choice(CapWay), Inputs.IsEmpty(Percent) ? null : EditRun.Number(Inputs, Percent));

    private void Apply(bool withMouse)
    {
        var before = CurveReshape.Length(Doc, cap.Of(Doc)) - CurveReshape.Length(Doc, armhole.Of(Doc));
        if (!Run(() => Make(Doc, Shift(withMouse)))) return;
        var after = CurveReshape.Length(Doc, cap.Of(Doc)) - CurveReshape.Length(Doc, armhole.Of(Doc));
        Tell($"Sisa {Cm(CurveReshape.Length(Doc, armhole.Of(Doc)))}, copa {Cm(CurveReshape.Length(Doc, cap.Of(Doc)))}. Lo que la copa mide de más pasa de {Units.Format(before)} a {Cm(after)}.");
        // Se puede seguir moviendo: los dos puntos siguen elegidos.
    }

    public override void Cancel()
    {
        if (step > 0)
        {
            step--;
            return;
        }
        Reset();
    }

    public void Leave() => Reset();

    /// <summary>Para empezar de nuevo.</summary>
    internal void Reset()
    {
        step = 0;
        armhole.Clear();
        cap.Clear();
        Previews.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        // Si algo de lo elegido ya no está, se vuelve a empezar.
        if ((step > 0 && armhole.Of(Doc).Count == 0) || (step > 2 && cap.Of(Doc).Count == 0) || (step > 1 && Doc.FindPoint(armPoint) is null) || (step > 3 && Doc.FindPoint(capPoint) is null)) Reset();
        if (step is 0 or 2) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        armhole.Draw(dc, v, Doc, numbers: step == 0);
        cap.Draw(dc, v, Doc, numbers: step == 2);
        void Name(LinePicks picks, string name)
        {
            if (picks.Of(Doc) is not [var first, ..] lines || Doc.LinePolyline(Doc.FindLine(first)!) is not { Count: > 1 } poly) return;
            Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, $"{name}: {Cm(CurveReshape.Length(Doc, lines))}");
        }
        if (step > 0) Name(armhole, "Sisa");
        if (step > 2) Name(cap, "Copa");
        if (step is 1 or 3)
            foreach (var id in (step == 1 ? armhole : cap).Of(Doc).SelectMany(l => Doc.FindLine(l)!.PointIds).Distinct()) Preview.Marker(dc, v, Doc.FindPoint(id)!.Position);
        if (step > 1) Preview.Marker(dc, v, Doc.FindPoint(armPoint)!.Position);
        if (step > 3) Preview.Marker(dc, v, Doc.FindPoint(capPoint)!.Position);
        if (Moving is null) return;
        var at = Cursor;
        Ghost(dc, v, $"{at}|{armPoint}|{capPoint}", d => Make(d, Shift(withMouse: true)));
        int[] all = [.. armhole.Of(Doc)];
        if (LengthAfter($"{at}|{armPoint}|{capPoint}", all, d => Make(d, Shift(withMouse: true))) is double after)
            Preview.LabelAt(dc, v, at, $"Sisa: {Units.Format(CurveReshape.Length(Doc, all))} → {Cm(after)}");
    }
}
