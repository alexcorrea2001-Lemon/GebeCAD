using System.Windows.Input;
using System.Windows.Media;
using ICommand = GebeCAD.Core.Commands.ICommand;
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
    : LineEndTool(editor, view, report, note)
{
    /// <summary>Con el ratón: línea y extremo elegidos, a la espera del clic que fija el largo.</summary>
    private (int LineId, bool AtStart)? pending;
    private Vec2 cursorWorld;

    public override ToolInputs Inputs { get; } = new("Cambiar largo", ("Cantidad (cm, vacío = con el ratón)", "")) { OptionTexts = ["Es el largo total de la línea"], Map = [(DataField.Dist, "cantidad")] };

    public override bool DragAsTwoClicks => pending is null;

    public override string Hint => pending is not null
        ? "Cambiar largo: lleva el extremo hasta donde quieras y haz clic (Esc cancela)"
        : Inputs.IsEmpty(0)
            ? "Cambiar largo: haz clic en la línea cerca del extremo que quieres alargar o acortar"
            : Inputs.Option
                ? "Cambiar largo: haz clic en la línea cerca del extremo que se mueve; quedará del largo indicado"
                : "Cambiar largo: haz clic en la línea cerca del extremo que se mueve (positivo alarga, negativo acorta)";

    public override bool OptionIsPercent => false;
    public override string EndCaption => "Extremo que cambia";

    protected override ICommand Make(PatternDocument doc, LineEntity line, bool fromStart, Vec2 screenPx) =>
        LineEdits.ChangeLength(doc, line.Id, fromStart, Inputs.Option ? LengthMode.Total : LengthMode.Add, EditRun.Mm(Inputs, 0));

    public override void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (!Inputs.IsEmpty(0) || PopupLine is not null)
        {
            base.OnMouseDown(screenPx, worldMm);
            return;
        }
        if (pending is { } p && Editor.Document.FindLine(p.LineId) is not null)
        {
            var length = LineEdits.LengthToward(Editor.Document, p.LineId, p.AtStart, worldMm);
            if (EditRun.Run(Editor, () => LineEdits.ChangeLength(Editor.Document, p.LineId, p.AtStart, LengthMode.Total, length), Report, Note))
                pending = null;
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
            if (Inputs.IsEmpty(0) && PopupLine is null)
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
        var length = LineEdits.LengthToward(Editor.Document, p.LineId, p.AtStart, cursorWorld);
        if (length <= 0.1) return;
        Previews.Draw(dc, v, Editor.Document, $"{p.LineId}|{p.AtStart}|{length:0.##}",
            d => LineEdits.ChangeLength(d, p.LineId, p.AtStart, LengthMode.Total, length));
        Preview.LabelAt(dc, v, cursorWorld, $"{Units.Format(length)} {Units.Symbol}");
    }
}

/// <summary>Mover paralelo: clic en la línea y luego en el lado hacia el que se mueve.</summary>
internal sealed class MoveParallelTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    private readonly PreviewCache previews = new();
    private int? lineId;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Mover paralelo", ("Distancia (cm, vacío = con el ratón)", "")) { Map = [(DataField.Dist, "distancia")] };

    public bool DragAsTwoClicks => lineId is null;

    private double DistanceTo(LineEntity line, Vec2 at) =>
        Inputs.IsEmpty(0) ? Polyline.Closest(editor.Document.LinePolyline(line), at).Distance : EditRun.Mm(Inputs, 0);

    private LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Line is null
        ? "Mover paralelo: haz clic en la línea que quieres desplazar"
        : Inputs.IsEmpty(0)
            ? "Mover paralelo: haz clic donde debe quedar la línea (o escribe la distancia a la derecha) · Esc cancela"
            : "Mover paralelo: haz clic en el lado hacia el que se mueve (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is not { } line)
        {
            lineId = editor.HitLine(screenPx, view())?.Id;
            if (lineId is null) report("Haz clic sobre una línea.");
            else editor.SelectLine(lineId);
            return;
        }
        if (EditRun.Run(editor, () => LineEdits.MoveParallel(editor.Document, line.Id, DistanceTo(line, worldMm), worldMm), report, note))
            lineId = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel()
    {
        lineId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Line is not { } line) return;
        Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        var side = Side(line);
        double distance;
        try
        {
            distance = DistanceTo(line, cursor);
        }
        catch (ArgumentException)
        {
            return;
        }
        var at = cursor;
        previews.Draw(dc, v, editor.Document, $"{line.Id}|{side}|{distance:0.##}",
            d => LineEdits.MoveParallel(d, line.Id, distance, at));
        Preview.LabelAt(dc, v, cursor, $"{Units.Format(distance)} {Units.Symbol}");
    }

    private bool Side(LineEntity line)
    {
        var poly = editor.Document.LinePolyline(line);
        var (along, point, _) = Polyline.Closest(poly, cursor);
        var t = Polyline.AtDistance(poly, along).Tangent;
        var rel = cursor - point;
        return t.X * rel.Y - t.Y * rel.X >= 0;
    }
}

/// <summary>
/// Mover o copiar una línea: clic en la línea (se agarra por ese sitio) y clic donde va, o arrastrarla.
/// Con Δx / Δy escritos, Intro la mueve o copia esa distancia exacta.
/// </summary>
internal sealed class ShiftLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool copy) : ITool
{
    private readonly PreviewCache previews = new();
    private int? lineId;
    private Vec2? basePoint;
    private Vec2 cursor;

    private ToolInputs? inputs;

    public ToolInputs Inputs => inputs ??= new(Name, ("Δx (cm)", ""), ("Δy (cm)", "")) { ButtonText = "Aplicar" };

    public bool DragAsTwoClicks => lineId is null;

    private string Name => copy ? "Copiar línea" : "Mover línea";
    private LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Line is null
        ? $"{Name}: haz clic en la línea (o arrástrala)"
        : $"{Name}: haz clic donde va (Mayús: horizontal o vertical), o escribe Δx y Δy y pulsa Intro · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is null)
        {
            var line = editor.HitLine(screenPx, view());
            if (line is null)
            {
                report("Haz clic sobre una línea.");
                return;
            }
            lineId = line.Id;
            // La línea se agarra por el sitio donde se ha hecho clic (o por su punto, si había uno cerca).
            basePoint = editor.HitPoint(screenPx, view()) is { } p && line.Uses(p.Id)
                ? p.Position
                : Polyline.Closest(editor.Document.LinePolyline(line), worldMm).Point;
            editor.SelectLine(lineId);
            return;
        }
        var from = basePoint ?? worldMm;
        var at = editor.Snap(screenPx, worldMm, view()).Position;
        var to = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Editor.ConstrainAngle(from, at) : at;
        Apply(to - from);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.Snap(screenPx, worldMm, view()).Position;

    /// <summary>Valores exactos: si hay una línea bajo el cursor, la elige y aplica el desplazamiento escrito.</summary>
    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is { } line) lineId = line.Id;
        Submit();
    }

    public void Submit()
    {
        if (Line is null)
        {
            report("Primero haz clic en la línea.");
            return;
        }
        if (Inputs.IsEmpty(0) && Inputs.IsEmpty(1))
        {
            report("Escribe Δx y Δy, o haz clic en el lienzo donde va la línea.");
            return;
        }
        try
        {
            Apply(new Vec2(Inputs.IsEmpty(0) ? 0 : EditRun.Mm(Inputs, 0), Inputs.IsEmpty(1) ? 0 : EditRun.Mm(Inputs, 1)));
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    private void Apply(Vec2 delta)
    {
        var id = Line!.Id;
        if (EditRun.Run(editor, () => Make(editor.Document, id, delta), report, note))
        {
            lineId = null;
            basePoint = null;
        }
    }

    private ICommand Make(PatternDocument doc, int id, Vec2 delta) =>
        copy ? LineEdits.Copy(doc, id, delta) : LineEdits.Translate(doc, id, delta);

    public void Cancel()
    {
        lineId = null;
        basePoint = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Line is not { } line) return;
        Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        if (basePoint is not { } from) return;
        Preview.Marker(dc, v, from);
        var to = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Editor.ConstrainAngle(from, cursor) : cursor;
        var delta = to - from;
        previews.Draw(dc, v, editor.Document, $"{line.Id}|{delta}", d => Make(d, line.Id, delta));
    }
}

/// <summary>
/// Girar línea: clic cerca del extremo que queda fijo; luego clic donde debe apuntar la línea (con el
/// cursor) o Intro / pop-up para girar el ángulo escrito (positivo, sentido antihorario).
/// </summary>
internal sealed class RotateLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    private readonly PreviewCache previews = new();
    private int? lineId;
    private bool pivotAtStart;
    private LineEntity? hover;
    private bool hoverAtStart;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Girar línea", ("Ángulo (°, vacío = con el ratón)", "")) { Map = [(DataField.Ang, "giro")], ButtonText = "Aplicar" };

    public bool DragAsTwoClicks => lineId is null;

    private LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => Line is null
        ? "Girar línea: haz clic en la línea cerca del extremo que queda fijo"
        : "Girar línea: haz clic hacia donde debe apuntar, o escribe el ángulo y pulsa Intro (positivo = antihorario)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is not { } line)
        {
            if (editor.HitLine(screenPx, view()) is not { } hit)
            {
                report("Haz clic sobre una línea.");
                return;
            }
            lineId = hit.Id;
            pivotAtStart = NearStart(hit, worldMm);
            editor.SelectLine(hit.Id);
            return;
        }
        var target = editor.Snap(screenPx, worldMm, view()).Position;
        if (EditRun.Run(editor, () => LineEdits.RotateToward(editor.Document, line.Id, pivotAtStart, target), report, note)) lineId = null;
    }

    /// <summary>Valores exactos: sobre una línea, la elige (extremo más cercano como eje) y gira el ángulo escrito.</summary>
    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (Line is null && editor.HitLine(screenPx, view()) is { } hit)
        {
            lineId = hit.Id;
            pivotAtStart = NearStart(hit, worldMm);
        }
        Submit();
    }

    public void Submit()
    {
        if (Line is not { } line)
        {
            report("Primero haz clic en la línea, cerca del extremo que queda fijo.");
            return;
        }
        if (Inputs.IsEmpty(0))
        {
            report("Escribe el ángulo, o haz clic en el lienzo hacia donde debe apuntar la línea.");
            return;
        }
        if (EditRun.Run(editor, () => LineEdits.Rotate(editor.Document, line.Id, pivotAtStart, EditRun.Number(Inputs, 0)), report, note)) lineId = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        cursor = editor.Snap(screenPx, worldMm, view()).Position;
        hover = editor.HitLine(screenPx, view());
        if (hover is not null) hoverAtStart = NearStart(hover, worldMm);
    }

    public void Cancel()
    {
        lineId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        if (Line is { } line)
        {
            Preview.Polyline(dc, v, doc.LinePolyline(line), Preview.Highlight);
            Preview.Marker(dc, v, doc.FindPoint(pivotAtStart ? line.StartPointId : line.EndPointId)!.Position);
            var (id, atStart, target) = (line.Id, pivotAtStart, cursor);
            var angle = LineEdits.AngleToward(doc, id, atStart, target);
            previews.Draw(dc, v, doc, $"{id}|{atStart}|{angle:0.###}", d => LineEdits.RotateToward(d, id, atStart, target));
            var pivotPos = doc.FindPoint(pivotAtStart ? line.StartPointId : line.EndPointId)!.Position;
            var absolute = Math.Atan2(target.Y - pivotPos.Y, target.X - pivotPos.X) * 180 / Math.PI;
            Preview.LabelAt(dc, v, target, $"Giro {angle:0.#}° · a {absolute:0.#}° de la horizontal");
            return;
        }
        if (hover is null || doc.FindLine(hover.Id) is not { } h) return;
        Preview.Marker(dc, v, doc.FindPoint(hoverAtStart ? h.StartPointId : h.EndPointId)!.Position);
    }

    private bool NearStart(LineEntity line, Vec2 worldMm)
    {
        var poly = editor.Document.LinePolyline(line);
        return Polyline.Closest(poly, worldMm).Along <= Polyline.Length(poly) / 2;
    }
}

/// <summary>Dos clics: primero la línea de referencia (o el eje) y luego la línea a la que se aplica.</summary>
internal sealed class TwoLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool mirror) : ITool
{
    private readonly PreviewCache previews = new();
    private int? firstId;
    private LineEntity? hover;
    private Vec2 cursor;

    private LineEntity? First => firstId is int id ? editor.Document.FindLine(id) : null;

    public string Hint => (mirror, First is null) switch
    {
        (true, true) => "Línea espejo: haz clic en la recta que hace de eje",
        (true, false) => "Línea espejo: haz clic en la línea que quieres reflejar (Esc cancela)",
        (false, true) => "Hacer paralela: haz clic en la recta de referencia",
        (false, false) => "Hacer paralela: haz clic en la recta que se gira, cerca del extremo que queda fijo (Esc cancela)",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (First is not { } first)
        {
            firstId = line.Id;
            editor.SelectLine(line.Id);
            return;
        }
        if (EditRun.Run(editor, () => Make(editor.Document, first.Id, line.Id, worldMm), report, note)) firstId = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        hover = editor.HitLine(screenPx, view());
        cursor = worldMm;
    }

    private ICommand Make(PatternDocument doc, int first, int second, Vec2 at)
    {
        if (mirror) return LineEdits.Mirror(doc, second, first);
        var poly = doc.LinePolyline(doc.FindLine(second)!);
        var atStart = Polyline.Closest(poly, at).Along <= Polyline.Length(poly) / 2;
        return LineEdits.MakeParallel(doc, first, second, atStart);
    }

    public void Cancel()
    {
        firstId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (First is not { } first) return;
        Preview.Polyline(dc, v, editor.Document.LinePolyline(first), Preview.Highlight);
        if (hover is null || hover.Id == first.Id || editor.Document.FindLine(hover.Id) is null) return;
        var (a, b, at) = (first.Id, hover.Id, cursor);
        var poly = editor.Document.LinePolyline(hover);
        var nearStart = Polyline.Closest(poly, at).Along <= Polyline.Length(poly) / 2;
        previews.Draw(dc, v, editor.Document, $"{a}|{b}|{nearStart}", d => Make(d, a, b, at));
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
