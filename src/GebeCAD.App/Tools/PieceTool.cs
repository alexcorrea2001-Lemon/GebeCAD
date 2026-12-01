using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Crear pieza: clic en las líneas del contorno (otro clic la quita); Intro, doble clic o clic derecho para crearla.</summary>
internal sealed class PieceTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly List<int> chosen = [];

    public string Hint => chosen.Count == 0
        ? "Crear pieza: haz clic en las líneas del contorno, en cualquier orden"
        : $"Crear pieza: {chosen.Count} línea(s) elegidas. Sigue, o pulsa Intro / clic derecho para crear la pieza (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var line = editor.HitLine(screenPx, view());
        if (line is null)
        {
            report("Haz clic sobre una línea del contorno.");
            return;
        }
        if (!chosen.Remove(line.Id)) chosen.Add(line.Id);
    }

    public void Finish()
    {
        chosen.RemoveAll(id => editor.Document.FindLine(id) is null);
        if (chosen.Count == 0)
        {
            report("Primero elige las líneas del contorno.");
            return;
        }
        var command = new CreatePieceCommand(chosen.ToArray());
        if (editor.TryExecute(command) is { } error)
        {
            report(error);
            return;
        }
        chosen.Clear();
        editor.SelectPiece(command.CreatedId);
    }

    public void Cancel() => chosen.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var id in chosen)
            if (editor.Document.FindLine(id) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
    }
}
