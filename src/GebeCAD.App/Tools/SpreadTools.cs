using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>Lo común de Repartir en línea y Fila de taladros: cuántos, cada cuánto y qué extremos cuentan.</summary>
internal static class SpreadHelp
{
    public static readonly string[] Ends = ["Ninguno", "Los dos", "Solo el primero", "Solo el último"];

    /// <summary>Cuántos o cada cuánto. Si hay distancia escrita, manda la distancia.</summary>
    public static bool TryAmount(ToolInputs inputs, int distance, int count, Action<string> report, out int? n, out double? step)
    {
        (n, step) = (null, null);
        if (!inputs.TryGetOptionalMm(distance, report, out step)) return false;
        if (step is not null || inputs.IsEmpty(count)) return true;
        if (!inputs.TryGetNumber(count, report, out var value)) return false;
        if (Math.Abs(value - Math.Round(value)) > 1e-9 || value is < 1 or > Spread.MaxCount)
        {
            report($"Escribe cuántos con un número entero entre 1 y {Spread.MaxCount}.");
            return false;
        }
        n = (int)Math.Round(value);
        return true;
    }
}

/// <summary>
/// Repartir en línea (0.29): varios piquetes, X, taladros o puntos en un tramo de una línea. Clic en la línea; las dos
/// chinchetas marcan el tramo (clic en la línea acerca la más próxima, o Ini y Fin); Aplicar o Intro los pone.
/// </summary>
internal sealed class SpreadTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int FromIni = 0, FromFin = 1, Step = 2, Count = 3, Kind = 4, Ends = 5, Number = 6, Diameter = 7;

    private int? lineId;
    private int? pieceId;

    /// <summary>Chinchetas: distancia de la primera al inicio de la línea y de la segunda al final.</summary>
    private double first, last;

    public ToolInputs Inputs { get; } = new("Repartir en línea",
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""),
        ("Distancia entre ellos (cm)", ""),
        ("Cuántos (si no escribes la distancia)", "3"),
        ("Qué se pone", "0"),
        ("En los extremos del tramo", "0"),
        ("Número de piquete", "0"),
        ("Diámetro del taladro (cm)", "0,3"))
    {
        Map = [(DataField.Ini, "dónde empieza el tramo"), (DataField.Fin, "dónde acaba"), (DataField.Dist, "distancia entre ellos"), null, null, null, null, null],
        Choices = [(Kind, () => ["Piquetes", "Marcas X", "Taladros", "Puntos"]), (Ends, () => SpreadHelp.Ends), (Number, () => NotchHelp.Names(editor))],
        ShowIf = [(Number, x => x.Choice(Kind) == 0), (Diameter, x => x.Choice(Kind) == 2)],
        ButtonText = "Aplicar",
    };

    public bool HasPopup => false;
    public bool UsesFinish => true;

    public string Hint => Line is null
        ? "Repartir en línea: haz clic en la línea"
        : "Repartir en línea: clic en la línea para acercar una chincheta (o escribe Ini y Fin) · Intro o Aplicar para ponerlos · Esc cancela";

    private GebeCAD.Core.Model.LineEntity? Line => lineId is int id ? editor.Document.FindLine(id) : null;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } hit)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        if (Line is not { } line || hit.Id != line.Id)
        {
            (lineId, first, last) = (hit.Id, 0, 0);
            pieceId = editor.HitPieceEdge(screenPx, worldMm, view())?.Piece.Id;
            editor.SelectLine(hit.Id);
            return;
        }
        var poly = editor.Document.LinePolyline(line);
        var length = Polyline.Length(poly);
        var along = Polyline.Closest(poly, worldMm).Along;
        if (!Range(line, _ => { }, out var from, out var to)) (from, to) = (first, length - last);
        if (Math.Abs(along - from) <= Math.Abs(along - to))
        {
            first = along;
            Inputs.Values[FromIni] = "";
        }
        else
        {
            last = length - along;
            Inputs.Values[FromFin] = "";
        }
    }

    /// <summary>El tramo, medido desde el inicio de la línea: lo escrito manda sobre las chinchetas.</summary>
    private bool Range(GebeCAD.Core.Model.LineEntity line, Action<string> onError, out double from, out double to)
    {
        (from, to) = (0, 0);
        if (!Inputs.TryGetOptionalMm(FromIni, onError, out var ini) || !Inputs.TryGetOptionalMm(FromFin, onError, out var fin)) return false;
        var length = editor.Document.LineLength(line);
        (from, to) = (ini ?? first, length - (fin ?? last));
        if (from >= -1e-6 && to <= length + 1e-6) return true;
        onError($"La línea mide {Units.Format(length)} {Units.Symbol}: ese tramo se sale.");
        return false;
    }

    private double[]? Positions(Action<string> onError)
    {
        if (Line is not { } line || !Range(line, onError, out var from, out var to)
            || !SpreadHelp.TryAmount(Inputs, Step, Count, onError, out var n, out var step)) return null;
        try
        {
            return Spread.Positions(from, to, (SpreadEnds)Inputs.Choice(Ends), n, step);
        }
        catch (ArgumentException e)
        {
            onError(e.Message);
            return null;
        }
    }

    public void Submit()
    {
        if (Line is not { } line)
        {
            report("Primero haz clic en la línea.");
            return;
        }
        if (Positions(report) is not { } at || !Inputs.TryGetMm(Diameter, report, out var diameter)) return;
        if (EditRun.Run(editor, () => Spread.OnLine(editor.Document, line.Id, (SpreadKind)Inputs.Choice(Kind), at, Inputs.Choice(Number) + 1, diameter, pieceId), report, _ => { }))
            lineId = null;
    }

    public void Finish() => Submit();

    public void Cancel() => lineId = null;

    public double? Live(DataField field)
    {
        if (Line is not { } line || !Range(line, _ => { }, out var from, out var to)) return null;
        return field switch
        {
            DataField.Ini => from,
            DataField.Fin => editor.Document.LineLength(line) - to,
            DataField.Dist when SpreadHelp.TryAmount(Inputs, Step, Count, _ => { }, out var n, out _) && n is int k => (to - from) / (k + 1),
            _ => null,
        };
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Line is not { } line) return;
        var poly = editor.Document.LinePolyline(line);
        Preview.Polyline(dc, v, poly, Preview.Highlight);
        if (!Range(line, _ => { }, out var from, out var to)) return;
        foreach (var along in new[] { from, to }) Preview.Pin(dc, v, Polyline.AtDistance(poly, along).Point);
        if (Positions(_ => { }) is not { } at) return;
        foreach (var along in at) Preview.Marker(dc, v, Polyline.AtDistance(poly, along).Point);
        Preview.LabelAt(dc, v, Polyline.AtDistance(poly, at[^1]).Point, $"{at.Length}");
    }
}

/// <summary>Fila de taladros (0.29): clic donde empieza y clic donde acaba; salen en línea recta. Los de fuera de la pieza no se ponen.</summary>
internal sealed class DrillRowTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int Step = 0, Count = 1, Ends = 2, Diameter = 3, OffsetX = 4, OffsetY = 5;

    private Vec2? start;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Fila de taladros",
        ("Distancia entre ellos (cm)", ""),
        ("Cuántos entre los extremos (si no escribes la distancia)", "3"),
        ("En los extremos", "1"),
        ("Diámetro (cm)", "0,3"),
        ("X (cm, vacío = con el ratón)", ""),
        ("Y (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "distancia entre ellos"), null, null, null, (DataField.X, "del primero al último"), (DataField.Y, "")],
        Choices = [(Ends, () => SpreadHelp.Ends)],
        ButtonText = "Aplicar",
    };

    public bool HasPopup => false;
    public bool DragAsTwoClicks => start is null;
    public Vec2? Anchor => start;

    public string Hint => start is null
        ? "Fila de taladros: haz clic donde va el primero"
        : "Fila de taladros: haz clic donde va el último (o escribe X e Y y pulsa Intro) · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var at = editor.Snap(screenPx, worldMm, view()).Position;
        if (start is not { } a)
        {
            start = at;
            return;
        }
        if (End(a, at, report) is { } end) Create(a, end);
    }

    private Vec2? End(Vec2 from, Vec2 mouse, Action<string> onError)
    {
        if (!Inputs.TryGetOptionalMm(OffsetX, onError, out var dx) || !Inputs.TryGetOptionalMm(OffsetY, onError, out var dy)) return null;
        return from + DataEntry.Offset(dx, dy, mouse - from);
    }

    private void Create(Vec2 from, Vec2 to)
    {
        if (!SpreadHelp.TryAmount(Inputs, Step, Count, report, out var n, out var step) || !Inputs.TryGetMm(Diameter, report, out var diameter)) return;
        if (EditRun.Run(editor, () => Spread.Drills(editor.Document, from, to, (SpreadEnds)Inputs.Choice(Ends), n, step, diameter), report, _ => { })) start = null;
    }

    public void Submit()
    {
        if (start is not { } a) report("Primero haz clic donde va el primer taladro.");
        else if (Inputs.IsEmpty(OffsetX) && Inputs.IsEmpty(OffsetY)) report("Escribe X e Y, o haz clic donde va el último.");
        else if (End(a, a, report) is { } end) Create(a, end);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = editor.Snap(screenPx, worldMm, view()).Position;

    public void Cancel() => start = null;

    public double? Live(DataField field)
    {
        if (start is not { } a || End(a, cursor, _ => { }) is not { } end) return null;
        return field switch
        {
            DataField.X => end.X - a.X,
            DataField.Y => end.Y - a.Y,
            DataField.Dist when SpreadHelp.TryAmount(Inputs, Step, Count, _ => { }, out var n, out _) && n is int k => a.DistanceTo(end) / (k + 1),
            _ => null,
        };
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (start is not { } a) return;
        Preview.Marker(dc, v, a);
        if (End(a, cursor, _ => { }) is not { } end) return;
        Preview.Polyline(dc, v, [a, end], Preview.Pen);
        if (!SpreadHelp.TryAmount(Inputs, Step, Count, _ => { }, out var n, out var step)) return;
        try
        {
            var at = Spread.Positions(0, a.DistanceTo(end), (SpreadEnds)Inputs.Choice(Ends), n, step);
            var u = (end - a).Normalized();
            foreach (var d in at) Drawing.DrawingSurface.DrawDrill(dc, v, a + u * d, 3, Preview.Pen);
            Preview.LabelAt(dc, v, end, $"{at.Length} taladros");
        }
        catch (ArgumentException)
        {
        }
    }
}
