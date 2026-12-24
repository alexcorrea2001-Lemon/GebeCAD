using System.Windows.Input;
using System.Windows.Media;
using ICommand = GebeCAD.Core.Commands.ICommand;
using SequenceCommand = GebeCAD.Core.Commands.SequenceCommand;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Base de las herramientas que miden sobre una línea desde uno de sus extremos (Cortar, Cambiar largo).</summary>
internal abstract class LineEndTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ILineMeasureTool
{
    protected readonly Editor Editor = editor;
    protected readonly Action<string> Report = report;
    protected readonly Action<string> Note = note;
    protected readonly PreviewCache Previews = new();
    private LineEntity? hover;
    private bool hoverFromStart;

    /// <summary>Última posición del cursor en pantalla.</summary>
    protected Vec2 HoverScreen { get; private set; }

    public abstract ToolInputs Inputs { get; }
    public abstract string Hint { get; }

    /// <summary>La operación sobre la línea, midiendo desde el inicio o el fin. Lanza ArgumentException si no vale.</summary>
    protected abstract ICommand Make(PatternDocument doc, LineEntity line, bool fromStart, Vec2 screenPx);

    public virtual void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var line = Editor.HitLine(screenPx, view());
        if (line is null)
        {
            Report("Haz clic sobre una línea.");
            return;
        }
        var fromStart = FromStart(line, worldMm);
        if (EditRun.Run(Editor, () => Make(Editor.Document, line, fromStart, screenPx), Report, Note)) Editor.SelectLine(line.Id);
    }

    public virtual void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        hover = Editor.HitLine(screenPx, view());
        HoverScreen = screenPx;
        if (hover is not null) hoverFromStart = FromStart(hover, worldMm);
    }

    public virtual void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = Editor.Document;
        if (PopupLine is { } popupLine && doc.FindLine(popupLine.Id) is not null)
        {
            var fromStart = FromStartOverride ?? true;
            Preview.DirectionArrow(dc, v, doc.LinePolyline(popupLine), fromStart, null);
            Previews.Draw(dc, v, doc, Key(popupLine, fromStart), d => Make(d, d.FindLine(popupLine.Id)!, fromStart, HoverScreen));
            return;
        }
        if (hover is null || doc.FindLine(hover.Id) is not { } line) return;
        Preview.Marker(dc, v, doc.FindPoint(hoverFromStart ? line.StartPointId : line.EndPointId)!.Position);
        Previews.Draw(dc, v, doc, Key(line, hoverFromStart), d => Make(d, d.FindLine(line.Id)!, hoverFromStart, HoverScreen));
    }

    protected virtual string Key(LineEntity line, bool fromStart) =>
        $"{line.Id}|{fromStart}|{string.Join("|", Inputs.Values)}|{string.Join("|", Inputs.Options)}";

    public bool MeasuresFromStart => FromStartOverride ?? hoverFromStart;

    public virtual double? Live(GebeCAD.Core.Input.DataField field) => OptionIsPercent
        ? LineLive.Of(Editor.Document, PopupLine ?? hover, MeasuresFromStart, Inputs, PopupLine is null ? View().ScreenToWorld(HoverScreen) : null, field)
        : null;

    public bool? FromStartOverride { get; set; }
    public LineEntity? PopupLine { get; set; }
    public LineEntity? LineAt(Vec2 screenPx) => Editor.HitLine(screenPx, view());

    public bool NearestIsStart(LineEntity line, Vec2 worldMm)
    {
        var poly = Editor.Document.LinePolyline(line);
        return Polyline.Closest(poly, worldMm).Along <= Polyline.Length(poly) / 2;
    }

    public virtual bool OptionIsPercent => true;

    public virtual bool DragAsTwoClicks => false;
    public virtual string EndCaption => "Medir desde";

    public virtual void Cancel()
    {
        if (Inputs.IsEmpty(0)) FromStartOverride = null;
        PopupLine = null;
        Previews.Clear();
    }

    protected Func<ViewTransform> View => view;

    protected bool FromStart(LineEntity line, Vec2 worldMm) => FromStartOverride ?? NearestIsStart(line, worldMm);
}

/// <summary>Cortar línea: a una distancia o porcentaje desde el extremo más cercano al clic, o por un punto que ya está en ella.</summary>
internal sealed class SplitLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : LineEndTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Cortar línea", ("Distancia (cm o %, vacío = donde hagas clic)", "")) { OptionTexts = ["Es un porcentaje (%) de la línea"] };

    public override string Hint => Inputs.IsEmpty(0)
        ? "Cortar línea: haz clic en la línea justo donde quieres cortarla (o escribe una distancia a la derecha)"
        : "Cortar línea: haz clic en la línea cerca del extremo desde el que mides, o en un punto que esté sobre ella";

    protected override ICommand Make(PatternDocument doc, LineEntity line, bool fromStart, Vec2 screenPx)
    {
        if (PopupLine is null && PointOn(doc, line, screenPx) is int pointId) return LineEdits.SplitAtPoint(doc, line.Id, pointId);
        if (PopupLine is null && Inputs.IsEmpty(0))
            return LineEdits.Split(doc, line.Id, true, Polyline.Closest(doc.LinePolyline(line), View().ScreenToWorld(screenPx)).Along);
        return Inputs.Option
            ? LineEdits.SplitPercent(doc, line.Id, fromStart, EditRun.Number(Inputs, 0))
            : LineEdits.Split(doc, line.Id, fromStart, EditRun.Mm(Inputs, 0));
    }

    protected override string Key(LineEntity line, bool fromStart) =>
        base.Key(line, fromStart) + "|" + (PopupLine is null ? PointOn(Editor.Document, line, HoverScreen) : null);

    /// <summary>Punto (no extremo) bajo el cursor que está sobre la línea.</summary>
    private int? PointOn(PatternDocument doc, LineEntity line, Vec2 screenPx)
    {
        if (Editor.HitPoint(screenPx, View()) is not { } p || doc.FindPoint(p.Id) is null) return null;
        if (p.Id == line.StartPointId || p.Id == line.EndPointId) return null;
        if (line.Uses(p.Id)) return p.Id;
        return Polyline.Closest(doc.LinePolyline(line), p.Position).Distance <= LineEdits.SameSpotMm ? p.Id : null;
    }
}

/// <summary>Cambiar largo: alarga o acorta la línea por el extremo más cercano al clic.</summary>
internal sealed class ChangeLengthTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : LineEndTool(editor, view, report, note), ITool
{
    /// <summary>Línea y extremo ya marcados, a la espera de hasta dónde llegan (con el ratón o escrito).</summary>
    private (int LineId, bool AtStart)? pending;
    private Vec2 cursorWorld;

    public override ToolInputs Inputs { get; } = new("Cambiar largo", ("Cantidad (cm, vacío = con el ratón)", ""))
    {
        OptionTexts = ["Es el largo total de la línea", "Alargarla hasta la línea que tiene delante", "Por las dos puntas a la vez"],
        Map = [(DataField.Dist, "cantidad")],
        ShowIf = [(0, x => !x.Options[1])],
        ShowOptionIf = [(0, x => !x.Options[1])],
        ButtonText = "Aplicar",
    };

    /// <summary>Con un clic, hasta la línea que tiene delante (0.49).</summary>
    private bool ToNext => Inputs.Options[1];

    /// <summary>Lo mismo en las dos puntas (0.54): la cantidad, en cada una; con el largo total, la mitad a cada lado.</summary>
    private bool Both => Inputs.Options[2];

    public override bool DragAsTwoClicks => pending is null;

    public override string Hint => Both && ToNext ? "Cambiar largo: haz clic en la línea; llega por las dos puntas hasta las líneas que tiene delante"
        : Both && pending is null ? Inputs.IsEmpty(0) ? "Cambiar largo: haz clic en la línea, cerca de la punta que vas a llevar; la otra se mueve lo mismo"
            : Inputs.Option ? "Cambiar largo: haz clic en la línea; quedará del largo indicado, la mitad por cada punta" : "Cambiar largo: haz clic en la línea; la cantidad se añade en cada punta (negativo acorta)"
        : ToNext ? "Cambiar largo: haz clic en la línea cerca del extremo que se alarga; llega hasta la línea que tiene delante"
        : pending is not null
        ? Inputs.IsEmpty(0) ? "Cambiar largo: lleva el extremo hasta donde quieras, o hasta otra línea, y haz clic (o escribe la cantidad) · Esc cancela"
            : "Cambiar largo: pulsa Intro o «Aplicar», o haz clic · Esc cancela"
        : Inputs.IsEmpty(0)
            ? "Cambiar largo: haz clic en la línea cerca del extremo que quieres alargar o acortar"
            : Inputs.Option
                ? "Cambiar largo: haz clic en la línea cerca del extremo que se mueve; quedará del largo indicado"
                : "Cambiar largo: haz clic en la línea cerca del extremo que se mueve (positivo alarga, negativo acorta)";

    public override bool OptionIsPercent => false;
    public override string EndCaption => "Extremo que cambia";

    protected override ICommand Make(PatternDocument doc, LineEntity line, bool fromStart, Vec2 screenPx) =>
        Both ? ToNext ? LineEdits.ExtendBoth(doc, line.Id) : LineEdits.ChangeLengthBoth(doc, line.Id, Inputs.Option ? LengthMode.Total : LengthMode.Add, EditRun.Mm(Inputs, 0))
        : ToNext ? LineEdits.ExtendTo(doc, line.Id, fromStart)
        : LineEdits.ChangeLength(doc, line.Id, fromStart, Inputs.Option ? LengthMode.Total : LengthMode.Add, EditRun.Mm(Inputs, 0));

    public override void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        // El extremo ya marcado no se olvida por escribir después la cantidad (0.53).
        if (PopupLine is null && pending is { } p && Editor.Document.FindLine(p.LineId) is not null)
        {
            var toLine = TargetUnder(p.LineId, screenPx);
            if (EditRun.Run(Editor, () => Of(Editor.Document, p, toLine, worldMm), Report, Note)) Done();
            return;
        }
        if (ToNext || !Inputs.IsEmpty(0) || PopupLine is not null)
        {
            pending = null;
            base.OnMouseDown(screenPx, worldMm);
            return;
        }
        if (Editor.HitLine(screenPx, View()) is not { } line)
        {
            Report("Haz clic sobre una línea.");
            return;
        }
        pending = (line.Id, FromStart(line, worldMm));
        Editor.SelectLine(line.Id);
    }

    /// <summary>Otra línea bajo el ratón: se llega justo hasta ella.</summary>
    /// <summary>«Aplicar» o Intro: lo escrito, en el extremo que ya está marcado.</summary>
    public void Submit()
    {
        if (pending is not { } p || Editor.Document.FindLine(p.LineId) is null) Report("Primero haz clic en la línea, cerca del extremo que se mueve.");
        else if (!ToNext && Inputs.IsEmpty(0)) Report("Escribe la cantidad, o haz clic hasta donde llega el extremo.");
        else if (EditRun.Run(Editor, () => Of(Editor.Document, p, null, cursorWorld), Report, Note)) Done();
    }

    private void Done()
    {
        pending = null;
        Inputs.ClearTyped();
    }

    /// <summary>Lo que se hace con el extremo marcado: lo escrito o, si no, hasta el ratón o la línea que haya debajo.</summary>
    private ICommand Of(PatternDocument doc, (int LineId, bool AtStart) p, int? target, Vec2 at) =>
        ToNext || !Inputs.IsEmpty(0) ? Make(doc, doc.FindLine(p.LineId)!, p.AtStart, HoverScreen) : ToHere(doc, p, target, at, Both);

    private int? TargetUnder(int lineId, Vec2 screenPx) => Editor.HitLine(screenPx, View()) is { } other && other.Id != lineId ? other.Id : null;

    private static ICommand ToHere(PatternDocument doc, (int LineId, bool AtStart) p, int? target, Vec2 at, bool both)
    {
        if (!both) return OneEnd(doc, p, target, at);
        // Se mide antes de tocarla: la otra punta se mueve lo mismo que se ha movido la primera.
        var before = doc.LineLength(doc.FindLine(p.LineId)!);
        return new SequenceCommand("Cambiar largo por las dos puntas", d => OneEnd(d, p, target, at),
            d => LineEdits.ChangeLength(d, p.LineId, !p.AtStart, LengthMode.Total, 2 * d.LineLength(d.FindLine(p.LineId)!) - before));
    }

    private static ICommand OneEnd(PatternDocument doc, (int LineId, bool AtStart) p, int? target, Vec2 at) => target is int wall ? LineEdits.ExtendTo(doc, p.LineId, p.AtStart, wall, at)
        : LineEdits.ChangeLength(doc, p.LineId, p.AtStart, LengthMode.Total, LineEdits.LengthToward(doc, p.LineId, p.AtStart, at));

    public override void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        base.OnMouseMove(screenPx, worldMm);
        cursorWorld = worldMm;
    }

    public override void Cancel()
    {
        base.Cancel();
        pending = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (pending is not { } p || Editor.Document.FindLine(p.LineId) is not { } line)
        {
            if (!ToNext && Inputs.IsEmpty(0) && PopupLine is null)
            {
                // Con el ratón: solo se marca el extremo que se va a elegir.
                if (Editor.HitLine(HoverScreen, View()) is { } h)
                    Preview.Marker(dc, v, Editor.Document.FindPoint(FromStart(h, View().ScreenToWorld(HoverScreen)) ? h.StartPointId : h.EndPointId)!.Position);
                return;
            }
            base.Render(dc, v);
            return;
        }
        Preview.Polyline(dc, v, Editor.Document.LinePolyline(line), Preview.Highlight);
        if (ToNext || !Inputs.IsEmpty(0))
        {
            Previews.Draw(dc, v, Editor.Document, $"escrito|{p.AtStart}|{Both}|{Key(line, p.AtStart)}", d => Of(d, p, null, default));
            return;
        }
        var length = LineEdits.LengthToward(Editor.Document, p.LineId, p.AtStart, cursorWorld);
        if (length <= 0.1) return;
        var target = TargetUnder(p.LineId, HoverScreen);
        var at = cursorWorld;
        if (target is int wall && Editor.Document.FindLine(wall) is { } other) Preview.Polyline(dc, v, Editor.Document.LinePolyline(other), Preview.Highlight);
        Previews.Draw(dc, v, Editor.Document, $"{p.LineId}|{p.AtStart}|{length:0.##}|{target}|{Both}", d => ToHere(d, p, target, at, Both));
        Preview.LabelAt(dc, v, cursorWorld, target is null ? $"{Units.Format(length)} {Units.Symbol}" : "Hasta esta línea");
    }
}

/// <summary>Unir líneas: clic en cada línea, en orden; clic derecho o Intro para unirlas.</summary>
internal sealed class JoinLinesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    private readonly List<int> picked = [];

    public string Hint => picked.Count == 0
        ? "Unir líneas: haz clic en la primera línea"
        : $"Unir líneas: haz clic en la siguiente línea seguida ({picked.Count} elegidas); Intro para unir";

    public bool UsesFinish => true;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        // Volver a pulsar la última la quita de la lista.
        if (picked.Count > 0 && picked[^1] == line.Id) picked.RemoveAt(picked.Count - 1);
        else if (picked.Contains(line.Id)) report("Esa línea ya está elegida.");
        else picked.Add(line.Id);
    }

    public void Finish()
    {
        if (picked.Count < 2)
        {
            report("Elige al menos dos líneas seguidas.");
            return;
        }
        var ids = picked.ToArray();
        if (EditRun.Run(editor, () => LineEdits.Join(editor.Document, ids), report, note))
        {
            picked.Clear();
            editor.SelectLine(ids[0]);
        }
    }

    public void Cancel() => picked.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        picked.RemoveAll(id => editor.Document.FindLine(id) is null);
        for (var i = 0; i < picked.Count; i++)
        {
            var poly = editor.Document.LinePolyline(editor.Document.FindLine(picked[i])!);
            Preview.Polyline(dc, v, poly, Preview.Highlight);
            Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, (i + 1).ToString());
        }
    }
}
