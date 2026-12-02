using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Curva por puntos: cada clic añade un punto (existente con imán, o nuevo). Intro, doble clic o clic derecho termina.</summary>
internal sealed class CurveTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly List<(int? ExistingId, Vec2 Position)> clicks = [];
    private Vec2 cursor;

    public bool UsesFinish => true;

    public string Hint => clicks.Count switch
    {
        0 => "Curva: haz clic en el primer punto",
        1 => "Curva: haz clic en el siguiente punto",
        _ => "Curva: sigue haciendo clic; Intro, doble clic o clic derecho para terminar (Esc cancela)",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var click = Snap(screenPx, worldMm);
        if (clicks.Count > 0 && clicks[^1].Position.NearlyEquals(click.Position)) return;
        clicks.Add(click);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = Snap(screenPx, worldMm).Position;

    public void Finish()
    {
        if (clicks.Count < 2)
        {
            report("Una curva necesita al menos dos puntos.");
            return;
        }
        var command = Construct.Curve(clicks);
        if (editor.TryExecute(command) is { } error)
        {
            report(error);
            return;
        }
        clicks.Clear();
        editor.SelectLine(command.CreatedLineIds[0]);
    }

    public void Cancel() => clicks.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (clicks.Count == 0) return;
        var pts = clicks.Select(c => c.Position).Append(cursor).ToList();
        var shape = pts.Count >= 3 ? CatmullRom.Sample(pts, 24) : pts;
        Preview.Polyline(dc, v, shape, Preview.Pen);
        Preview.LabelAt(dc, v, cursor, $"{Units.Format(Polyline.Length(shape))} {Units.Symbol}");
        foreach (var c in clicks) Preview.Marker(dc, v, c.Position);
    }

    private (int? ExistingId, Vec2 Position) Snap(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitPoint(screenPx, view()) is { } p ? (p.Id, p.Position) : (null, worldMm);
}
