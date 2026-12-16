using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Mover pieza: clic dentro de la pieza (se agarra por ahí) y clic donde va, o arrastrarla; Δx/Δy + Intro.</summary>
internal sealed class MovePieceTool(Editor editor, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private int? pieceId;
    private Vec2 grab;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Mover pieza", ("Δx (cm)", ""), ("Δy (cm)", "")) { ButtonText = "Aplicar" };

    public bool DragAsTwoClicks => Piece is null;

    private PieceEntity? Piece => pieceId is int id ? editor.Document.FindPiece(id) : null;

    public string Hint => Piece is null
        ? "Mover pieza: haz clic dentro de la pieza (o arrástrala)"
        : "Mover pieza: haz clic donde va (Mayús: horizontal o vertical), o escribe Δx y Δy y pulsa Intro · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Piece is not { } piece)
        {
            if (editor.Document.PieceAt(worldMm) is not { } hit)
            {
                report("Haz clic dentro de una pieza.");
                return;
            }
            (pieceId, grab, cursor) = (hit.Id, worldMm, worldMm);
            editor.SelectPiece(hit.Id);
            return;
        }
        Apply(piece.Id, Target(worldMm) - grab);
    }

    private Vec2 Target(Vec2 at) => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Editor.ConstrainAngle(grab, at) : at;

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Submit()
    {
        var piece = Piece ?? editor.SelectedPiece;
        if (piece is null)
        {
            report("Primero haz clic dentro de la pieza.");
            return;
        }
        if (Inputs.IsEmpty(0) && Inputs.IsEmpty(1))
        {
            report("Escribe Δx y Δy, o haz clic en el lienzo donde va la pieza.");
            return;
        }
        try
        {
            Apply(piece.Id, new Vec2(Inputs.IsEmpty(0) ? 0 : EditRun.Mm(Inputs, 0), Inputs.IsEmpty(1) ? 0 : EditRun.Mm(Inputs, 1)));
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is { } hit) pieceId = hit.Id;
        Submit();
    }

    private void Apply(int id, Vec2 delta)
    {
        if (EditRun.Run(editor, () => PieceMoves.Move(editor.Document, id, delta), report, _ => { })) pieceId = null;
    }

    public void Cancel()
    {
        pieceId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Piece is not { } piece) return;
        var (id, delta) = (piece.Id, Target(cursor) - grab);
        if (delta.Length <= LineEdits.SameSpotMm) return;
        previews.Draw(dc, v, editor.Document, $"{id}|{delta.X:0.#}|{delta.Y:0.#}", d => PieceMoves.Move(d, id, delta));
        Preview.LabelAt(dc, v, cursor, $"Δx {Units.Format(delta.X)}  Δy {Units.Format(delta.Y)} {Units.Symbol}");
    }
}

/// <summary>Girar pieza: clic dentro de la pieza y gira con el ratón alrededor de su centro (Mayús: de 15 en 15°); o ángulo + Intro.</summary>
internal sealed class RotatePieceTool(Editor editor, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private int? pieceId;
    private Vec2 pivot;
    private double reference;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Girar pieza", ("Ángulo (°, vacío = con el ratón)", "")) { ButtonText = "Aplicar" };

    public bool DragAsTwoClicks => Piece is null;

    private PieceEntity? Piece => pieceId is int id ? editor.Document.FindPiece(id) : null;

    public string Hint => Piece is null
        ? "Girar pieza: haz clic dentro de la pieza"
        : "Girar pieza: mueve el ratón para girarla y haz clic (Mayús: de 15 en 15°), o escribe el ángulo y pulsa Intro · Esc cancela";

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
            pivot = PieceMoves.Center(editor.Document, hit.Id);
            reference = Math.Atan2(worldMm.Y - pivot.Y, worldMm.X - pivot.X);
            cursor = worldMm;
            editor.SelectPiece(hit.Id);
            return;
        }
        var angle = Angle(worldMm);
        if (EditRun.Run(editor, () => PieceMoves.Rotate(editor.Document, piece.Id, angle, pivot), report, _ => { })) pieceId = null;
    }

    /// <summary>Ángulo del hilo respecto a la horizontal (grados, antihorario).</summary>
    internal static double GrainAngle(PieceEntity piece)
    {
        var g = piece.GrainEnd - piece.GrainStart;
        return Math.Atan2(g.Y, g.X) * 180 / Math.PI;
    }

    /// <summary>Ángulo entre -180° y 180°.</summary>
    internal static double Normalize(double degrees) => Math.IEEERemainder(degrees, 360);

    /// <summary>Ángulo (grados) que marca el ratón respecto al primer clic.</summary>
    private double Angle(Vec2 at)
    {
        var a = (Math.Atan2(at.Y - pivot.Y, at.X - pivot.X) - reference) * 180 / Math.PI;
        a = Math.IEEERemainder(a, 360);
        return Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Math.Round(a / 15) * 15 : a;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Submit()
    {
        var piece = Piece ?? editor.SelectedPiece;
        if (piece is null)
        {
            report("Primero haz clic dentro de la pieza.");
            return;
        }
        if (Inputs.IsEmpty(0))
        {
            report("Escribe el ángulo, o gira la pieza con el ratón y haz clic.");
            return;
        }
        var center = PieceMoves.Center(editor.Document, piece.Id);
        if (EditRun.Run(editor, () => PieceMoves.Rotate(editor.Document, piece.Id, EditRun.Number(Inputs, 0), center), report, _ => { }))
            pieceId = null;
    }

    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is { } hit) pieceId = hit.Id;
        Submit();
    }

    public void Cancel()
    {
        pieceId = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Piece is not { } piece)
        {
            // Antes de girar: cómo está ahora (hilo respecto a la horizontal).
            if (editor.Document.PieceAt(cursor) is { } under)
                Preview.LabelAt(dc, v, cursor, $"Hilo a {Normalize(GrainAngle(under)):0.#}° de la horizontal");
            return;
        }
        Preview.Marker(dc, v, pivot);
        var (id, angle, center) = (piece.Id, Angle(cursor), pivot);
        if (Math.Abs(angle) < 0.05) return;
        previews.Draw(dc, v, editor.Document, $"{id}|{angle:0.##}", d => PieceMoves.Rotate(d, id, angle, center));
        var grain = GrainAngle(piece) + angle;
        Preview.LabelAt(dc, v, cursor, $"Giro {angle:0.#}° · hilo a {Normalize(grain):0.#}° de la horizontal");
    }
}

/// <summary>Invertir pieza: casillas izquierda ↔ derecha / arriba ↔ abajo y clic en la pieza.</summary>
internal sealed class FlipPieceTool(Editor editor, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private int? hoverId;

    public ToolInputs Inputs { get; } = Make();

    private static ToolInputs Make()
    {
        var inputs = new ToolInputs("Invertir pieza") { OptionTexts = ["Izquierda ↔ derecha", "Arriba ↔ abajo"] };
        inputs.Options[0] = true;
        return inputs;
    }

    public bool HasPopup => false;

    public string Hint => "Invertir pieza: elige a la derecha cómo darle la vuelta y haz clic dentro de la pieza";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (EditRun.Run(editor, () => PieceMoves.Flip(editor.Document, piece.Id, Inputs.Options[0], Inputs.Options[1]), report, _ => { }))
            editor.SelectPiece(piece.Id);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverId = editor.Document.PieceAt(worldMm)?.Id;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hoverId is not int id || editor.Document.FindPiece(id) is null || (!Inputs.Options[0] && !Inputs.Options[1])) return;
        var (h, vert) = (Inputs.Options[0], Inputs.Options[1]);
        previews.Draw(dc, v, editor.Document, $"{id}|{h}|{vert}", d => PieceMoves.Flip(d, id, h, vert));
    }
}

/// <summary>Realinear hilo: clic dentro de la pieza; gira lo mínimo para dejar el hilo vertical (u horizontal).</summary>
internal sealed class AlignGrainTool(Editor editor, Action<string> report) : ITool
{
    public ToolInputs Inputs { get; } = new("Realinear hilo") { OptionTexts = ["Hilo horizontal (si no, vertical)"] };

    public bool HasPopup => false;

    public string Hint => "Realinear hilo: haz clic dentro de la pieza para dejar su hilo recto";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (EditRun.Run(editor, () => PieceMoves.AlignGrain(editor.Document, piece.Id, Inputs.Option), report, _ => { }))
            editor.SelectPiece(piece.Id);
    }
}

/// <summary>
/// Colocar y girar: punto y línea de la pieza que se mueve, después punto y línea de destino. La pieza
/// se lleva hasta que los puntos coinciden y las líneas quedan en la misma dirección.
/// </summary>
internal sealed class PlacePieceTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private int? pieceId;
    private int? fromPoint;
    private int? fromLine;
    private int? toPoint;
    private Vec2 hoverScreen;

    public string Hint => (fromPoint, fromLine, toPoint) switch
    {
        (null, _, _) => "Colocar y girar, paso 1 de 4: haz clic en un punto de la pieza que quieres mover",
        (_, null, _) => "Colocar y girar, paso 2 de 4: haz clic en una línea de esa pieza que salga de ese punto",
        (_, _, null) => "Colocar y girar, paso 3 de 4: haz clic en el punto de destino",
        _ => "Colocar y girar, paso 4 de 4: haz clic en la línea de destino que sale de ese punto (Esc cancela)",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        if (fromPoint is null)
        {
            var p = editor.HitPoint(screenPx, view());
            var piece = p is null ? null : doc.Pieces.LastOrDefault(pc => PieceLines(pc).Any(id => doc.FindLine(id)!.Uses(p.Id)));
            if (p is null || piece is null)
            {
                report("Haz clic en un punto del contorno (o de una línea interna) de una pieza.");
                return;
            }
            (fromPoint, pieceId) = (p.Id, piece.Id);
            editor.SelectPiece(piece.Id);
            return;
        }
        if (fromLine is null)
        {
            var line = editor.HitLine(screenPx, view());
            if (line is null || !PieceLines(doc.FindPiece(pieceId!.Value)!).Contains(line.Id) || !line.Uses(fromPoint.Value))
            {
                report("Haz clic en una línea de la pieza que salga del punto elegido.");
                return;
            }
            fromLine = line.Id;
            return;
        }
        if (toPoint is null)
        {
            if (editor.HitPoint(screenPx, view()) is not { } p)
            {
                report("Haz clic en el punto de destino.");
                return;
            }
            toPoint = p.Id;
            return;
        }
        if (editor.HitLine(screenPx, view()) is not { } target || !target.Uses(toPoint.Value))
        {
            report("Haz clic en una línea que salga del punto de destino.");
            return;
        }
        var (pc, fp, fl, tp) = (pieceId!.Value, fromPoint.Value, fromLine.Value, toPoint.Value);
        if (EditRun.Run(editor, () => PieceMoves.PlaceOnto(editor.Document, pc, fp, fl, tp, target.Id), report, _ => { })) Cancel();
    }

    private static IEnumerable<int> PieceLines(PieceEntity piece) =>
        piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId));

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverScreen = screenPx;

    public void Cancel()
    {
        pieceId = fromPoint = fromLine = toPoint = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        if (pieceId is int id && doc.FindPiece(id) is { } piece) Preview.Polyline(dc, v, [.. doc.PieceCutLine(piece), doc.PieceCutLine(piece)[0]], Preview.Highlight);
        foreach (var p in new[] { fromPoint, toPoint })
            if (p is int pid && doc.FindPoint(pid) is { } pt) Preview.Marker(dc, v, pt.Position);
        if (fromLine is int fl && doc.FindLine(fl) is { } l) Preview.Polyline(dc, v, doc.LinePolyline(l), Preview.Highlight);
        if (pieceId is not int pc || fromPoint is not int fp || fromLine is not int fln || toPoint is not int tp) return;
        if (editor.HitLine(hoverScreen, view()) is not { } target || !target.Uses(tp)) return;
        previews.Draw(dc, v, doc, $"{target.Id}", d => PieceMoves.PlaceOnto(d, pc, fp, fln, tp, target.Id));
    }
}
