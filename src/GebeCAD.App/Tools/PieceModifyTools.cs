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

    public ToolInputs Inputs { get; } = new("Crear trazo") { OptionTexts = ["En lomo: simétrica (la primera línea que elijas es el lomo)"] };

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
        if (EditRun.Run(editor, () => PieceEdits.CreateTrace(editor.Document, c, i, fold, seamMm(), mirrored: true), report, _ => { }))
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
            (What, () => ["Simétrica: la otra mitad se hace sola", "Entera: cada lado por su cuenta", "Quitar la simetría: queda la mitad"]),
            (Notches, () => ["Ninguno", "En las dos puntas", "En la punta más cerca del clic"]),
        ],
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
