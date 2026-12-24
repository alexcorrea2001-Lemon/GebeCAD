using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICommand = GebeCAD.Core.Commands.ICommand;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Añadir punto: clic en la línea donde va el punto (la forma no cambia), o distancia exacta con el pop-up.</summary>
internal sealed class AddPointTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : LineEndTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Añadir punto", ("Distancia (cm o %, vacío = donde hagas clic)", "")) { OptionTexts = ["Es un porcentaje (%) de la línea"] };

    public override string Hint => Inputs.IsEmpty(0)
        ? "Añadir punto: haz clic en la línea donde quieres el punto nuevo (o escribe una distancia a la derecha)"
        : "Añadir punto: haz clic en la línea cerca del extremo desde el que mides";

    /// <summary>Sin nada escrito, donde se hace clic; con una distancia, ahí (0.53).</summary>
    private bool AtClick => PopupLine is null && Inputs.IsEmpty(0);

    protected override ICommand Make(PatternDocument doc, LineEntity line, bool fromStart, Vec2 screenPx)
    {
        var poly = doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        double along;
        if (AtClick) along = Polyline.Closest(poly, View().ScreenToWorld(screenPx)).Along;
        else
        {
            var value = Inputs.Option ? length * EditRun.Number(Inputs, 0) / 100 : EditRun.Mm(Inputs, 0);
            along = fromStart ? value : length - value;
        }
        return LineEdits.InsertPoint(doc, line.Id, along);
    }

    protected override string Key(LineEntity line, bool fromStart) =>
        AtClick ? $"{line.Id}|{HoverScreen}" : base.Key(line, fromStart);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (!AtClick)
        {
            base.Render(dc, v);
            return;
        }
        if (Editor.HitLine(HoverScreen, View()) is { } line)
            Preview.Marker(dc, v, Polyline.Closest(Editor.Document.LinePolyline(line), View().ScreenToWorld(HoverScreen)).Point);
    }
}

/// <summary>Quitar punto o Esquina / curva: clic en un punto intermedio de una línea.</summary>
internal sealed class LinePointTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool toggle) : ITool
{
    private (LineEntity Line, PointEntity Point)? hover;
    private LineEntity? hoverLine;
    private Vec2 hoverWorld;

    public string Hint => LineEdits.MiddlePoints(editor.Document).Count == 0
        ? (toggle ? "Esquina / curva" : "Quitar punto")
            + ": ninguna línea tiene puntos en medio. Dibuja una curva o pon uno con «Añadir punto»"
        : toggle
            ? "Esquina / curva: haz clic en uno de los puntos marcados (los de en medio de una línea) para cambiarlo de esquina a curva o al revés"
            : "Quitar punto: haz clic en uno de los puntos marcados (los de en medio de una línea)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Find(screenPx) is not { } found)
        {
            report(editor.HitPoint(screenPx, view()) is null
                ? "Haz clic sobre uno de los puntos marcados de una línea (los que tiene en medio)."
                : toggle
                    ? "Ese punto es un extremo: solo los puntos de en medio de una línea pueden ser esquina o curva."
                    : "Ese punto es un extremo de la línea: «Quitar punto» solo quita puntos de en medio. Para borrar el punto, elígelo con Seleccionar y pulsa Supr.");
            return;
        }
        var (line, point) = found;
        EditRun.Run(editor, () => toggle
            ? LineEdits.ToggleCorner(editor.Document, line.Id, point.Id)
            : LineEdits.RemovePoint(editor.Document, line.Id, point.Id), report, note);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        hover = Find(screenPx);
        hoverLine = editor.HitLine(screenPx, view());
        hoverWorld = worldMm;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        // Todos los puntos que valen aquí (los de en medio de las líneas), marcados antes de hacer clic.
        foreach (var (_, id) in LineEdits.MiddlePoints(editor.Document))
            if (editor.Document.FindPoint(id) is { } mp) dc.DrawEllipse(null, Preview.Pen, Preview.P(v.WorldToScreen(mp.Position)), 4, 4);
        // Pista: los puntos de en medio de la línea bajo el cursor (los únicos que valen aquí).
        if (hover is null && hoverLine is not null && editor.Document.FindLine(hoverLine.Id) is { } under)
        {
            var inner = under.PointIds.Skip(1).Take(under.PointIds.Count - 2).ToArray();
            foreach (var id in inner) if (editor.Document.FindPoint(id) is { } ip) Preview.Marker(dc, v, ip.Position);
            if (inner.Length == 0) Preview.LabelAt(dc, v, hoverWorld, "Esta línea no tiene puntos en medio");
        }
        if (hover is not { } h || editor.Document.FindLine(h.Line.Id) is not { } line || editor.Document.FindPoint(h.Point.Id) is not { } point) return;
        Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        Preview.Marker(dc, v, point.Position);
        if (toggle)
        {
            var index = line.PointIds.ToList().IndexOf(point.Id);
            Preview.LabelAt(dc, v, point.Position, line.IsCorner(index) ? "Esquina → curva" : "Curva → esquina");
        }
    }

    /// <summary>Punto bajo el cursor y la línea en la que es intermedio (la de debajo del cursor si hay varias).</summary>
    private (LineEntity, PointEntity)? Find(Vec2 screenPx)
    {
        if (editor.HitPoint(screenPx, view()) is not { } point) return null;
        bool Interior(LineEntity l) => l.PointIds.Skip(1).Take(l.PointIds.Count - 2).Contains(point.Id);
        var under = editor.HitLine(screenPx, view());
        var line = under is not null && Interior(under) ? under : editor.Document.Lines.FirstOrDefault(Interior);
        return line is null ? null : (line, point);
    }
}

/// <summary>Base de las herramientas que eligen con un rectángulo de selección o con clic (Mayús añade o quita).</summary>
internal abstract class BoxSelectTool(Editor editor, Func<ViewTransform> view) : ITool
{
    private const double DragPx = 4;
    private Vec2? pressAt;
    private Vec2 current;

    protected Editor Ed => editor;
    protected Func<ViewTransform> View => view;

    public abstract string Hint { get; }
    public bool ActsOnPress => true;

    public virtual void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        pressAt = screenPx;
        current = screenPx;
    }

    public virtual void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (pressAt is not null) current = screenPx;
    }

    public virtual void OnMouseUp(Vec2 screenPx, Vec2 worldMm)
    {
        if (pressAt is not { } start) return;
        pressAt = null;
        var add = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (start.DistanceTo(screenPx) < DragPx) Clicked(screenPx, worldMm, add);
        else
        {
            var a = view().ScreenToWorld(start);
            var b = view().ScreenToWorld(screenPx);
            Boxed(new Vec2(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Vec2(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)), add);
        }
    }

    protected abstract void Clicked(Vec2 screenPx, Vec2 worldMm, bool add);

    /// <summary>Rectángulo en coordenadas del mundo (mínimo y máximo).</summary>
    protected abstract void Boxed(Vec2 min, Vec2 max, bool add);

    public virtual void Cancel() => pressAt = null;

    public virtual void Render(DrawingContext dc, ViewTransform v)
    {
        if (pressAt is { } start && start.DistanceTo(current) >= DragPx)
            dc.DrawRectangle(null, Preview.Pen, new Rect(Preview.P(start), Preview.P(current)));
    }

    protected static bool Inside(Vec2 p, Vec2 min, Vec2 max) => p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y;
}

/// <summary>Reducir puntos: clic en una línea, o rectángulo que abarque las líneas enteras.</summary>
internal sealed class ReducePointsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : BoxSelectTool(editor, view), ITool
{
    public ToolInputs Inputs { get; } = new("Reducir puntos", ("Tolerancia (mm)", "0,5"));

    public override string Hint => "Reducir puntos: haz clic en una línea o encierra varias en un rectángulo";

    protected override void Clicked(Vec2 screenPx, Vec2 worldMm, bool add)
    {
        if (Ed.HitLine(screenPx, View()) is not { } line)
        {
            report("Haz clic sobre una línea o arrastra un rectángulo alrededor de las líneas.");
            return;
        }
        Reduce([line.Id]);
    }

    protected override void Boxed(Vec2 min, Vec2 max, bool add)
    {
        var ids = Ed.Document.Lines.Where(l => Ed.Document.LineVertices(l).All(p => Inside(p, min, max))).Select(l => l.Id).ToArray();
        if (ids.Length == 0) report("El rectángulo no encierra ninguna línea entera.");
        else Reduce(ids);
    }

    private void Reduce(int[] ids) =>
        EditRun.Run(Ed, () => LineEdits.Reduce(Ed.Document, ids, EditRun.Number(Inputs, 0)), report, note);
}

/// <summary>Mover puntos: elige puntos (rectángulo o clic; Mayús añade o quita) y escribe el desplazamiento.</summary>
internal sealed class MovePointsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : BoxSelectTool(editor, view), ITool
{
    private readonly List<int> selected = [];

    public ToolInputs Inputs { get; } = new("Mover puntos", ("Δx (cm)", ""), ("Δy (cm)", "")) { Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical")], ButtonText = "Aplicar" };

    private Vec2? grabWorld;
    private Vec2 dragWorld;
    private readonly PreviewCache preview = new();

    /// <summary>Lo que se mueven: lo escrito manda sobre lo arrastrado, y si falta una de las dos es 0 (0.53).</summary>
    private Vec2 Delta(Vec2 dragged) => DataEntry.Offset(EditRun.OptionalMm(Inputs, 0), EditRun.OptionalMm(Inputs, 1), dragged);

    public override string Hint => selected.Count == 0
        ? "Mover puntos: encierra los puntos en un rectángulo o haz clic en ellos (Mayús añade o quita)"
        : $"Mover puntos: {selected.Count} elegidos; arrastra uno de ellos para moverlos, o escribe Δx y Δy y pulsa Intro";

    public override void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        // Pulsar sobre un punto ya elegido: se arrastran todos los elegidos.
        if (Ed.HitPoint(screenPx, View()) is { } p && selected.Contains(p.Id))
        {
            grabWorld = dragWorld = p.Position;
            return;
        }
        grabWorld = null;
        base.OnMouseDown(screenPx, worldMm);
    }

    public override void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (grabWorld is not null) dragWorld = Ed.Snap(screenPx, worldMm, View()).Position;
        else base.OnMouseMove(screenPx, worldMm);
    }

    public override void OnMouseUp(Vec2 screenPx, Vec2 worldMm)
    {
        if (grabWorld is not { } from)
        {
            base.OnMouseUp(screenPx, worldMm);
            return;
        }
        grabWorld = null;
        var to = Ed.Snap(screenPx, worldMm, View()).Position;
        if (to.DistanceTo(from) <= LineEdits.SameSpotMm) return;
        var ids = selected.ToArray();
        EditRun.Run(Ed, () => PointEdits.MovePoints(Ed.Document, ids, Delta(to - from)), report, note);
    }

    protected override void Clicked(Vec2 screenPx, Vec2 worldMm, bool add)
    {
        if (!add) selected.Clear();
        if (Ed.HitPoint(screenPx, View()) is { } p && !selected.Remove(p.Id)) selected.Add(p.Id);
    }

    protected override void Boxed(Vec2 min, Vec2 max, bool add)
    {
        if (!add) selected.Clear();
        foreach (var p in Ed.Document.Points)
            if (Inside(p.Position, min, max) && !selected.Contains(p.Id)) selected.Add(p.Id);
    }

    public void Submit()
    {
        selected.RemoveAll(id => Ed.Document.FindPoint(id) is null);
        if (selected.Count == 0)
        {
            report("Primero elige los puntos que quieres mover.");
            return;
        }
        if (Inputs.IsEmpty(0) && Inputs.IsEmpty(1))
        {
            report("Escribe Δx y Δy, o arrastra uno de los puntos elegidos.");
            return;
        }
        var ids = selected.ToArray();
        EditRun.Run(Ed, () => PointEdits.MovePoints(Ed.Document, ids, Delta(Vec2.Zero)), report, note);
    }

    /// <summary>Valores exactos: mueve los puntos elegidos (si no hay, el de debajo del cursor).</summary>
    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (selected.Count == 0 && Ed.HitPoint(screenPx, View()) is { } p) selected.Add(p.Id);
        Submit();
    }

    public override void Cancel()
    {
        base.Cancel();
        selected.Clear();
        grabWorld = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        base.Render(dc, v);
        var delta = grabWorld is { } from ? dragWorld - from : Vec2.Zero;
        try
        {
            delta = Delta(delta);
        }
        catch (ArgumentException)
        {
            // Mientras se escribe, lo que hay puede no ser todavía un número.
        }
        var ids = selected.Where(id => Ed.Document.FindPoint(id) is not null).ToArray();
        if (ids.Length > 0 && delta.Length > LineEdits.SameSpotMm)
            preview.Draw(dc, v, Ed.Document, $"{string.Join(",", ids)}|{delta}", d => PointEdits.MovePoints(d, ids, delta));
        foreach (var id in selected)
            if (Ed.Document.FindPoint(id) is { } p) Preview.Marker(dc, v, p.Position + delta);
        if (grabWorld is not null || delta != Vec2.Zero) Preview.LabelAt(dc, v, grabWorld is null && ids.Length > 0 ? Ed.Document.FindPoint(ids[0])!.Position + delta : dragWorld, $"Δx {Units.Format(delta.X)}  Δy {Units.Format(delta.Y)} {Units.Symbol}");
    }
}

/// <summary>Alinear puntos: dos clics fijan la recta (Mayús en el segundo: horizontal o vertical); luego se eligen los puntos y clic derecho.</summary>
internal sealed class AlignPointsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note)
    : BoxSelectTool(editor, view), ITool
{
    private readonly List<int> selected = [];
    private int? firstId;
    private Vec2? first;
    private Vec2? second;

    public override string Hint => first is null
        ? "Alinear puntos: haz clic en el primer punto de la recta"
        : second is null
            ? "Alinear puntos: haz clic en el segundo punto de la recta (Mayús: horizontal o vertical)"
            : $"Alinear puntos: elige los puntos que se alinean ({selected.Count}); Intro para alinearlos";

    public bool UsesFinish => true;

    protected override void Clicked(Vec2 screenPx, Vec2 worldMm, bool add)
    {
        var hit = Ed.HitPoint(screenPx, View());
        if (first is null || second is null)
        {
            if (hit is null)
            {
                report("Haz clic sobre un punto.");
                return;
            }
            if (first is not { } a)
            {
                firstId = hit.Id;
                first = hit.Position;
                return;
            }
            if (hit.Id == firstId)
            {
                report("Elige otro punto para la recta.");
                return;
            }
            second = add ? Straight(a, hit.Position) : hit.Position;
            return;
        }
        if (hit is not null && !selected.Remove(hit.Id)) selected.Add(hit.Id);
    }

    protected override void Boxed(Vec2 min, Vec2 max, bool add)
    {
        if (first is null || second is null) return;
        foreach (var p in Ed.Document.Points)
            if (Inside(p.Position, min, max) && p.Id != firstId && !selected.Contains(p.Id)) selected.Add(p.Id);
    }

    public void Finish()
    {
        if (first is not { } a || second is not { } b)
        {
            report("Primero marca los dos puntos de la recta.");
            return;
        }
        selected.RemoveAll(id => Ed.Document.FindPoint(id) is null);
        var ids = selected.ToArray();
        if (EditRun.Run(Ed, () => PointEdits.AlignThrough(Ed.Document, a, b, ids), report, note)) Cancel();
    }

    public override void Cancel()
    {
        base.Cancel();
        selected.Clear();
        first = second = null;
        firstId = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        base.Render(dc, v);
        if (first is { } a)
        {
            Preview.Marker(dc, v, a);
            if (second is { } b)
            {
                var d = b - a;
                var far = d * (100000 / Math.Max(d.Length, 1e-9));
                Preview.Polyline(dc, v, [a - far, a + far], Preview.Pen);
            }
        }
        foreach (var id in selected)
            if (Ed.Document.FindPoint(id) is { } p) Preview.Marker(dc, v, p.Position);
    }

    private static Vec2 Straight(Vec2 from, Vec2 to)
    {
        var d = to - from;
        return Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vec2(to.X, from.Y) : new Vec2(from.X, to.Y);
    }
}
