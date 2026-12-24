using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Línea de hilo: clic dentro de la pieza y después dos clics (inicio y fin del hilo).</summary>
internal sealed class GrainTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int Which = 0;

    /// <summary>El hilo de la pieza, o uno más para escalar con él (0.54).</summary>
    public ToolInputs Inputs { get; } = new("Línea de hilo", ("Qué línea", "0")) { Choices = [(Which, () => ["El hilo de la pieza", "Otra, para escalar puntos con ella"])] };

    public bool HasPopup => false;

    private bool Another => Inputs.Choice(Which) == 1;

    private int? pieceId;
    private Vec2? start;
    private Vec2 cursor;

    private PieceEntity? Piece => pieceId is int id ? editor.Document.FindPiece(id) : null;

    public bool DragAsTwoClicks => start is null;

    public Vec2? Anchor => start;

    public string Hint => Another
        ? start is null ? "Otra línea de hilo: haz clic dentro de la pieza, donde empieza; después elige en cada punto con cuál crece"
            : "Otra línea de hilo: haz clic donde acaba (Mayús: horizontal o vertical · Esc cancela)"
        : start is null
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
        GebeCAD.Core.Commands.ICommand? command = null;
        try
        {
            command = Another ? GebeCAD.Core.Construction.GradeLines.Add(editor.Document, Piece.Id, start.Value, end) : new SetGrainCommand(Piece.Id, start.Value, end);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
        if (command is not null && editor.TryExecute(command) is { } error) report(error);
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
