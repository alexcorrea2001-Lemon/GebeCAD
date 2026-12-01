using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Línea de hilo: clic dentro de la pieza y después dos clics (inicio y fin del hilo).</summary>
internal sealed class GrainTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? pieceId;
    private Vec2? start;
    private Vec2 cursor;

    private PieceEntity? Piece => pieceId is int id ? editor.Document.FindPiece(id) : null;

    public string Hint => Piece is null ? "Línea de hilo: haz clic dentro de la pieza"
        : start is null ? "Línea de hilo: haz clic en el inicio del hilo"
        : "Línea de hilo: haz clic en el final del hilo (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var p = editor.HitPoint(screenPx, view())?.Position ?? worldMm;
        if (Piece is null)
        {
            var piece = editor.Document.PieceAt(worldMm);
            if (piece is null)
            {
                report("Haz clic dentro de una pieza.");
                return;
            }
            pieceId = piece.Id;
            editor.SelectPiece(piece.Id);
            return;
        }
        if (start is not { } a)
        {
            start = p;
            return;
        }
        if (editor.TryExecute(new SetGrainCommand(Piece.Id, a, p)) is { } error) report(error);
        Cancel();
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.HitPoint(screenPx, view())?.Position ?? worldMm;

    public void Cancel()
    {
        pieceId = null;
        start = null;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is { } a) Preview.Polyline(dc, v, [a, cursor], Preview.Pen);
    }
}
