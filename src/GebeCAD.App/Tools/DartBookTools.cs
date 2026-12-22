using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Salida de pinza (libro p. 75): clic en una pata de la pinza. Primero se igualan las patas al lado corto (p. 74) y
/// luego se dibuja el pico 4' cargando la pinza hacia su lado de planchado.
/// </summary>
internal sealed class DartCapTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private Vec2 hoverScreen;

    public ToolInputs Inputs { get; } = MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var inputs = new ToolInputs("Salida de pinza") { OptionTexts = ["Igualar antes las patas al lado más corto (paso 1)"] };
        inputs.Options[0] = true;
        return inputs;
    }

    public bool HasPopup => false;

    public string Hint => "Salida de pinza: haz clic en una pata de la pinza (se carga hacia su lado de planchado; cámbialo en «Ajustar pinza»)";

    private ICommand Make(PatternDocument doc, (int PieceId, int Index) d) => Inputs.Options[0]
        ? new SequenceCommand("Salida de pinza",
            x => Darts.Equalize(x, d.PieceId, d.Index, DartEqualize.Shorter),
            x => Darts.Cap(x, d.PieceId, d.Index))
        : Darts.Cap(doc, d.PieceId, d.Index);

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (DartPick.Hit(editor, screenPx, view()) is not { } d)
        {
            report("Haz clic en una pata de una pinza.");
            return;
        }
        if (EditRun.Run(editor, () => Make(editor.Document, d), report, _ => { })) editor.SelectPiece(d.PieceId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverScreen = screenPx;

    public void Cancel() => previews.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (DartPick.Hit(editor, hoverScreen, v) is not { } d) return;
        DartPick.HighlightLegs(dc, v, editor.Document, editor.Document.FindPiece(d.PieceId)!.Darts[d.Index]);
        previews.Draw(dc, v, editor.Document, $"{d}|{Inputs.Options[0]}", x => Make(x, d));
    }
}

/// <summary>
/// Anular pinza (libro p. 91): clic en la pinza y clic en la esquina costado-cintura. El ancho de la pinza se quita
/// en esa esquina y su largo baja por el costado.
/// </summary>
internal sealed class RemoveDartTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int Index)? picked;
    private Vec2 hoverScreen;

    public string Hint => picked is null
        ? "Anular pinza: haz clic en una pata de la pinza"
        : "Anular pinza: haz clic en la esquina costado-cintura (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (picked is not { } p)
        {
            if (DartPick.Hit(editor, screenPx, view()) is not { } hit)
            {
                report("Haz clic en una pata de una pinza.");
                return;
            }
            picked = hit;
            editor.SelectPiece(hit.PieceId);
            return;
        }
        if (editor.HitPoint(screenPx, view()) is not { } corner)
        {
            report("Haz clic en el punto de la esquina costado-cintura.");
            return;
        }
        if (EditRun.Run(editor, () => Darts.Remove(editor.Document, p.PieceId, p.Index, corner.Id), report, _ => { })) picked = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverScreen = screenPx;

    public void Cancel() => picked = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        if (picked is { } p && doc.FindPiece(p.PieceId) is { } piece && p.Index < piece.Darts.Count)
        {
            DartPick.HighlightLegs(dc, v, doc, piece.Darts[p.Index]);
            if (editor.HitPoint(hoverScreen, v) is { } corner) Preview.Marker(dc, v, corner.Position);
        }
        else if (DartPick.Hit(editor, hoverScreen, v) is { } d) DartPick.HighlightLegs(dc, v, doc, doc.FindPiece(d.PieceId)!.Darts[d.Index]);
    }
}

/// <summary>
/// Pinza de doble punta (libro p. 171–175): clic en el centro (en la cintura) dentro de la pieza. El largo hacia arriba
/// y hacia abajo se escriben o, vacíos, los dan los clics siguientes.
/// </summary>
internal sealed class DiamondDartTool(Editor editor, Action<string> report) : ITool
{
    private readonly List<Vec2> clicks = [];
    private int? pieceId;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var inputs = new ToolInputs("Pinza de doble punta",
            ("Vaciado (cm, se reparte a cada lado)", "3"),
            ("Largo hacia arriba (cm, vacío = con el ratón)", ""),
            ("Largo hacia abajo (cm, vacío = con el ratón)", ""))
        {
            Map = [(DataField.Dist, "vaciado"), null, null],
            OptionTexts = ["Marcas (taladro en cada vértice)"],
        };
        inputs.Options[0] = true;
        return inputs;
    }

    public string Hint => clicks.Count == 0
        ? "Pinza de doble punta: haz clic en el centro de la pinza (en la cintura), dentro de la pieza"
        : NeedUp && clicks.Count == 1
            ? "Pinza de doble punta: haz clic en el vértice de arriba (Esc cancela)"
            : "Pinza de doble punta: haz clic en el vértice de abajo (Esc cancela)";

    private bool NeedUp => Inputs.IsEmpty(1);

    private bool NeedDown => Inputs.IsEmpty(2);

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (clicks.Count == 0)
        {
            if (editor.Document.PieceAt(worldMm) is not { } piece)
            {
                report("Haz clic dentro de una pieza.");
                return;
            }
            pieceId = piece.Id;
        }
        clicks.Add(worldMm);
        if (clicks.Count < 1 + (NeedUp ? 1 : 0) + (NeedDown ? 1 : 0)) return;
        var center = clicks[0];
        var up = NeedUp ? center.DistanceTo(clicks[1]) : EditRun.Mm(Inputs, 1);
        var down = NeedDown ? center.DistanceTo(clicks[^1]) : EditRun.Mm(Inputs, 2);
        var id = pieceId!.Value;
        if (EditRun.Run(editor, () => Darts.Diamond(editor.Document, id, center, EditRun.Mm(Inputs, 0), up, down, Inputs.Options[0]), report, _ => { }))
            editor.SelectPiece(id);
        clicks.Clear();
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel() => clicks.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (clicks.Count == 0) return;
        Preview.Marker(dc, v, clicks[0]);
        Preview.Polyline(dc, v, [clicks[0], cursor], Preview.Pen);
        Preview.LabelAt(dc, v, cursor, $"Largo {Units.Format(clicks[0].DistanceTo(cursor))} {Units.Symbol}");
    }
}

/// <summary>
/// Pinzas de refrenado (libro p. 217–219): clic en el borde (escote); se reparten varias pinzas pequeñas iguales. Sin
/// largo escrito, un segundo clic hacia dentro lo da.
/// </summary>
internal sealed class DartSeriesTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int LineId, Vec2 At)? first;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Pinzas de refrenado",
        ("Número de pinzas", "3"),
        ("Profundidad de cada una (cm)", "0,5"),
        ("Largo (cm, vacío = con el ratón)", ""))
    {
        OptionTexts = ["Marcas de pinza", "Eje paralelo al hilo (sin marcar: perpendicular al borde)"],
        Map = [null, null, (DataField.Dist, "largo")],
    };

    public string Hint => first is null
        ? "Pinzas de refrenado: haz clic en el borde (por ejemplo el escote); se reparten a partes iguales"
        : "Pinzas de refrenado: haz clic hacia dentro para el largo (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (first is not { } a)
        {
            if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
            {
                report("Haz clic sobre el borde de una pieza.");
                return;
            }
            a = (hit.Piece.Id, hit.Line.Id, Polyline.Closest(editor.Document.LinePolyline(hit.Line), worldMm).Point);
            if (Inputs.IsEmpty(2))
            {
                first = a;
                return;
            }
        }
        else first = null;
        var length = Inputs.IsEmpty(2) ? a.At.DistanceTo(worldMm) : EditRun.Mm(Inputs, 2);
        var axis = Inputs.Options[1] ? DartAxis.Grain : DartAxis.Square;
        if (EditRun.Run(editor, () => Darts.Series(editor.Document, a.PieceId, a.LineId, (int)Math.Round(EditRun.Number(Inputs, 0)),
                EditRun.Mm(Inputs, 1), length, axis, Inputs.Options[0]), report, _ => { }))
            editor.SelectPiece(a.PieceId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel() => first = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is not { } a) return;
        Preview.Marker(dc, v, a.At);
        Preview.Polyline(dc, v, [a.At, cursor], Preview.Pen);
        Preview.LabelAt(dc, v, cursor, $"Largo {Units.Format(a.At.DistanceTo(cursor))} {Units.Symbol}");
    }
}
