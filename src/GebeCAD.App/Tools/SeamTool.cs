using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Margen de costura: escribe el margen y haz clic en un tramo del contorno de una pieza. Con «Solo tallas» (0.19)
/// el margen es una excepción de esas tallas (la base sigue con el general).
/// </summary>
internal sealed class SeamTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int LineId)? hover;
    private Vec2 mouse;

    public ToolInputs Inputs { get; } = new("Margen de costura", ("Margen (cm)", "1"), ("Solo tallas (vacío = todas; p. ej. 44-48)", ""),
        ("En cuña: margen en la otra punta (cm, vacío = igual en toda la línea)", ""))
    {
        OptionTexts = ["Aplicar a todo el contorno"],
        TextFields = [1],
        Map = [(GebeCAD.Core.Input.DataField.Dist, "margen"), null, null],
        More = [1, 2],
        // En cuña va una sola línea y para todas las tallas.
        ShowIf = [(1, x => string.IsNullOrWhiteSpace(x.Values[2])), (2, x => !x.Options[0] && string.IsNullOrWhiteSpace(x.Values[1]))],
    };

    private bool Taper => !Inputs.IsEmpty(2);

    private string Sizes => Inputs.Values[1].Trim();

    public string Hint => (Inputs.Option
        ? "Margen: haz clic en el contorno de una pieza para aplicarlo a todos sus tramos"
        : Taper ? "Margen en cuña: haz clic en el tramo, cerca de la punta que lleva el primer margen"
        : "Margen: haz clic en el tramo del contorno de una pieza")
        + (Sizes.Length > 0 ? $" (solo tallas {Sizes})" : "");

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic sobre el contorno de una pieza.");
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var mm)) return;
        if (Taper)
        {
            if (Inputs.Option || Sizes.Length > 0)
            {
                report("En cuña se pone de una línea en una y para todas las tallas: quita «todo el contorno» y «Solo tallas».");
                return;
            }
            if (!Inputs.TryGetMm(2, report, out var far)) return;
            var poly = editor.Document.LinePolyline(hit.Line);
            var atStart = Polyline.Closest(poly, worldMm).Along <= Polyline.Length(poly) / 2;
            if (editor.TryExecute(new SetSeamTaperCommand(hit.Piece.Id, hit.Line.Id, atStart ? mm : far, atStart ? far : mm)) is { } wedge) report(wedge);
            else editor.SelectPiece(hit.Piece.Id);
            return;
        }
        var edge = Inputs.Option ? (int?)null : hit.Piece.EdgeIndexOf(hit.Line.Id);
        if (Sizes.Length > 0)
        {
            var doc = editor.Document;
            var (sizes, wrong) = GebeCAD.Core.Production.Cutting.ParseSizes(doc.Sizes, Sizes);
            if (wrong is not null)
            {
                report(wrong);
                return;
            }
            var chosen = sizes ?? doc.Sizes.Names;
            if (chosen.All(n => n == doc.Sizes.BaseName))
            {
                report($"La talla base ({doc.Sizes.BaseName}) usa el margen general: deja «Solo tallas» vacío.");
                return;
            }
            int[] edges = edge is int one ? [one] : Enumerable.Range(0, hit.Piece.Edges.Count).ToArray();
            var model = GebeCAD.Core.Production.Cutting.WithSeamBySize(doc, doc.Model, hit.Piece.Id, edges, chosen, mm);
            if (editor.TryExecute(new SetModelCommand(model)) is { } failed) report(failed);
            else editor.SelectPiece(hit.Piece.Id);
            return;
        }
        if (editor.TryExecute(new SetSeamCommand(hit.Piece.Id, edge, mm)) is { } error) report(error);
        else editor.SelectPiece(hit.Piece.Id);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        mouse = worldMm;
        hover = editor.HitPieceEdge(screenPx, worldMm, view()) is { } h ? (h.Piece.Id, h.Line.Id) : null;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hover is not { } h || editor.Document.FindPiece(h.PieceId) is not { } piece) return;
        if (Inputs.Option) Preview.Polyline(dc, v, Closed(editor.Document.PieceSewLine(piece)), Preview.Highlight);
        else if (editor.Document.FindLine(h.LineId) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        if (Taper && editor.Document.FindLine(h.LineId) is { } wedge)
        {
            var ends = editor.Document.LinePolyline(wedge);
            Preview.Marker(dc, v, Polyline.Closest(ends, mouse).Along <= Polyline.Length(ends) / 2 ? ends[0] : ends[^1]);
        }
    }

    private static IReadOnlyList<Vec2> Closed(IReadOnlyList<Vec2> pts) => [.. pts, pts[0]];
}
