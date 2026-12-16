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

    public bool DragAsTwoClicks => start is null;

    public Vec2? Anchor => start;

    public string Hint => start is null
        ? "Línea de hilo: haz clic dentro de la pieza, en el inicio del hilo (o arrástralo)"
        : "Línea de hilo: haz clic en el final del hilo (Mayús: horizontal o vertical · Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var p = editor.HitPoint(screenPx, view())?.Position ?? worldMm;
        if (Piece is null || start is null)
        {
            // El primer clic, dentro de la pieza, elige la pieza y es el inicio del hilo.
            var piece = editor.Document.PieceAt(worldMm);
            if (piece is null)
            {
                report("Haz clic dentro de una pieza, donde empieza el hilo.");
                return;
            }
            pieceId = piece.Id;
            start = p;
            editor.SelectPiece(piece.Id);
            return;
        }
        var end = System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) ? Editor.ConstrainAngle(start.Value, p) : p;
        if (editor.TryExecute(new SetGrainCommand(Piece.Id, start.Value, end)) is { } error) report(error);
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
