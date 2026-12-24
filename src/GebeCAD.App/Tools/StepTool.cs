using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Un sitio de una línea: el clic (con imán a sus puntos) o la distancia escrita en Ini o en Fin.</summary>
internal readonly record struct LinePlace(int LineId, int? PointId, Vec2 At, double Along);

/// <summary>Base de las herramientas de líneas que van por pasos (0.30): ratón con imán, ejecutar, vista previa y sitios de una línea.</summary>
internal abstract class StepTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    protected readonly Editor Editor = editor;
    protected readonly PreviewCache Previews = new();

    /// <summary>Ratón, con imán a los puntos.</summary>
    protected Vec2 Cursor { get; private set; }

    /// <summary>Ratón sin imán.</summary>
    protected Vec2 Mouse { get; private set; }

    protected Vec2 MouseScreen { get; private set; }

    protected ViewTransform View => view();

    protected PatternDocument Doc => Editor.Document;

    public abstract string Hint { get; }
    public abstract ToolInputs Inputs { get; }
    ToolInputs? ITool.Inputs => HasInputs ? Inputs : null;

    /// <summary>¿Tiene caja de datos?</summary>
    protected virtual bool HasInputs => true;

    public virtual bool HasPopup => HasInputs;

    public virtual bool UsesFinish => false;

    /// <summary>Todo está marcado y dibujado: solo falta el último clic (0.53).</summary>
    protected virtual bool IsDrawn => false;

    /// <summary>¿Puede hacerlo ya «Aplicar»? Con el dibujo a la vista, sí. «Aceptar», que también sale, solo si hay algo escrito.</summary>
    public bool CanSubmit(bool keepGoing) => IsDrawn && (keepGoing || Inputs.HasTyped);

    /// <summary>Hace lo que se ve dibujado, como un clic donde está el ratón.</summary>
    public virtual void Submit()
    {
        if (IsDrawn) OnMouseDown(View.WorldToScreen(Mouse), Mouse);
    }

    public virtual void Finish() { }

    public virtual void ApplyAt(Vec2 screenPx, Vec2 worldMm) => OnMouseDown(screenPx, worldMm);

    protected abstract void Click(Vec2 screenPx, Vec2 worldMm);

    public abstract void Cancel();

    /// <summary>Todavía no se ha elegido nada: pulsar y soltar en otro sitio cuenta como dos clics.</summary>
    protected virtual bool AtStart => false;

    public bool DragAsTwoClicks => AtStart;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        Track(screenPx, worldMm);
        Click(screenPx, worldMm);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => Track(screenPx, worldMm);

    private void Track(Vec2 screenPx, Vec2 worldMm) =>
        (MouseScreen, Mouse, Cursor) = (screenPx, worldMm, Editor.Snap(screenPx, worldMm, view()).Position);

    protected void Say(string message) => report(message);

    protected void Tell(string message) => note(message);

    protected bool Run(Func<ICommand> make) => EditRun.Run(Editor, make, report, note);

    /// <summary>Lee valores escritos; si algo no vale, lo dice y devuelve false.</summary>
    protected bool Try(Action read)
    {
        try
        {
            read();
            return true;
        }
        catch (ArgumentException e)
        {
            report(e.Message);
            return false;
        }
    }

    protected LineEntity? Find(int? lineId) => lineId is int id ? Doc.FindLine(id) : null;

    /// <summary>Línea bajo el ratón; si no hay, lo dice.</summary>
    protected LineEntity? LineUnder(Vec2 screenPx)
    {
        var line = Editor.HitLine(screenPx, view());
        if (line is null) report("Haz clic sobre una línea.");
        return line;
    }

    /// <summary>Sitio de la línea bajo el ratón, o el de Ini o Fin si están escritos. Null (y lo dice) si no hay línea o no vale.</summary>
    protected LinePlace? PlaceUnder(Vec2 screenPx, Vec2 worldMm, int ini, int fin, int? onlyLine = null)
    {
        var line = LineUnder(screenPx);
        if (line is null) return null;
        if (onlyLine is int only && line.Id != only)
        {
            report("Haz clic en la misma línea.");
            return null;
        }
        LinePlace? place = null;
        return Try(() => place = PlaceOn(line, screenPx, worldMm, ini, fin)) ? place : null;
    }

    /// <summary>
    /// Un sitio ya elegido con un clic: si después se escribe Ini o Fin, manda lo escrito (0.53). Lo que no vale se queda donde estaba, o lo dice
    /// (ArgumentException) si es estricto.
    /// </summary>
    protected LinePlace Placed(LinePlace place, int ini, int fin, bool strict = false)
    {
        if ((Inputs.IsEmpty(ini) && Inputs.IsEmpty(fin)) || Find(place.LineId) is not { } line) return place;
        try
        {
            return PlaceOn(line, default, place.At, ini, fin);
        }
        catch (ArgumentException) when (!strict)
        {
            return place;
        }
    }

    protected LinePlace PlaceOn(LineEntity line, Vec2 screenPx, Vec2 worldMm, int ini, int fin)
    {
        var poly = Doc.LinePolyline(line);
        var length = Polyline.Length(poly);
        var typed = EditRun.OptionalMm(Inputs, ini) ?? (EditRun.OptionalMm(Inputs, fin) is double f ? length - f : null);
        if (typed is double mm)
        {
            if (mm < -1e-6 || mm > length + 1e-6) throw new ArgumentException($"La línea mide {Units.Format(length)} {Units.Symbol}: esa distancia se sale.");
            var at = Polyline.AtDistance(poly, mm).Point;
            return new LinePlace(line.Id, line.PointIds.Where(id => Doc.FindPoint(id)!.Position.DistanceTo(at) < 0.01).Cast<int?>().FirstOrDefault(), at, mm);
        }
        if (Editor.HitPoint(screenPx, view()) is { } p && line.Uses(p.Id))
            return new LinePlace(line.Id, p.Id, p.Position, Polyline.Closest(poly, p.Position).Along);
        var (along, point, _) = Polyline.Closest(poly, worldMm);
        return new LinePlace(line.Id, null, point, along);
    }

    /// <summary>Todo lo escrito y marcado: parte de la clave de la vista previa.</summary>
    protected string Typed => string.Join("|", Inputs.Values) + string.Join("|", Inputs.Options);

    protected void Ghost(DrawingContext dc, ViewTransform v, string key, Func<PatternDocument, ICommand> make) =>
        Previews.Draw(dc, v, Doc, key + "|" + Typed, make);

    protected void Glow(DrawingContext dc, ViewTransform v, int? lineId)
    {
        if (Find(lineId) is { } line) Preview.Polyline(dc, v, Doc.LinePolyline(line), Preview.Highlight);
    }

    /// <summary>Marca el sitio donde caería el clic si el ratón está sobre una línea.</summary>
    protected void MarkPlace(DrawingContext dc, ViewTransform v, int ini, int fin)
    {
        if (Editor.HitLine(MouseScreen, v) is not { } line) return;
        try
        {
            Preview.Marker(dc, v, PlaceOn(line, MouseScreen, Mouse, ini, fin).At);
        }
        catch (ArgumentException)
        {
        }
    }

    protected static string Cm(double mm) => $"{Units.Format(mm)} {Units.Symbol}";

    public virtual void Render(DrawingContext dc, ViewTransform v) { }

    public virtual double? Live(DataField field) => null;

    public virtual Vec2? Anchor => null;
}
