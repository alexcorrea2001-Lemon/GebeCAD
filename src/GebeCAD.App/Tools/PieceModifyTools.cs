using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Crear trazo: clic en las líneas del contorno (en cualquier orden) y clic derecho; después, si se
/// quiere, en las líneas internas y clic derecho otra vez. «En lomo»: la primera línea es el lomo.
/// </summary>
internal sealed class TraceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Func<double> seamMm) : ITool
{
    private readonly List<int> contour = [];
    private readonly List<int> internals = [];
    private bool choosingInternals;

    public ToolInputs Inputs { get; } = new("Crear trazo") { OptionTexts = ["En lomo (la primera línea que elijas es el lomo)"] };

    public bool HasPopup => false;
    public bool UsesFinish => true;

    private bool Fold => Inputs.Option;

    public string Hint => (choosingInternals, contour.Count) switch
    {
        (true, _) => $"Crear trazo: contorno cerrado. Elige las líneas internas si las hay ({internals.Count}) y pulsa Intro otra vez para crear la pieza",
        (false, 0) => Fold
            ? "Crear trazo: haz clic primero en la recta del lomo y después en las demás líneas del contorno"
            : "Crear trazo: haz clic en las líneas del contorno, en cualquier orden",
        _ => Loose().Count switch
        {
            0 => $"Crear trazo: contorno cerrado ({contour.Count} líneas). Intro para seguir con las líneas internas",
            var n => $"Crear trazo: {contour.Count} líneas; faltan por unir {n} extremos (en rojo). Elige las líneas que los cierran",
        },
    };

    private static readonly Pen LoosePen = MakeLoosePen();

    private static Pen MakeLoosePen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xD6, 0x45, 0x45)), 2.5);
        pen.Freeze();
        return pen;
    }

    /// <summary>Extremos del contorno elegido que aún no se unen con otra línea.</summary>
    private IReadOnlyList<int> Loose()
    {
        var doc = editor.Document;
        var ids = contour.Where(id => doc.FindLine(id) is not null).ToArray();
        return GebeCAD.Core.Commands.CreatePieceCommand.LooseEnds(doc, ids);
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        var list = choosingInternals ? internals : contour;
        if (list.Remove(line.Id)) return;
        if ((choosingInternals ? contour : internals).Contains(line.Id))
        {
            report("Esa línea ya está elegida como " + (choosingInternals ? "contorno." : "interna."));
            return;
        }
        if (!choosingInternals && Fold && contour.Count == 0 && line.PointIds.Count != 2)
        {
            report("El lomo tiene que ser una recta.");
            return;
        }
        list.Add(line.Id);
    }

    public void Finish()
    {
        if (!choosingInternals)
        {
            if (contour.Count == 0)
            {
                report("Elige primero las líneas del contorno.");
                return;
            }
            if (GebeCAD.Core.Commands.CreatePieceCommand.ContourProblem(editor.Document, contour) is { } problem)
            {
                report(problem);
                return;
            }
            choosingInternals = true;
            return;
        }
        var (c, i) = (contour.ToArray(), internals.ToArray());
        int? fold = Fold ? c[0] : null;
        if (EditRun.Run(editor, () => PieceEdits.CreateTrace(editor.Document, c, i, fold, seamMm()), report, _ => { }))
        {
            Cancel();
            if (editor.Document.Pieces.Count > 0) editor.SelectPiece(editor.Document.Pieces[^1].Id);
        }
    }

    public void Cancel()
    {
        contour.Clear();
        internals.Clear();
        choosingInternals = false;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        contour.RemoveAll(id => doc.FindLine(id) is null);
        internals.RemoveAll(id => doc.FindLine(id) is null);
        for (var k = 0; k < contour.Count; k++)
        {
            var poly = doc.LinePolyline(doc.FindLine(contour[k])!);
            Preview.Polyline(dc, v, poly, Preview.Highlight);
            Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, Fold && k == 0 ? "Lomo" : (k + 1).ToString());
        }
        foreach (var id in internals) Preview.Polyline(dc, v, doc.LinePolyline(doc.FindLine(id)!), Preview.Pen);
        // Los extremos que faltan por unir, en rojo: así se ve antes del clic derecho si el contorno cierra.
        if (!choosingInternals)
            foreach (var id in Loose())
                if (doc.FindPoint(id) is { } p) dc.DrawEllipse(null, LoosePen, Preview.P(v.WorldToScreen(p.Position)), 7, 7);
    }
}

/// <summary>Desdoblar: clic en un tramo recto del contorno de una pieza.</summary>
internal sealed class UnfoldTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (PieceEntity Piece, LineEntity Line)? hover;

    public string Hint => "Desdoblar: haz clic en el tramo recto del contorno sobre el que se refleja la pieza";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en un tramo del contorno de una pieza.");
            return;
        }
        if (EditRun.Run(editor, () => PieceEdits.Unfold(editor.Document, hit.Piece.Id, hit.Line.Id), report, _ => { }))
            editor.SelectPiece(hit.Piece.Id);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hover = editor.HitPieceEdge(screenPx, worldMm, view());

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hover is { } h && editor.Document.FindLine(h.Line.Id) is { } line)
            Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
    }
}

/// <summary>Pieza espejo: clic en la pieza y clic en la recta que hace de eje.</summary>
internal sealed class MirrorPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private int? pieceId;
    private Vec2 hoverScreen;

    private PieceEntity? Piece => pieceId is int id ? editor.Document.FindPiece(id) : null;

    public string Hint => Piece is null ? "Pieza espejo: haz clic en la pieza" : "Pieza espejo: haz clic en la recta que hace de eje (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Piece is not { } piece)
        {
            if (editor.Document.PieceAt(worldMm) is not { } hit)
            {
                report("Haz clic dentro de una pieza.");
                return;
            }
            pieceId = hit.Id;
            editor.SelectPiece(hit.Id);
            return;
        }
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (EditRun.Run(editor, () => PieceEdits.Mirror(editor.Document, piece.Id, line.Id), report, _ => { }))
        {
            pieceId = null;
            editor.SelectPiece(editor.Document.Pieces[^1].Id);
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverScreen = screenPx;

    public void Cancel()
    {
        pieceId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Piece is not { } piece) return;
        Preview.Polyline(dc, v, editor.Document.PieceCutLine(piece), Preview.Highlight);
        if (editor.HitLine(hoverScreen, view()) is not { } line) return;
        Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        var (id, lineId) = (piece.Id, line.Id);
        previews.Draw(dc, v, editor.Document, $"{id}|{lineId}", d => PieceEdits.Mirror(d, id, lineId));
    }
}
