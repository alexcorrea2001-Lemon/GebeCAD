using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Mover paralelo: clic en la línea (o en dos, 0.30) y luego en el lado hacia el que se mueve.</summary>
internal sealed class MoveParallelTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private readonly List<int> picked = [];

    public override ToolInputs Inputs { get; } = new("Mover paralelo", ("Distancia (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "distancia")],
        OptionTexts = ["Mover dos líneas a la vez"],
    };

    private int Needed => Inputs.Option ? 2 : 1;

    protected override bool AtStart => picked.Count == 0 && Needed == 1;

    protected override bool IsDrawn => Ready;

    private bool Ready => picked.Count == Needed && picked.All(id => Doc.FindLine(id) is not null);

    public override string Hint => !Ready
        ? picked.Count == 0 ? "Mover paralelo: haz clic en la línea que quieres desplazar" : "Mover paralelo: haz clic en la otra línea, que se moverá lo mismo"
        : Inputs.IsEmpty(0)
            ? "Mover paralelo: haz clic donde debe quedar la línea (o escribe la distancia a la derecha) · Esc cancela"
            : "Mover paralelo: haz clic en el lado hacia el que se mueve, o pulsa Intro · Esc cancela";

    private double Distance(Vec2 at) => EditRun.OptionalMm(Inputs, 0) ?? Polyline.Closest(Doc.LinePolyline(Doc.FindLine(picked[0])!), at).Distance;

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        Clean();
        if (Ready)
        {
            if (Run(() => LineEdits.MoveParallelMany(Doc, [.. picked], Distance(worldMm), worldMm))) picked.Clear();
            return;
        }
        if (LineUnder(screenPx) is not { } line) return;
        if (picked.Contains(line.Id)) Say("Esa línea ya está elegida.");
        else picked.Add(line.Id);
        Editor.SelectLine(picked[0]);
    }

    private void Clean()
    {
        picked.RemoveAll(id => Doc.FindLine(id) is null);
        while (picked.Count > Needed) picked.RemoveAt(picked.Count - 1);
    }

    public override void Cancel() => picked.Clear();

    public override double? Live(DataField field) => field == DataField.Dist && Ready && Inputs.IsEmpty(0) ? Distance(Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Clean();
        foreach (var id in picked) Glow(dc, v, id);
        if (!Ready) return;
        try
        {
            var (ids, at, distance) = (picked.ToArray(), Mouse, Distance(Mouse));
            Ghost(dc, v, $"{string.Join(",", ids)}|{at}", d => LineEdits.MoveParallelMany(d, ids, distance, at));
            Preview.LabelAt(dc, v, at, Cm(distance));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>
/// Mover o copiar una línea: clic en la línea (se agarra por ese sitio) y clic donde va, o arrastrarla. Con X e Y escritos,
/// Intro la mueve o copia esa distancia exacta. Al mover (0.30): dos a la vez, con ancla o hasta topar con otra línea.
/// </summary>
internal sealed class ShiftLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool copy) : StepTool(editor, view, report, note)
{
    /// <summary>Al copiar, el número de copias; al mover, la distancia (hacia donde está el ratón).</summary>
    private const int X = 0, Y = 1, Extra = 2, Blend = 3;
    private const int Two = 0, Bump = 1, Anchored = 2;

    private readonly List<int> picked = [];
    private int? wall;
    private Vec2 grip;
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= copy
        ? new("Copiar línea", ("Δx (cm)", ""), ("Δy (cm)", ""), ("Número de copias (vacío = 1)", ""))
        {
            Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), null],
            ButtonText = "Aplicar",
        }
        : new("Mover línea", ("Δx (cm)", ""), ("Δy (cm)", ""), ("Distancia (cm, vacío = con el ratón)", ""),
            ("Con ancla: cuánto cambia de las vecinas (cm, vacío = enteras)", ""))
        {
            Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), (DataField.Dist, "hacia el ratón"), null],
            OptionTexts = ["Mover dos líneas a la vez", "Topar con otra línea", "Con ancla: las vecinas acompañan"],
            // Al topar, lo que se mueve lo dice la otra línea.
            ShowIf = [(X, x => !x.Options[Bump]), (Y, x => !x.Options[Bump]), (Extra, x => !x.Options[Bump]), (Blend, x => x.Options[Anchored])],
            ButtonText = "Aplicar",
        };

    private string Name => copy ? "Copiar línea" : "Mover línea";
    private bool Is(int option) => !copy && Inputs.Options[option];
    private int Needed => Is(Two) ? 2 : 1;
    private bool Ready => picked.Count == Needed;
    private bool NeedsWall => Is(Bump) && Find(wall) is null;

    protected override bool AtStart => picked.Count == 0 && Needed == 1 && !Is(Bump);

    public override Vec2? Anchor => picked.Count > 0 ? grip : null;

    public override string Hint => !Ready
        ? picked.Count == 0 ? $"{Name}: haz clic en la línea (o arrástrala)" : $"{Name}: haz clic en la otra línea, que se moverá lo mismo"
        : NeedsWall ? $"{Name}: haz clic en la línea con la que tiene que topar"
        : Is(Bump) ? $"{Name}: haz clic hacia donde se mueve hasta topar · Esc cancela"
        : $"{Name}: haz clic donde va (Mayús: horizontal o vertical), o escribe X e Y y pulsa Intro · Esc cancela";

    private void Clean()
    {
        picked.RemoveAll(id => Doc.FindLine(id) is null);
        while (picked.Count > Needed) picked.RemoveAt(picked.Count - 1);
        if (picked.Count == 0) wall = null;
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        Clean();
        if (!Ready)
        {
            if (LineUnder(screenPx) is not { } line) return;
            if (picked.Contains(line.Id))
            {
                Say("Esa línea ya está elegida.");
                return;
            }
            // La línea se agarra por el sitio donde se ha hecho clic (o por su punto, si había uno cerca).
            if (picked.Count == 0)
                grip = Editor.HitPoint(screenPx, View) is { } p && line.Uses(p.Id) ? p.Position : Polyline.Closest(Doc.LinePolyline(line), worldMm).Point;
            picked.Add(line.Id);
            Editor.SelectLine(picked[0]);
            return;
        }
        if (NeedsWall)
        {
            if (LineUnder(screenPx) is not { } target) return;
            if (picked.Contains(target.Id)) Say("Elige otra línea con la que topar.");
            else wall = target.Id;
            return;
        }
        var delta = Vec2.Zero;
        if (Try(() => delta = Delta(Cursor))) Apply(delta);
    }

    /// <summary>Desplazamiento con el ratón ahí: hasta topar, la distancia escrita en esa dirección o, sin nada, hasta el ratón.</summary>
    private Vec2 Delta(Vec2 at)
    {
        var to = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Editor.ConstrainAngle(grip, at) : at;
        var way = to - grip;
        if (Is(Bump) && Find(wall) is { } target)
            return way.Normalized() * (LineBump.Distance(Doc, picked[0], way, target.Id) ?? throw new ArgumentException("Hacia ahí no topa con esa línea."));
        var (x, y) = (EditRun.OptionalMm(Inputs, X), EditRun.OptionalMm(Inputs, Y));
        if (x is null && y is null && !copy && EditRun.OptionalMm(Inputs, Extra) is double typed) return way.Normalized() * typed;
        return DataEntry.Offset(x, y, way);
    }

    /// <summary>Valores exactos: si hay una línea bajo el cursor, la elige y aplica el desplazamiento escrito.</summary>
    public override void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (picked.Count == 0 && Editor.HitLine(screenPx, View) is { } line) picked.Add(line.Id);
        Submit();
    }

    public override void Submit()
    {
        Clean();
        if (!Ready)
        {
            Say("Primero haz clic en la línea.");
            return;
        }
        if (Inputs.IsEmpty(X) && Inputs.IsEmpty(Y) && (copy || Inputs.IsEmpty(Extra)))
        {
            Say(Is(Bump) ? "Haz clic en el lienzo hacia donde se mueve." : "Escribe X e Y, o haz clic en el lienzo donde va la línea.");
            return;
        }
        var delta = Vec2.Zero;
        if (Try(() => delta = Delta(Cursor))) Apply(delta);
    }

    private void Apply(Vec2 delta)
    {
        if (Run(() => Make(Doc, [.. picked], delta))) Cancel();
    }

    private ICommand Make(PatternDocument doc, int[] ids, Vec2 delta)
    {
        if (copy) return LineEdits.CopyMany(doc, ids[0], delta, EditRun.Copies(Inputs, Extra));
        if (!Is(Anchored)) return LineEdits.TranslateMany(doc, ids, delta);
        return ids.Length == 1 ? LineEdits.MoveAnchored(doc, ids[0], delta, EditRun.OptionalMm(Inputs, Blend))
            : throw new ArgumentException("Con ancla se mueve una sola línea: quita «Mover dos líneas a la vez».");
    }

    public override void Cancel()
    {
        picked.Clear();
        wall = null;
    }

    public override double? Live(DataField field)
    {
        if (!Ready || NeedsWall) return null;
        try
        {
            var d = Delta(Cursor);
            return field switch { DataField.X => d.X, DataField.Y => d.Y, DataField.Dist when !copy => d.Length, _ => null };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Clean();
        foreach (var id in picked) Glow(dc, v, id);
        Glow(dc, v, wall);
        if (!Ready || NeedsWall) return;
        Preview.Marker(dc, v, grip);
        try
        {
            var (ids, delta) = (picked.ToArray(), Delta(Cursor));
            Ghost(dc, v, $"{string.Join(",", ids)}|{delta}", d => Make(d, ids, delta));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>
/// Girar línea: clic cerca del extremo que queda fijo (o en la línea y en cualquier eje, 0.30); luego clic hacia donde debe
/// apuntar, el ángulo o la distancia escritos, o hasta topar con otra línea.
/// </summary>
internal sealed class RotateLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Turn = 0, Gap = 1;
    private const int AnyPivot = 0, Bump = 1;

    private int? lineId;
    private Vec2? pivot;
    private int? wall;

    public override ToolInputs Inputs { get; } = new("Girar línea",
        ("Ángulo (°, vacío = con el ratón)", ""),
        ("Distancia que se separa la punta (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Ang, "giro"), (DataField.Dist, "lo que se separa la punta")],
        OptionTexts = ["Elegir el eje con un clic", "Topar con otra línea"],
        ShowIf = [(Turn, x => !x.Options[Bump]), (Gap, x => !x.Options[Bump])],
        ButtonText = "Aplicar",
    };

    private LineEntity? Line => Find(lineId);
    private bool NeedsWall => Inputs.Options[Bump] && Find(wall) is null;

    protected override bool AtStart => Line is null && !Inputs.Options[AnyPivot] && !Inputs.Options[Bump];

    public override Vec2? Anchor => pivot;

    public override string Hint => Line is null
        ? Inputs.Options[AnyPivot] ? "Girar línea: haz clic en la línea" : "Girar línea: haz clic en la línea cerca del extremo que queda fijo"
        : pivot is null ? "Girar línea: haz clic en el sitio alrededor del que gira"
        : NeedsWall ? "Girar línea: haz clic en la línea con la que tiene que topar"
        : Inputs.Options[Bump] ? "Girar línea: haz clic hacia el lado al que gira hasta topar · Esc cancela"
        : "Girar línea: haz clic hacia donde debe apuntar, o escribe el ángulo y pulsa Intro (positivo = antihorario)";

    /// <summary>La punta que se mira al girar: el extremo más lejos del eje.</summary>
    private Vec2 Tip(LineEntity line, Vec2 axis)
    {
        var (a, b) = (Doc.FindPoint(line.StartPointId)!.Position, Doc.FindPoint(line.EndPointId)!.Position);
        return a.DistanceTo(axis) > b.DistanceTo(axis) ? a : b;
    }

    /// <summary>Grados que gira la punta para apuntar al ratón, de −180 a 180.</summary>
    private double Toward(LineEntity line, Vec2 axis, Vec2 at)
    {
        var (from, to) = (Tip(line, axis) - axis, at - axis);
        return from.Length < 0.01 || to.Length < 0.01 ? 0 : Math.IEEERemainder(Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X), 2 * Math.PI) * 180 / Math.PI;
    }

    private double? TypedAngle(LineEntity line, Vec2 axis) =>
        !Inputs.IsEmpty(Turn) ? EditRun.Number(Inputs, Turn)
        : EditRun.OptionalMm(Inputs, Gap) is double mm ? LineEdits.AngleForDistance(axis, Tip(line, axis), mm) : null;

    private double Angle(LineEntity line, Vec2 axis, Vec2 at)
    {
        var mouse = Toward(line, axis, at);
        if (Inputs.Options[Bump] && Find(wall) is { } target)
            return LineBump.Angle(Doc, line.Id, axis, target.Id, mouse >= 0) ?? throw new ArgumentException("Girando hacia ahí no topa con esa línea.");
        return TypedAngle(line, axis) ?? mouse;
    }

    private void Choose(LineEntity line, Vec2 worldMm)
    {
        lineId = line.Id;
        if (Inputs.Options[AnyPivot]) return;
        var poly = Doc.LinePolyline(line);
        pivot = Polyline.Closest(poly, worldMm).Along <= Polyline.Length(poly) / 2 ? poly[0] : poly[^1];
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is not { } line)
        {
            Cancel();
            if (LineUnder(screenPx) is not { } hit) return;
            Choose(hit, worldMm);
            Editor.SelectLine(hit.Id);
            return;
        }
        if (pivot is not { } axis)
        {
            pivot = Cursor;
            return;
        }
        if (NeedsWall)
        {
            if (LineUnder(screenPx) is not { } target) return;
            if (target.Id == line.Id) Say("Elige otra línea con la que topar.");
            else wall = target.Id;
            return;
        }
        if (Run(() => LineEdits.RotateAbout(Doc, line.Id, axis, Angle(line, axis, Cursor)))) Cancel();
    }

    /// <summary>Valores exactos: sobre una línea, la elige (extremo más cercano como eje) y gira lo escrito.</summary>
    public override void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is null && Editor.HitLine(screenPx, View) is { } hit) Choose(hit, worldMm);
        Submit();
    }

    public override void Submit()
    {
        if (Line is not { } line || pivot is not { } axis)
        {
            Say(Line is null ? "Primero haz clic en la línea, cerca del extremo que queda fijo." : "Haz clic en el sitio alrededor del que gira.");
            return;
        }
        double? angle = null;
        if (!Try(() => angle = TypedAngle(line, axis))) return;
        if (angle is not double a) Say("Escribe el ángulo o la distancia, o haz clic en el lienzo hacia donde debe apuntar la línea.");
        else if (Run(() => LineEdits.RotateAbout(Doc, line.Id, axis, a))) Cancel();
    }

    public override void Cancel() => (lineId, pivot, wall) = (null, null, null);

    public override double? Live(DataField field)
    {
        if (Line is not { } line || pivot is not { } axis || NeedsWall) return null;
        try
        {
            var angle = Angle(line, axis, Cursor);
            return field == DataField.Ang ? angle
                : field == DataField.Dist ? 2 * axis.DistanceTo(Tip(line, axis)) * Math.Sin(angle * Math.PI / 360) : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Line is not { } line)
        {
            if (Editor.HitLine(MouseScreen, v) is { } hover && !Inputs.Options[AnyPivot])
            {
                var poly = Doc.LinePolyline(hover);
                Preview.Marker(dc, v, Polyline.Closest(poly, Mouse).Along <= Polyline.Length(poly) / 2 ? poly[0] : poly[^1]);
            }
            return;
        }
        Glow(dc, v, lineId);
        Glow(dc, v, wall);
        Preview.Marker(dc, v, pivot ?? Cursor);
        if (pivot is not { } axis || NeedsWall) return;
        try
        {
            var angle = Angle(line, axis, Cursor);
            Ghost(dc, v, $"{line.Id}|{axis}|{angle:0.###}", d => LineEdits.RotateAbout(d, line.Id, axis, angle));
            var tip = Tip(line, axis) - axis;
            var absolute = Math.IEEERemainder(Math.Atan2(tip.Y, tip.X) * 180 / Math.PI + angle, 360);
            Preview.LabelAt(dc, v, Cursor, Inputs.Options[Bump] ? $"Giro {angle:0.#}°" : $"Giro {angle:0.#}° · a {absolute:0.#}° de la horizontal");
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Fijar y girar (0.30): un sitio de la línea va sobre otro sitio, y ahí se gira.</summary>
internal sealed class SetRotateTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Turn = 0, Ini = 1, Fin = 2;

    private LinePlace? chosen;
    private Vec2? target;

    public override ToolInputs Inputs { get; } = new("Fijar y girar",
        ("Ángulo (°, vacío = con el ratón)", ""),
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Ang, "giro (0 = no gira)"), (DataField.Ini, "sitio de la línea"), (DataField.Fin, "")],
        ButtonText = "Aplicar",
    };

    private LinePlace? Grip => chosen is { } place ? Placed(place, Ini, Fin) : null;

    public override Vec2? Anchor => target ?? Grip?.At;

    public override string Hint => Grip is null
        ? "Fijar y girar: haz clic en la línea que se mueve, en el punto que tiene que casar"
        : target is null ? "Fijar y girar: haz clic en el sitio donde va ese punto (Esc cancela)"
        : "Fijar y girar: haz clic hacia donde debe apuntar, o escribe el ángulo y pulsa Intro";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Grip is not { } g || Find(g.LineId) is null)
        {
            Cancel();
            chosen = PlaceUnder(screenPx, worldMm, Ini, Fin);
            if (chosen is { } line) Editor.SelectLine(line.LineId);
            return;
        }
        if (target is null)
        {
            // Sobre un punto, ese punto; sobre otra línea, justo en ella.
            var over = Editor.SnapOnLine(screenPx, worldMm, View);
            target = over.OnLineId == g.LineId ? worldMm : over.Position;
            if (!Inputs.IsEmpty(Turn)) Submit();
            return;
        }
        var angle = 0.0;
        if (Try(() => angle = AngleAt(g, target.Value, Cursor))) Complete(angle);
    }

    public override void Submit()
    {
        if (Grip is null || target is null)
        {
            Say(Grip is null ? "Primero haz clic en la línea que se mueve." : "Haz clic en el sitio donde va ese punto.");
            return;
        }
        var angle = 0.0;
        // Sin ángulo escrito, queda como se ve: girada hacia el ratón (0.53).
        if (Grip is { } g && target is { } t && Find(g.LineId) is not null && Try(() => angle = AngleAt(g, t, Cursor))) Complete(angle);
    }

    private void Complete(double angle)
    {
        if (Grip is { } g && target is { } t && Run(() => LineEdits.SetAndRotate(Doc, g.LineId, Placed(g, Ini, Fin, strict: true).At, t, angle))) Cancel();
    }

    /// <summary>Giro para que la punta más lejana de la línea, ya colocada, apunte al ratón.</summary>
    /// <summary>Lo que gira: lo escrito o, si no, hacia donde apunta el ratón.</summary>
    private double AngleAt(LinePlace g, Vec2 at, Vec2 mouse) => Inputs.IsEmpty(Turn) ? Toward(g, at, mouse) : EditRun.Number(Inputs, Turn);

    private double Toward(LinePlace g, Vec2 at, Vec2 mouse)
    {
        var line = Doc.FindLine(g.LineId)!;
        var (a, b) = (Doc.FindPoint(line.StartPointId)!.Position - g.At, Doc.FindPoint(line.EndPointId)!.Position - g.At);
        var (from, to) = (a.Length > b.Length ? a : b, mouse - at);
        return to.Length < 0.01 ? 0 : Math.IEEERemainder(Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X), 2 * Math.PI) * 180 / Math.PI;
    }

    public override void Cancel() => (chosen, target) = (null, null);

    public override double? Live(DataField field) =>
        field == DataField.Ang && Grip is { } g && target is { } t && Find(g.LineId) is not null ? Toward(g, t, Cursor) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Grip is not { } g || Find(g.LineId) is null)
        {
            MarkPlace(dc, v, Ini, Fin);
            return;
        }
        Glow(dc, v, g.LineId);
        Preview.Marker(dc, v, g.At);
        var at = target ?? Cursor;
        double angle;
        try
        {
            // Con el giro ya escrito se ve girada desde que se busca el sitio: es como va a quedar.
            angle = target is null && Inputs.IsEmpty(Turn) ? 0 : AngleAt(g, at, Cursor);
        }
        catch (ArgumentException)
        {
            return;
        }
        if (at.DistanceTo(g.At) > 0.01 || Math.Abs(angle) > 1e-6)
            Ghost(dc, v, $"{g}|{at}|{angle:0.###}", d => LineEdits.SetAndRotate(d, g.LineId, g.At, at, angle));
        if (target is not null) Preview.LabelAt(dc, v, Cursor, $"Giro {angle:0.#}°");
    }
}

/// <summary>Hacer paralela: a otra recta o a los ejes (0.30), y desplazarla de paso.</summary>
internal sealed class MakeParallelTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int To = 0, Shift = 1;

    private int? reference;

    public override ToolInputs Inputs { get; } = new("Hacer paralela",
        ("Paralela a", "0"),
        ("Además, desplazarla (cm, + hacia fuera de la pieza)", ""))
    {
        Map = [null, (DataField.Dist, "además, desplazarla")],
        Choices = [(To, () => ["Otra línea", "El eje X (horizontal)", "El eje Y (vertical)"])],
    };

    private bool ByLine => Inputs.Choice(To) == 0;

    public override string Hint => ByLine && Find(reference) is null
        ? "Hacer paralela: haz clic en la recta de referencia"
        : "Hacer paralela: haz clic en la recta que se gira, cerca del extremo que queda fijo (Esc cancela)";

    private ICommand Make(PatternDocument doc, int id, Vec2 at)
    {
        var poly = doc.LinePolyline(doc.FindLine(id)!);
        var atStart = Polyline.Closest(poly, at).Along <= Polyline.Length(poly) / 2;
        var shift = EditRun.OptionalMm(Inputs, Shift) ?? 0;
        return ByLine ? LineEdits.MakeParallelAndShift(doc, reference!.Value, id, atStart, shift)
            : LineEdits.MakeParallelToAxis(doc, id, Inputs.Choice(To) == 1, atStart, shift);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        if (ByLine && Find(reference) is null)
        {
            reference = line.Id;
            Editor.SelectLine(line.Id);
            return;
        }
        if (Run(() => Make(Doc, line.Id, worldMm))) reference = null;
    }

    public override void Cancel() => reference = null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (ByLine)
        {
            if (Find(reference) is null) return;
            Glow(dc, v, reference);
        }
        if (Editor.HitLine(MouseScreen, v) is not { } hover || hover.Id == reference) return;
        var at = Mouse;
        Ghost(dc, v, $"{reference}|{hover.Id}|{at}", d => Make(d, hover.Id, at));
    }
}

/// <summary>Línea espejo: clic en el eje y clic en la línea. La copia lleva el escalado reflejado (0.30).</summary>
internal sealed class MirrorLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    private readonly PreviewCache previews = new();
    private int? axisId;
    private LineEntity? hover;

    private LineEntity? Axis => axisId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Axis is null
        ? "Línea espejo: haz clic en la recta que hace de eje"
        : "Línea espejo: haz clic en la línea que quieres reflejar (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (Axis is not { } axis)
        {
            axisId = line.Id;
            editor.SelectLine(line.Id);
            return;
        }
        if (EditRun.Run(editor, () => LineEdits.Mirror(editor.Document, line.Id, axis.Id), report, note)) axisId = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hover = editor.HitLine(screenPx, view());

    public void Cancel()
    {
        axisId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Axis is not { } axis) return;
        Preview.Polyline(dc, v, editor.Document.LinePolyline(axis), Preview.Highlight);
        if (hover is null || hover.Id == axis.Id || editor.Document.FindLine(hover.Id) is null) return;
        var id = hover.Id;
        previews.Draw(dc, v, editor.Document, $"{axis.Id}|{id}", d => LineEdits.Mirror(d, id, axis.Id));
    }
}
