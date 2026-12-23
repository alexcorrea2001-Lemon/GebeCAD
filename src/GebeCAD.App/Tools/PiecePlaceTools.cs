using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Casar bordes (#52): clic en el borde de la pieza que se mueve y clic en el borde de la otra pieza donde tiene que
/// casar. La pieza se gira y se coloca (sin deformarse) con ese borde sobre el otro, por fuera. Con «Unir después», las
/// une en el mismo paso.
/// </summary>
internal sealed class MatchEdgeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : ITool
{
    private readonly PreviewCache previews = new();
    private (int PieceId, int LineId)? first;
    private (int PieceId, int LineId)? hover;
    private Vec2 mouse;

    public ToolInputs Inputs { get; } = new("Casar bordes") { OptionTexts = ["Unir las piezas después"] };

    public bool HasPopup => false;

    public string Hint => first is null
        ? "Casar bordes: haz clic en el borde de la pieza que vas a mover"
        : "Casar bordes: haz clic en el borde de la otra pieza, cerca de la punta por donde tienen que coincidir · Esc cancela";

    private (int PieceId, int LineId)? Hit(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitPieceEdge(screenPx, worldMm, view()) is { } h ? (h.Piece.Id, h.Line.Id) : null;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        if (Hit(screenPx, worldMm) is not { } hit)
        {
            report(first is null ? "Haz clic en un borde de la pieza que vas a mover." : "Haz clic en un borde de la otra pieza.");
            return;
        }
        if (first is not { } a || doc.FindPiece(a.PieceId) is null)
        {
            first = hit;
            editor.SelectPiece(hit.PieceId);
            return;
        }
        if (hit.PieceId == a.PieceId)
        {
            report("El segundo borde tiene que ser de otra pieza.");
            return;
        }
        double Len(int lineId) => Polyline.Length(doc.LinePolyline(doc.FindLine(lineId)!));
        var (la, lb) = (Len(a.LineId), Len(hit.LineId));
        if (!EditRun.Run(editor, () => PieceGroups.Together(editor.Document, a.PieceId, PieceMoves.MatchEdge(editor.Document, a.PieceId, a.LineId, hit.LineId, worldMm)), report, _ => { })) return;
        var differ = Math.Abs(la - lb) > 0.5;
        var text = differ
            ? $"Bordes casados por la punta más cercana al clic. Ojo: miden {Units.Format(la)} y {Units.Format(lb)} {Units.Symbol} (diferencia {Units.Format(Math.Abs(la - lb))} {Units.Symbol})."
            : $"Bordes casados ({Units.Format(lb)} {Units.Symbol}).";
        if (Inputs.Option)
        {
            if (differ) text += " No se unen porque no miden lo mismo.";
            else if (EditRun.Run(editor, () => PieceEdits.Join(editor.Document, hit.PieceId, a.PieceId), report, _ => { })) text += " Piezas unidas.";
        }
        note(text);
        Cancel();
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => (hover, mouse) = (Hit(screenPx, worldMm), worldMm);

    public void Cancel()
    {
        first = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        if (first is { } a && doc.FindLine(a.LineId) is { } fl) Preview.Polyline(dc, v, doc.LinePolyline(fl), Preview.Highlight);
        if (hover is not { } h || doc.FindLine(h.LineId) is not { } hl) return;
        Preview.Polyline(dc, v, doc.LinePolyline(hl), Preview.Highlight);
        if (first is { } f && f.PieceId != h.PieceId)
            previews.Draw(dc, v, doc, $"{f.LineId}|{h.LineId}|{mouse.DistanceTo(doc.LinePolyline(hl)[0]) <= mouse.DistanceTo(doc.LinePolyline(hl)[^1])}",
                d => PieceGroups.Together(d, f.PieceId, PieceMoves.MatchEdge(d, f.PieceId, f.LineId, h.LineId, mouse)));
    }
}
