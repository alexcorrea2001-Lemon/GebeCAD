using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Lo común de las dos herramientas de piquete: la lista de números de la tabla y el dibujo de prueba.</summary>
internal static class NotchHelp
{
    /// <summary>Piquete bajo el ratón: pieza e índice.</summary>
    public static (PieceEntity Piece, int Index)? Hit(Editor editor, ViewTransform v, Vec2 screenPx)
    {
        (PieceEntity, int, double)? best = null;
        foreach (var piece in editor.Document.PiecesInUse)
            for (var i = 0; i < piece.Notches.Count; i++)
            {
                double d;
                try
                {
                    var (outer, inner) = editor.Document.NotchGeometry(piece, piece.Notches[i]);
                    d = Polyline.Closest([v.WorldToScreen(outer), v.WorldToScreen(inner)], screenPx).Distance;
                }
                catch (ArgumentException)
                {
                    continue;
                }
                if (d <= 6 && (best is null || d < best.Value.Item3)) best = (piece, i, d);
            }
        return best is { } b ? (b.Item1, b.Item2) : null;
    }

    /// <summary>«1 · Recto · 0,50»: número, forma y profundidad de cada fila de la tabla.</summary>
    public static IReadOnlyList<string> Names(Editor editor) => editor.Document.NotchTypes
        .Select((t, i) => $"{i + 1} · {NotchType.NameOf(t.Shape)}{(t.DepthMm < 0 ? " hacia fuera" : "")} · {Units.Format(Math.Abs(t.DepthMm))} {Units.Symbol}").ToArray();

    public static void Ghost(DrawingContext dc, ViewTransform v, Editor editor, PieceEntity piece, Notch notch)
    {
        try
        {
            foreach (var line in editor.Document.NotchLines(piece, notch)) Preview.Polyline(dc, v, line, Preview.Pen);
        }
        catch (ArgumentException)
        {
        }
    }

    /// <summary>Inclinación escrita (vacía = 0).</summary>
    public static bool TryAngle(ToolInputs inputs, int index, Action<string> report, out double angle)
    {
        angle = 0;
        return inputs.IsEmpty(index) || inputs.TryGetNumber(index, report, out angle);
    }
}

/// <summary>
/// Piquete (0.29: con su número de la tabla, su inclinación y su sitio desde Ini o Fin): clic sobre el contorno de una
/// pieza. Clic en uno que ya está le pone el número y el ángulo elegidos; Mayús+clic lo quita.
/// </summary>
internal sealed class NotchTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ILineMeasureTool
{
    private const int Place = 0, Number = 1, Tilt = 2, Double = 3;

    private (int PieceId, LineEntity Line, Vec2 World)? hover;

    public ToolInputs Inputs { get; } = new("Piquete",
        ("Distancia (cm o %, vacío = donde hagas clic)", ""),
        ("Piquete", "0"),
        ("Ángulo (°, vacío = perpendicular al borde)", ""),
        ("Piquete doble: separación entre los dos (cm, vacío = uno solo)", ""))
    {
        Map = [null, null, (DataField.Ang, "inclinación"), null],
        OptionTexts = ["Es un porcentaje (%) de la línea", "En una esquina: en la mitad del ángulo", "También en las otras piezas que se tocan ahí"],
        Choices = [(Number, () => NotchHelp.Names(editor))],
        ShowIf = [(Double, x => !x.Options[1])],
        More = [Tilt, Double],
    };

    private bool Corner => Inputs.Options[1];

    private int Type => Inputs.Choice(Number) + 1;

    public string Hint => Corner
        ? "Piquete en la mitad del ángulo: haz clic en una esquina del contorno de una pieza"
        : "Piquete: haz clic en el contorno de una pieza · clic en uno que ya está le pone este número · Mayús+clic lo quita";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (!NotchHelp.TryAngle(Inputs, Tilt, report, out var angle)) return;
        if (PopupLine is null && Inputs.IsEmpty(Place) && NotchHelp.Hit(editor, view(), screenPx) is { } hit)
        {
            var notch = hit.Piece.Notches[hit.Index];
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Run(new RemoveNotchCommand(hit.Piece.Id, hit.Index), hit.Piece.Id);
            else if (notch.Type == Type && Math.Abs(notch.AngleDeg - angle) < 1e-9) report("Ahí ya está ese piquete. Mayús+clic lo quita.");
            else Run(new ChangeNotchCommand(hit.Piece.Id, hit.Index, Type, angle), hit.Piece.Id);
            return;
        }
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } edge)
        {
            report("Haz clic sobre el contorno de una pieza.");
            return;
        }
        if (Along(edge.Line, screenPx, worldMm, report) is not double along) return;
        try
        {
            var gap = Inputs.IsEmpty(Double) ? 0 : EditRun.Mm(Inputs, Double);
            Run(NotchPlacing.Add(editor.Document, edge.Piece.Id, new Notch(edge.Line.Id, along, Corner, Type, angle), gap, Inputs.Options[2]), edge.Piece.Id);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    private void Run(GebeCAD.Core.Commands.ICommand command, int pieceId)
    {
        if (editor.TryExecute(command) is { } error) report(error);
        else editor.SelectPiece(pieceId);
    }

    /// <summary>Distancia desde el inicio de la línea: la escrita (en Ini o en Fin) o la del clic, con imán a los puntos.</summary>
    private double? Along(LineEntity line, Vec2 screenPx, Vec2 worldMm, Action<string> onError)
    {
        var poly = editor.Document.LinePolyline(line);
        var length = Polyline.Length(poly);
        if (!Inputs.IsEmpty(Place) || PopupLine is not null)
        {
            double mm;
            if (Inputs.Option)
            {
                if (!Inputs.TryGetNumber(Place, onError, out var percent)) return null;
                mm = length * percent / 100;
            }
            else if (!Inputs.TryGetMm(Place, onError, out mm)) return null;
            if (mm < -1e-6 || mm > length + 1e-6)
            {
                onError($"La línea mide {Units.Format(length)} {Units.Symbol}: esa distancia se sale.");
                return null;
            }
            return FromStart(line, worldMm) ? mm : length - mm;
        }
        var target = editor.HitPoint(screenPx, view()) is { } p && line.Uses(p.Id) ? p.Position : worldMm;
        var along = Polyline.Closest(poly, target).Along;
        if (!Corner) return along;
        // En la mitad del ángulo: el clic cerca de una esquina vale como la esquina.
        var reach = 12 / view().PixelsPerMm;
        return along <= reach ? 0 : along >= length - reach ? length : along;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) =>
        hover = editor.HitPieceEdge(screenPx, worldMm, view()) is { } e ? (e.Piece.Id, e.Line, worldMm) : null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        if (PopupLine is { } pinned && doc.FindLine(pinned.Id) is { } line)
        {
            Preview.DirectionArrow(dc, v, doc.LinePolyline(line), FromStartOverride ?? true, null);
            if (doc.PiecesInUse.FirstOrDefault(p => p.UsesLine(line.Id)) is { } owner) Ghost(dc, v, owner, line, Vec2.Zero);
            return;
        }
        if (hover is { } h && doc.FindPiece(h.PieceId) is { } piece && doc.FindLine(h.Line.Id) is { } under) Ghost(dc, v, piece, under, h.World);
    }

    private void Ghost(DrawingContext dc, ViewTransform v, PieceEntity piece, LineEntity line, Vec2 world)
    {
        if (!piece.UsesLine(line.Id) || Along(line, v.WorldToScreen(world), world, _ => { }) is not double along) return;
        NotchHelp.TryAngle(Inputs, Tilt, _ => { }, out var angle);
        Preview.Marker(dc, v, Polyline.AtDistance(editor.Document.LinePolyline(line), along).Point);
        var half = !Corner && !Inputs.IsEmpty(Double) && Inputs.TryGetMm(Double, _ => { }, out var gap) ? Math.Max(gap, 0) / 2 : 0;
        foreach (var at in half > 0 ? new[] { along - half, along + half } : [along]) NotchHelp.Ghost(dc, v, editor, piece, new Notch(line.Id, at, Corner, Type, angle));
    }

    public double? Live(DataField field) => LineLive.Of(editor.Document, PopupLine ?? hover?.Line, MeasuresFromStart, Inputs, PopupLine is null ? hover?.World : null, field);

    public bool MeasuresFromStart => FromStartOverride ?? (hover is not { } h || editor.Document.FindLine(h.Line.Id) is null || NearestIsStart(h.Line, h.World));

    public bool? FromStartOverride { get; set; }

    public LineEntity? PopupLine { get; set; }

    public LineEntity? LineAt(Vec2 screenPx) => editor.HitPieceEdge(screenPx, view().ScreenToWorld(screenPx), view())?.Line;

    public bool NearestIsStart(LineEntity line, Vec2 worldMm)
    {
        var poly = editor.Document.LinePolyline(line);
        return Polyline.Closest(poly, worldMm).Along <= Polyline.Length(poly) / 2;
    }

    private bool FromStart(LineEntity line, Vec2 worldMm) => FromStartOverride ?? NearestIsStart(line, worldMm);

    public void Cancel()
    {
        if (Inputs.IsEmpty(Place)) FromStartOverride = null;
        PopupLine = null;
    }
}

/// <summary>Piquete en cruce: clic en el contorno y clic en la línea que lo cruza (o lo cruzaría si se alargara).</summary>
internal sealed class NotchCrossTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int LineId)? edge;
    private int? hoverLine;

    public ToolInputs Inputs { get; } = new("Piquete en cruce", ("Piquete", "0"), ("Ángulo (°, vacío = perpendicular al borde)", ""))
    {
        Map = [null, (DataField.Ang, "inclinación")],
        Choices = [(0, () => NotchHelp.Names(editor))],
    };

    public bool HasPopup => false;

    public string Hint => edge is null
        ? "Piquete en cruce: haz clic en la línea del contorno que lleva el piquete"
        : "Piquete en cruce: haz clic en la línea que la cruza, o que la cruzaría si se alargara · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (edge is not { } e || editor.Document.FindPiece(e.PieceId) is null)
        {
            if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
            {
                report("Haz clic sobre el contorno de una pieza.");
                return;
            }
            edge = (hit.Piece.Id, hit.Line.Id);
            editor.SelectPiece(hit.Piece.Id);
            return;
        }
        if (editor.HitLine(screenPx, view()) is not { } cross)
        {
            report("Haz clic en la línea que cruza el contorno.");
            return;
        }
        if (!NotchHelp.TryAngle(Inputs, 1, report, out var angle)) return;
        if (editor.TryExecute(new AddCrossNotchCommand(e.PieceId, e.LineId, cross.Id, Inputs.Choice(0) + 1, angle)) is { } error)
        {
            report(error);
            return;
        }
        edge = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverLine = editor.HitLine(screenPx, view())?.Id;

    public void Cancel() => edge = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        if (edge is not { } e || doc.FindPiece(e.PieceId) is not { } piece || doc.FindLine(e.LineId) is not { } line) return;
        Preview.Polyline(dc, v, doc.LinePolyline(line), Preview.Highlight);
        if (hoverLine is not int cross || cross == e.LineId || doc.CrossAlong(e.LineId, cross) is not double along) return;
        var at = Polyline.AtDistance(doc.LinePolyline(line), along).Point;
        Preview.Polyline(dc, v, [Polyline.Closest(doc.LinePolyline(doc.FindLine(cross)!), at).Point, at], Preview.Pen);
        Preview.Marker(dc, v, at);
        NotchHelp.TryAngle(Inputs, 1, _ => { }, out var angle);
        NotchHelp.Ghost(dc, v, editor, piece, new Notch(e.LineId, along, false, Inputs.Choice(0) + 1, angle));
    }
}
