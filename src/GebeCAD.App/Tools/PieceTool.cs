using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Crear pieza: un clic dentro de un contorno cerrado la crea al momento. También se pueden elegir
/// las líneas una a una (clic en ellas) y terminar con Intro o clic derecho.
/// </summary>
internal sealed class PieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Func<double> defaultSeamMm) : ITool
{
    private readonly List<int> chosen = [];
    private IReadOnlyList<int>? hoverContour;

    public ToolInputs Inputs { get; } = new("Crear pieza", ("Nombre (vacío = Pieza y su número)", "")) { TextFields = [0], OptionTexts = ["Añadir al modelo"] };

    public bool HasPopup => false;

    public bool UsesFinish => true;

    public string Hint => chosen.Count == 0
        ? "Crear pieza: clic dentro de un contorno cerrado (o en sus líneas una a una)"
        : $"Crear pieza: {chosen.Count} línea(s) elegidas. Sigue, o pulsa Intro para crear la pieza (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is { } line)
        {
            if (!chosen.Remove(line.Id)) chosen.Add(line.Id);
            return;
        }
        if (chosen.Count > 0)
        {
            report("Haz clic en otra línea del contorno, o pulsa Intro para crear la pieza.");
            return;
        }
        if (Contours.FindAt(editor.Document, worldMm) is not { } contour)
        {
            report("Aquí no hay un contorno cerrado. Haz clic dentro de uno, o en sus líneas una a una.");
            return;
        }
        Create(contour);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) =>
        hoverContour = chosen.Count == 0 && editor.HitLine(screenPx, view()) is null && editor.Document.PieceAt(worldMm) is null
            ? Contours.FindAt(editor.Document, worldMm)
            : null;

    public void Finish()
    {
        chosen.RemoveAll(id => editor.Document.FindLine(id) is null);
        if (chosen.Count == 0)
        {
            report("Haz clic dentro de un contorno cerrado, o elige sus líneas.");
            return;
        }
        Create(chosen.ToArray());
    }

    public void Cancel() => chosen.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var id in (IEnumerable<int>?)hoverContour ?? chosen)
            if (editor.Document.FindLine(id) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
    }

    private void Create(IReadOnlyList<int> lineIds)
    {
        string? name = Inputs.IsEmpty(0) ? null : Inputs.Values[0].Trim();
        if (name is not null && Core.Model.PieceEntity.ValidateName(name) is { } wrong)
        {
            report(wrong);
            return;
        }
        var command = new CreatePieceCommand(lineIds, name, defaultSeamMm());
        var whole = Inputs.Option ? new SequenceCommand("Crear pieza", _ => command, d => PieceMaking.AddToModel(d, command.CreatedId)) : (Core.Commands.ICommand)command;
        if (editor.TryExecute(whole) is { } error)
        {
            report(error);
            return;
        }
        Inputs.Values[0] = ""; // el nombre es de esta pieza, no de la siguiente
        chosen.Clear();
        hoverContour = null;
        editor.SelectPiece(command.CreatedId);
    }
}
