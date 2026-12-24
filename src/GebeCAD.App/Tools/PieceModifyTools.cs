using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Pieza simétrica (0.49; antes «Desdoblar», y en AccuMark «Mirror», «Fold Mirror» y «Open Mirror»): clic en la recta del lomo y la otra mitad se hace
/// sola. También la saca entera, con cada lado por su cuenta, o la deja en media.
/// </summary>
internal sealed class MirroredPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : PieceStepTool(editor, view, report, note, () => 0)
{
    private const int What = 0, Notches = 1;
    private const int Make = 0, Open = 1, Drop = 2;

    public override ToolInputs Inputs { get; } = new("Pieza simétrica", ("Qué hacer", "0"), ("Piquetes en el lomo", "0"))
    {
        Choices =
        [
            (What, () => ["La otra mitad se hace sola", "Entera, cada lado aparte", "Quedarse solo con la mitad"]),
            (Notches, () => ["Ninguno", "En las dos puntas", "En la punta más cerca del clic"]),
        ],
        ShowIf = [(Notches, x => x.Choice(What) == Make)],
    };

    private int Mode => Inputs.Choice(What);

    public override bool HasPopup => false;

    public override string Hint => Mode switch
    {
        Open => "Pieza simétrica: haz clic en la pieza que quieres entera (o en el lomo de media pieza)",
        Drop => "Pieza simétrica: haz clic en la pieza que se queda en la mitad",
        _ => "Pieza simétrica: haz clic en la recta del borde que va al lomo",
    };

    /// <summary>La pieza simétrica que hay bajo el ratón, en cualquiera de sus dos mitades.</summary>
    private PieceEntity? MirroredUnder(Vec2 screenPx, Vec2 worldMm) =>
        new[] { Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece, Doc.PieceAt(worldMm), Doc.OtherHalfAt(worldMm) }.FirstOrDefault(p => p is not null && Doc.IsMirrored(p));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        var mirrored = MirroredUnder(screenPx, worldMm);
        if (Mode != Make && mirrored is { } there)
        {
            PieceId = there.Id;
            if (Do(() => Mode == Open ? PieceEdits.OpenMirrored(Doc, there.Id) : PieceEdits.DropMirrored(Doc, there.Id)))
                Tell(Mode == Open ? $"{there.Name}: entera. Lo que cambies en un lado ya no cambia el otro." : $"{there.Name}: ya no es simétrica. Se queda en la mitad.");
            else Cancel();
            return;
        }
        if (Mode == Drop)
        {
            Say("Haz clic en una pieza simétrica.");
            return;
        }
        if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } hit)
        {
            Say(mirrored is null ? "Haz clic en un tramo recto del borde de una pieza." : $"«{mirrored.Name}» ya es simétrica.");
            return;
        }
        PieceId = hit.Piece.Id;
        if (Mode == Open)
        {
            if (!Do(() => PieceEdits.Unfold(Doc, hit.Piece.Id, hit.Line.Id))) Cancel();
            return;
        }
        if (Do(() => PieceEdits.MakeMirrored(Doc, hit.Piece.Id, hit.Line.Id, NotchesAt(hit.Line, worldMm)))) Tell($"{hit.Piece.Name}: simétrica. Trabaja en esta mitad; la otra se hace sola y sale entera al imprimir y al marcar.");
        else Cancel();
    }

    private MirrorNotches NotchesAt(LineEntity line, Vec2 at) => Inputs.Choice(Notches) switch
    {
        1 => MirrorNotches.Both,
        2 => at.DistanceTo(Doc.FindPoint(line.StartPointId)!.Position) <= at.DistanceTo(Doc.FindPoint(line.EndPointId)!.Position) ? MirrorNotches.Start : MirrorNotches.End,
        _ => MirrorNotches.None,
    };

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Mode != Make && MirroredUnder(MouseScreen, Mouse) is { } there)
        {
            var sew = Doc.PieceSewLine(there);
            Preview.Polyline(dc, v, [.. sew, sew[0]], Preview.Highlight);
            return;
        }
        if (Mode == Drop || Editor.HitPieceEdge(MouseScreen, Mouse, v) is not { } hit) return;
        Glow(dc, v, hit.Line.Id);
        if (Doc.IsMirrored(hit.Piece)) return;
        // Cómo queda la otra mitad.
        var made = hit.Piece.WithStyle(hit.Piece.Style with { MirrorLineId = hit.Line.Id });
        if (Doc.MirrorProblem(made) is null && Doc.MirrorMap(made) is { } map && Doc.PieceSewLine(hit.Piece) is { Count: > 0 } half)
            Preview.Polyline(dc, v, [.. half.Select(map.Apply), map.Apply(half[0])], Preview.Pen);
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
