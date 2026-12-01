using System.Windows;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

internal sealed class LineTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private static readonly Pen PreviewPen = CreatePreviewPen();
    private int? startId;
    private Vec2 cursorPx;

    public string Hint => startId is null
        ? "Línea: haz clic en el primer punto"
        : "Línea: haz clic en el segundo punto (Esc para cancelar)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var hit = editor.HitPoint(screenPx, view());
        if (hit is null)
        {
            report("Haz clic sobre un punto existente.");
            return;
        }

        if (startId is not int start || editor.Document.FindPoint(start) is null)
        {
            startId = hit.Id;
            editor.SelectPoint(hit.Id);
            return;
        }

        var command = new AddLineCommand(start, hit.Id);
        if (editor.TryExecute(command) is { } error)
        {
            report(error);
            return;
        }
        startId = null;
        editor.SelectLine(command.CreatedId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) =>
        cursorPx = editor.HitPoint(screenPx, view()) is { } p ? view().WorldToScreen(p.Position) : screenPx;

    public void Cancel() => startId = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (startId is not int id || editor.Document.FindPoint(id) is not { } start) return;
        var a = v.WorldToScreen(start.Position);
        dc.DrawLine(PreviewPen, new Point(a.X, a.Y), new Point(cursorPx.X, cursorPx.Y));
        var end = v.ScreenToWorld(cursorPx);
        Preview.LabelAt(dc, v, end, $"{GebeCAD.Core.Input.InputParser.FormatCm(start.Position.DistanceTo(end))} cm");
    }

    private static Pen CreatePreviewPen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)), 1) { DashStyle = DashStyles.Dash };
        pen.Freeze();
        return pen;
    }
}
