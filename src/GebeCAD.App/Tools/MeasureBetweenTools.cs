using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Medir pieza a pieza: clic dentro de una pieza y dentro de otra. Da la distancia más corta entre sus líneas de
/// corte y la deja marcada hasta el siguiente clic. No crea nada.
/// </summary>
internal sealed class MeasurePiecesTool(Editor editor, Action<string> showResult, Action<string> report) : ITool
{
    private int? first;
    private (Vec2 A, Vec2 B, string Text)? shown;

    public string Hint => first is null
        ? "Pieza a pieza: haz clic dentro de la primera pieza"
        : "Pieza a pieza: haz clic dentro de la otra pieza (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (first is not int a || editor.Document.FindPiece(a) is null)
        {
            (first, shown) = (piece.Id, null);
            editor.SelectPiece(piece.Id);
            return;
        }
        if (piece.Id == a)
        {
            report("Haz clic dentro de otra pieza.");
            return;
        }
        var (distance, onA, onB) = Measurements.PieceToPiece(editor.Document, a, piece.Id);
        var text = $"{Units.Format(distance)} {Units.Symbol}";
        showResult($"Pieza a pieza: {text} (entre las líneas de corte de {editor.Document.FindPiece(a)!.Name} y {piece.Name})"
            + (distance == 0 ? ". Se tocan o se montan." : ""));
        (first, shown) = (null, (onA, onB, text));
    }

    public void Cancel() => (first, shown) = (null, null);

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (shown is not { } s) return;
        Preview.Polyline(dc, v, [s.A, s.B], Preview.Highlight);
        Preview.LabelAt(dc, v, (s.A + s.B) * 0.5, s.Text);
    }
}

/// <summary>Distancia entre líneas: clic en una línea y en otra. La más corta entre las dos; 0 si se cruzan. No crea nada.</summary>
internal sealed class MeasureLinesTool(Editor editor, Func<ViewTransform> view, Action<string> showResult, Action<string> report) : ITool
{
    private int? first;
    private (Vec2 A, Vec2 B, string Text)? shown;

    public string Hint => first is null
        ? "Entre líneas: haz clic en la primera línea"
        : "Entre líneas: haz clic en la otra línea (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (first is not int a || editor.Document.FindLine(a) is null)
        {
            (first, shown) = (line.Id, null);
            editor.SelectLine(line.Id);
            return;
        }
        if (line.Id == a)
        {
            report("Haz clic en otra línea.");
            return;
        }
        var (distance, onA, onB) = Measurements.LineToLine(editor.Document, a, line.Id);
        var text = $"{Units.Format(distance)} {Units.Symbol}";
        showResult($"Entre líneas: {text}" + (distance == 0 ? " (se cruzan o se tocan)" : " (lo más corto entre las dos)"));
        (first, shown) = (null, (onA, onB, text));
    }

    public void Cancel() => (first, shown) = (null, null);

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is int a && editor.Document.FindLine(a) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        if (shown is not { } s) return;
        Preview.Polyline(dc, v, [s.A, s.B], Preview.Highlight);
        Preview.LabelAt(dc, v, (s.A + s.B) * 0.5, s.Text);
    }
}
