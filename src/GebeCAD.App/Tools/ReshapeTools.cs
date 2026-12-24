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
        // Con algo escrito, lo que falta es 0: el dibujo enseña lo mismo que sale con «Aplicar» (0.53).
        var mouse = withMouse && Inputs.IsEmpty(X) && Inputs.IsEmpty(Y) ? to - from : Vec2.Zero;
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
        ShowIf = [(X, x => x.Choice(Way) != 2), (Y, x => x.Choice(Way) != 1)],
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
/// Sisa y manga (0.47: «Armhole/Sleevecap»): se eligen la sisa (de una o varias piezas) y la copa de la manga, y en cada una los puntos que se mueven, los que
/// haga falta y cada uno a su manera. Todos van a la vez, y si no se escribe cuánto, la copa crece lo mismo que la sisa.
/// </summary>
internal sealed class ArmholeSleeveTool : ReshapeTool, ITool
{
    private const int How = 3, Percent = 4;
    private const int Stay = 4;

    private readonly LinePicks armhole = new(), cap = new();
    private readonly List<CurveMove> armPoints = [], capPoints = [];
    /// <summary>Por dónde va; la caja de datos enseña lo de ese paso.</summary>
    private int Step
    {
        get => Inputs.Step;
        set => Inputs.Step = value;
    }

    public ArmholeSleeveTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : base(editor, view, report, note) => Inputs.Options[0] = true;

    public override ToolInputs Inputs { get; } = new("Sisa y manga", ("Δx de la sisa (cm)", ""), ("Δy de la sisa (cm)", ""), ("El ratón mueve la sisa", "0"),
        ("El punto que vas a marcar se mueve", "0"), ("Cuánto (% de lo que se mueve la sisa; vacío = entero, y en la copa lo que haga falta para que case)", ""))
    {
        Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), null, null, null],
        Choices =
        [
            (Way, () => ["En cualquier dirección", "En horizontal", "En vertical"]),
            (How, () => ["Hacia donde va la sisa", "Solo en horizontal", "Solo en vertical", "En espejo: a lo ancho, al contrario", "Nada: se queda quieto"]),
        ],
        OptionTexts = ["Al marcar una axila de la manga, mover también la otra"],
        ButtonText = "Aplicar",
        // Los puntos se marcan en los pasos 2 y 4; lo que se mueven, en el 5.
        ShowIf =
        [
            (X, x => x.Step == 4 && x.Choice(Way) != 2), (Y, x => x.Step == 4 && x.Choice(Way) != 1), (Way, x => x.Step == 4),
            (How, x => x.Step is 1 or 3), (Percent, x => x.Step is 1 or 3 && x.Choice(How) != Stay),
        ],
        ShowOptionIf = [(0, x => x.Step == 3)],
    };

    /// <summary>El punto que sigue al ratón: el primero de la sisa que se mueve.</summary>
    protected override PointEntity? Moving => Step == 4 && armPoints.FirstOrDefault(p => !p.Still) is { } first ? Doc.FindPoint(first.PointId) : null;

    public override bool HasPopup => false;

    public override bool UsesFinish => Step < 4;

    public override string Hint => Step switch
    {
        0 => "Sisa y manga (1 de 5): haz clic en las líneas de la sisa, en orden, y pulsa Intro",
        1 => "Sisa y manga (2 de 5): haz clic en los puntos de la sisa que se mueven, uno o varios, y pulsa Intro · Esc vuelve atrás",
        2 => "Sisa y manga (3 de 5): haz clic en las líneas de la copa de la manga y pulsa Intro · Esc vuelve atrás",
        3 => "Sisa y manga (4 de 5): haz clic en los puntos de la copa que se mueven con ella y pulsa Intro · Esc vuelve atrás",
        _ => "Sisa y manga (5 de 5): haz clic donde va el punto de la sisa, o escribe Δx y Δy y pulsa Intro · Esc vuelve atrás",
    };

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        switch (Step)
        {
            case 0 or 2:
                if (LineUnder(screenPx) is not { } line) return;
                if (Step == 2 && armhole.Of(Doc).Contains(line.Id)) Say("Esa línea es de la sisa: elige las de la manga.");
                else (Step == 0 ? armhole : cap).Toggle(Doc, line.Id);
                return;
            case 1 or 3:
                var (lines, points) = Step == 1 ? (armhole, armPoints) : (cap, capPoints);
                if (PointOf(lines.Of(Doc), screenPx) is not int id)
                {
                    Say(Step == 1 ? "Haz clic en un punto de la sisa." : "Haz clic en un punto de la copa.");
                    return;
                }
                // Otro clic en el mismo lo quita.
                if (points.RemoveAll(p => p.PointId == id) > 0) return;
                Try(() => points.Add(Inputs.Choice(How) == Stay ? new CurveMove(id, Percent: 0) : new CurveMove(id, (CurveWay)Inputs.Choice(How), Inputs.IsEmpty(Percent) ? null : EditRun.Number(Inputs, Percent))));
                return;
            default:
                Apply(withMouse: true);
                return;
        }
    }

    public override void Finish()
    {
        switch (Step)
        {
            case 0 or 2 when (Step == 0 ? armhole : cap).Of(Doc).Count == 0:
                Say(Step == 0 ? "Haz clic en las líneas de la sisa." : "Haz clic en las líneas de la copa.");
                return;
            case 1 or 3 when (Step == 1 ? armPoints : capPoints).All(p => p.Still):
                Say(Step == 1 ? "Haz clic en al menos un punto de la sisa que se mueva." : "Haz clic en al menos un punto de la copa que se mueva.");
                return;
            case 4:
                return;
        }
        // Un punto de una línea que luego se ha quitado ya no cuenta.
        Prune();
        Step++;
    }

    public override void Submit()
    {
        if (Step < 4) Finish();
        else if (Inputs.IsEmpty(X) && Inputs.IsEmpty(Y)) Say("Escribe Δx y Δy, o haz clic donde va el punto.");
        else Apply(withMouse: false);
    }

    private ICommand Make(PatternDocument d, Vec2 shift) =>
        CurveReshape.ArmholeSleeve(d, new CurveGroup([.. armhole.Of(Doc)], [.. armPoints]), CapGroup, shift);

    private CurveGroup CapGroup => new([.. cap.Of(Doc)], [.. capPoints], BothEnds: Inputs.Option);

    private double Ease => CurveReshape.Length(Doc, cap.Of(Doc)) - CurveReshape.Length(Doc, armhole.Of(Doc));

    private void Apply(bool withMouse)
    {
        var before = Ease;
        if (!Run(() => Make(Doc, Shift(withMouse)))) return;
        Tell($"Sisa {Cm(CurveReshape.Length(Doc, armhole.Of(Doc)))}, copa {Cm(CurveReshape.Length(Doc, cap.Of(Doc)))}. Diferencia entre la copa y la sisa: antes {Units.Format(before)}, ahora {Cm(Ease)}.");
        // Se puede seguir moviendo: los puntos siguen elegidos.
    }

    public override void Cancel()
    {
        if (Step > 0) Step--;
        else Reset();
    }

    public void Leave() => Reset();

    /// <summary>Para empezar de nuevo.</summary>
    internal void Reset()
    {
        Step = 0;
        armhole.Clear();
        cap.Clear();
        armPoints.Clear();
        capPoints.Clear();
        Previews.Clear();
    }

    /// <summary>Fuera los puntos que ya no están en su curva. Si a un paso ya dado le falta algo, se vuelve a él.</summary>
    private void Prune()
    {
        bool On(LinePicks lines, CurveMove p) => lines.Of(Doc).Any(l => Doc.FindLine(l)!.Uses(p.PointId));
        armPoints.RemoveAll(p => !On(armhole, p));
        capPoints.RemoveAll(p => !On(cap, p));
        if (Step > 0 && armhole.Of(Doc).Count == 0) Step = 0;
        if (Step > 1 && armPoints.All(p => p.Still)) Step = 1;
        if (Step > 2 && cap.Of(Doc).Count == 0) Step = 2;
        if (Step > 3 && capPoints.All(p => p.Still)) Step = 3;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Prune();
        if (Step is 0 or 2) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        armhole.Draw(dc, v, Doc, numbers: Step == 0);
        cap.Draw(dc, v, Doc, numbers: Step == 2);
        void Name(LinePicks picks, string name)
        {
            if (picks.Of(Doc) is not [var first, ..] lines) return;
            var poly = Doc.LinePolyline(Doc.FindLine(first)!);
            Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, $"{name}: {Cm(CurveReshape.Length(Doc, lines))}");
        }
        if (Step is 2 or 4) Name(armhole, "Sisa");
        if (Step == 4) Name(cap, "Copa");
        if (Step is 1 or 3)
            foreach (var id in (Step == 1 ? armhole : cap).Of(Doc).SelectMany(l => Doc.FindLine(l)!.PointIds).Distinct()) Preview.Marker(dc, v, Doc.FindPoint(id)!.Position);
        void Points(List<CurveMove> all, bool words)
        {
            foreach (var p in all)
            {
                var at = Doc.FindPoint(p.PointId)!.Position;
                Preview.Pin(dc, v, at);
                if (words) Preview.LabelAt(dc, v, at, Words(p, ReferenceEquals(all, capPoints)));
            }
        }
        Points(armPoints, Step == 1);
        Points(capPoints, Step == 3);
        // La otra axila va incluida aunque no se haya marcado: que se vea.
        if (Step >= 3 && CurveReshape.OtherEnd(Doc, CapGroup) is int other)
        {
            var at = Doc.FindPoint(other)!.Position;
            Preview.Pin(dc, v, at);
            if (Step == 3) Preview.LabelAt(dc, v, at, "También");
        }
        if (Moving is null) return;
        var cursor = Cursor;
        var key = $"{cursor}|{string.Join(",", armPoints)}|{string.Join(",", capPoints)}";
        Ghost(dc, v, key, d => Make(d, Shift(withMouse: true)));
        int[] arm = [.. armhole.Of(Doc)];
        if (LengthAfter(key, arm, d => Make(d, Shift(withMouse: true))) is double after)
            Preview.LabelAt(dc, v, cursor, $"Sisa: {Units.Format(CurveReshape.Length(Doc, arm))} → {Cm(after)}");
    }

    /// <summary>Cómo se mueve un punto, en dos palabras: «↕ 50 %».</summary>
    private static string Words(CurveMove p, bool cap)
    {
        if (p.Still) return "Quieto";
        var way = p.Way switch { CurveWay.Horizontal => "↔ ", CurveWay.Vertical => "↕ ", CurveWay.Mirror => "En espejo ", _ => "" };
        return way + (p.Percent is double v ? $"{v:0.##} %" : cap ? "Lo que haga falta" : "Entero");
    }
}
