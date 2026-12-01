using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Piquete: clic sobre el contorno de una pieza (con imán a los puntos del contorno).</summary>
internal sealed class NotchTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private Vec2? hover;

    public string Hint => "Piquete: haz clic en el contorno de una pieza, en el sitio del piquete";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Locate(screenPx, worldMm) is not { } at)
        {
            report("Haz clic sobre el contorno de una pieza.");
            return;
        }
        if (editor.TryExecute(new AddNotchCommand(at.PieceId, at.LineId, at.Along)) is { } error) report(error);
        else editor.SelectPiece(at.PieceId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hover = Locate(screenPx, worldMm)?.Position;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hover is { } p) Preview.Marker(dc, v, p);
    }

    private (int PieceId, int LineId, double Along, Vec2 Position)? Locate(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit) return null;
        var poly = editor.Document.LinePolyline(hit.Line);
        var target = editor.HitPoint(screenPx, view()) is { } p && hit.Line.Uses(p.Id) ? p.Position : worldMm;
        var (along, point, _) = Polyline.Closest(poly, target);
        return (hit.Piece.Id, hit.Line.Id, along, point);
    }
}
