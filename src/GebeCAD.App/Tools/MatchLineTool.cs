using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Production;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Línea de casado (0.19): clic en una línea de una pieza (del contorno o interna) para marcarla como línea donde
/// tiene que casar el cuadro o la raya; otro clic la quita. Se guarda en la orden de producción.
/// </summary>
internal sealed class MatchLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    private int? hoverLine;

    public string Hint => "Línea de casado: haz clic en una línea de una pieza para marcarla (otro clic la quita)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        if (editor.HitLine(screenPx, view()) is not { } line
            || doc.Pieces.FirstOrDefault(p => p.UsesLine(line.Id) || p.UsesInternal(line.Id)) is not { } piece)
        {
            report("Haz clic en una línea de una pieza (del contorno o interna).");
            return;
        }
        var order = doc.Order ?? ProductionOrder.CreateDefault(doc);
        var mark = new MatchLine(piece.Id, line.Id);
        var removing = order.MatchLines.Contains(mark);
        var lines = removing ? order.MatchLines.Where(m => m != mark).ToArray() : [.. order.MatchLines, mark];
        var match = order.Match == MatchKind.None && !removing ? MatchKind.Stripes : order.Match;
        if (editor.TryExecute(new SetOrderCommand(order with { MatchLines = lines, Match = match })) is { } error)
        {
            report(error);
            return;
        }
        note(removing
            ? $"Línea de casado quitada de {piece.Name}."
            : $"Línea de casado en {piece.Name}." + (order.Match == MatchKind.None ? " La orden pide casar raya: cámbialo a cuadro en la orden si hace falta." : ""));
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverLine = editor.HitLine(screenPx, view())?.Id;

    public void Cancel() => hoverLine = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hoverLine is int id && editor.Document.FindLine(id) is { } line)
            Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
    }
}
