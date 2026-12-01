using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Margen de costura: escribe el margen y haz clic en un tramo del contorno de una pieza.</summary>
internal sealed class SeamTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int LineId)? hover;

    public ToolInputs Inputs { get; } = new("Margen de costura", ("Margen (cm)", "1")) { OptionTexts = ["Aplicar a todo el contorno"] };

    public string Hint => Inputs.Option
        ? "Margen: haz clic en el contorno de una pieza para aplicarlo a todos sus tramos"
        : "Margen: haz clic en el tramo del contorno de una pieza";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic sobre el contorno de una pieza.");
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var mm)) return;
        var edge = Inputs.Option ? (int?)null : hit.Piece.EdgeIndexOf(hit.Line.Id);
        if (editor.TryExecute(new SetSeamCommand(hit.Piece.Id, edge, mm)) is { } error) report(error);
        else editor.SelectPiece(hit.Piece.Id);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) =>
        hover = editor.HitPieceEdge(screenPx, worldMm, view()) is { } h ? (h.Piece.Id, h.Line.Id) : null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hover is not { } h || editor.Document.FindPiece(h.PieceId) is not { } piece) return;
        if (Inputs.Option) Preview.Polyline(dc, v, Closed(editor.Document.PieceSewLine(piece)), Preview.Highlight);
        else if (editor.Document.FindLine(h.LineId) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
    }

    private static IReadOnlyList<Vec2> Closed(IReadOnlyList<Vec2> pts) => [.. pts, pts[0]];
}
