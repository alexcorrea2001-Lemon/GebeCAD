using System.Globalization;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;
using Outline = GebeCAD.Core.Verification.Contour;

namespace GebeCAD.App.Tools;

/// <summary>Cosas comunes de las herramientas de Verificar: elegir un sitio del contorno de una pieza.</summary>
internal static class VerifyPick
{
    /// <summary>Pieza bajo el clic (por su borde o por dentro) y el sitio, enganchado a un punto si hay uno cerca.</summary>
    public static (PieceEntity Piece, Vec2 At)? Contour(Editor editor, Vec2 screenPx, Vec2 worldMm, ViewTransform view)
    {
        var at = editor.Snap(screenPx, worldMm, view).Position;
        var piece = editor.HitPieceEdge(screenPx, worldMm, view)?.Piece ?? editor.Document.PieceAt(worldMm);
        return piece is null ? null : (piece, at);
    }

    public static string Cm(double mm) => $"{Units.Format(mm)} {Units.Symbol}";

    public static string List(IEnumerable<double> mm) => string.Join(" · ", mm.Select(Units.Format)) is { Length: > 0 } s ? s + " " + Units.Symbol : "ninguno";
}

/// <summary>Perímetro: clic en una pieza y dice lo que mide su contorno, de costura y de corte.</summary>
internal sealed class PerimeterTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    public string Hint => "Perímetro: haz clic en una pieza";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en una pieza.");
            return;
        }
        // Una pieza simétrica se mide entera (0.49).
        var whole = editor.Document.Whole;
        var (sew, cut) = Outline.Perimeters(whole, whole.FindPiece(hit.Piece.Id)!);
        editor.SelectPiece(hit.Piece.Id);
        showResult($"{hit.Piece.Name}{(editor.Document.IsMirrored(hit.Piece) ? ", entera" : "")}: perímetro de costura {VerifyPick.Cm(sew)} · de corte {VerifyPick.Cm(cut)}");
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) { }

    public void Cancel() { }

    public void Render(DrawingContext dc, ViewTransform v) { }
}

/// <summary>Perímetro 2 puntos: dos clics en el contorno de una pieza y dice lo que hay entre ellos por un lado y por el otro.</summary>
internal sealed class Perimeter2Tool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private (PieceEntity Piece, Vec2 At)? first;

    public string Hint => first is null
        ? "Perímetro 2 puntos: haz clic en el primer sitio del contorno de una pieza"
        : "Perímetro 2 puntos: haz clic en el segundo sitio del contorno · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en el contorno de una pieza.");
            return;
        }
        if (first is not { } a)
        {
            first = hit;
            return;
        }
        if (hit.Piece.Id != a.Piece.Id)
        {
            report("Los dos sitios tienen que ser de la misma pieza.");
            return;
        }
        var (one, other) = Outline.Between(editor.Document, hit.Piece, a.At, hit.At);
        showResult($"{hit.Piece.Name}: entre los dos sitios hay {VerifyPick.Cm(Math.Min(one, other))} por el lado corto y {VerifyPick.Cm(Math.Max(one, other))} por el largo");
        first = null;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) { }

    public void Cancel() => first = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is { } a) Preview.Marker(dc, v, a.At);
    }
}

/// <summary>Entre piquetes: clic en una pieza y dice la distancia, por el contorno, de cada piquete al siguiente.</summary>
internal sealed class NotchGapsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private PieceEntity? shown;

    public string Hint => "Entre piquetes: haz clic en una pieza";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en una pieza.");
            return;
        }
        var whole = editor.Document.Whole;
        var gaps = Outline.NotchGaps(whole, whole.FindPiece(hit.Piece.Id)!);
        editor.SelectPiece(hit.Piece.Id);
        shown = hit.Piece;
        showResult(gaps.Count == 0
            ? $"{hit.Piece.Name}: hacen falta al menos dos piquetes."
            : $"{hit.Piece.Name}: entre piquetes, siguiendo el contorno: {VerifyPick.List(gaps.Select(g => g.Distance))}");
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) { }

    public void Cancel() => shown = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        // Número de orden de cada piquete, para saber a cuál se refiere cada distancia.
        if (shown is null || editor.Document.FindPiece(shown.Id) is null) return;
        var whole = editor.Document.Whole;
        var piece = whole.FindPiece(shown.Id)!;
        var gaps = Outline.NotchGaps(whole, piece);
        for (var k = 0; k < gaps.Count; k++)
        {
            try
            {
                var (outer, _) = whole.NotchGeometry(piece, piece.Notches[gaps[k].From]);
                Preview.LabelAt(dc, v, outer, (k + 1).ToString(CultureInfo.InvariantCulture));
            }
            catch (ArgumentException)
            {
            }
        }
    }
}

/// <summary>
/// Casar puntos: dos sitios en una pieza y dos en la otra (las dos costuras que se cosen juntas). Dice el largo de cada
/// costura, la diferencia y dónde caen sus piquetes.
/// </summary>
internal sealed class CompareSeamsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private readonly List<(PieceEntity Piece, Vec2 At)> clicks = [];

    public string Hint => clicks.Count switch
    {
        0 => "Casar puntos: haz clic en el principio de la costura en la primera pieza",
        1 => "Casar puntos: haz clic en el final de la costura en la primera pieza · Esc cancela",
        2 => "Casar puntos: haz clic en el principio de la costura en la otra pieza · Esc cancela",
        _ => "Casar puntos: haz clic en el final de la costura en la otra pieza · Esc cancela",
    };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en el contorno de una pieza.");
            return;
        }
        if (clicks.Count == 1 && hit.Piece.Id != clicks[0].Piece.Id)
        {
            report("El final de la primera costura tiene que estar en la misma pieza.");
            return;
        }
        if (clicks.Count == 3 && hit.Piece.Id != clicks[2].Piece.Id)
        {
            report("El final de la segunda costura tiene que estar en la misma pieza que su principio.");
            return;
        }
        clicks.Add(hit);
        if (clicks.Count < 4) return;
        var r = Outline.CompareSeams(editor.Document, clicks[0].Piece, clicks[0].At, clicks[1].At, clicks[2].Piece, clicks[2].At, clicks[3].At);
        var ok = r.Difference < 0.5 ? "casan" : $"diferencia {VerifyPick.Cm(r.Difference)}";
        showResult($"{clicks[0].Piece.Name} {VerifyPick.Cm(r.LengthA)} · {clicks[2].Piece.Name} {VerifyPick.Cm(r.LengthB)} · {ok}. "
            + $"Piquetes desde el principio: {VerifyPick.List(r.NotchesA)} / {VerifyPick.List(r.NotchesB)}");
        clicks.Clear();
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) { }

    public void Cancel() => clicks.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        for (var i = 0; i < clicks.Count; i++)
        {
            Preview.Marker(dc, v, clicks[i].At);
            Preview.LabelAt(dc, v, clicks[i].At, i % 2 == 0 ? "principio" : "final");
        }
    }
}

/// <summary>
/// Caminar pieza: clic en la salida de la pieza quieta y en la salida de la que camina. Moviendo el ratón por el contorno
/// de la quieta (o escribiendo el recorrido), la otra rueda por él y se ve dónde caen sus piquetes.
/// </summary>
internal sealed class WalkTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private const int Dist = 0, Ini = 1, Fin = 2, OnClick = 3;
    private const int SameWay = 0, OtherSide = 1;
    private const int MarkFixed = 1, MarkWalker = 2, MarkBoth = 3, SkipBit = 4;

    /// <summary>Trozos saltados a mano (0.54) de la quieta y de la que camina, y dónde se ha hecho el primer clic del que se está marcando.</summary>
    private readonly List<(Vec2 From, Vec2 To)> skipFixed = [], skipWalker = [];
    private (int Piece, Vec2 At)? skipFrom;

    private (int Piece, Vec2 At)? fixedStart;
    private (int Piece, Vec2 At)? walkerStart;
    private WalkPath? path;
    private (int Version, bool SameWay) pathKey;
    private double s;

    /// <summary>Línea de la quieta por la que iba el ratón: en ella se miden Ini y Fin mientras se escriben.</summary>
    private int hereLine;

    public ToolInputs Inputs { get; } = new("Caminar pieza",
        ("Recorrido (cm, vacío = con el ratón)", ""),
        ("Desde el principio de la línea (cm)", ""),
        ("Hasta el final de la línea (cm)", ""),
        ("Al hacer clic", "0"))
    {
        Map = [(DataField.Dist, "recorrido"), (DataField.Ini, "en la línea de la quieta"), (DataField.Fin, "en la línea de la quieta"), null],
        Choices = [(OnClick, () => ["Terminar", "Piquete en la pieza quieta", "Piquete en la que camina", "Piquete en las dos", "Saltarse un trozo (dos clics)"])],
        OptionTexts = ["Recorrer la otra pieza en el mismo sentido", "Por el otro lado (la que camina, volteada)"],
        ButtonText = "Aplicar",
    };

    private bool Marks => Inputs.Choice(OnClick) is MarkFixed or MarkWalker or MarkBoth;

    private bool Skips => Inputs.Choice(OnClick) == SkipBit;

    private bool Typed => !Inputs.IsEmpty(Dist) || !Inputs.IsEmpty(Ini) || !Inputs.IsEmpty(Fin);

    public string Hint => Walk is not null && Skips
        ? skipFrom is null ? "Caminar: haz clic donde empieza el trozo que se salta, en el contorno de una de las dos piezas · Esc: terminar"
            : "Caminar: haz clic donde acaba el trozo que se salta, en la misma pieza · Esc cancela el trozo"
        : Walk is not null
        ? "Caminar: mueve el ratón por el contorno de la pieza quieta (o escribe el recorrido y «Aplicar»)" + (Marks ? " · clic: pone el piquete · Esc: terminar" : " · clic o Esc: terminar")
        : fixedStart is null
            ? "Caminar pieza: haz clic en el punto de salida de la pieza que se queda quieta"
            : "Caminar pieza: haz clic en el punto de salida de la pieza que camina · Esc cancela";

    /// <summary>El recorrido, al día con los piquetes que se van poniendo y con el sentido elegido.</summary>
    private WalkPath? Walk
    {
        get
        {
            var doc = editor.Document;
            if (fixedStart is not { } a || walkerStart is not { } b || doc.FindPiece(a.Piece) is not { } still || doc.FindPiece(b.Piece) is not { } walker) return null;
            var key = (doc.Version, Inputs.Options[SameWay]);
            if (path is null || key != pathKey) (path, pathKey) = (Outline.Walk(doc, still, a.At, walker, b.At, reverseB: !Inputs.Options[SameWay], skipFixed, skipWalker), key);
            return path;
        }
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Walk is { } walk)
        {
            if (Skips)
            {
                Skip(screenPx, worldMm);
                return;
            }
            if (!Marks)
            {
                Cancel();
                return;
            }
            Follow(walk, worldMm);
            Mark(walk);
            return;
        }
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en el contorno de una pieza.");
            return;
        }
        if (fixedStart is not { } a || editor.Document.FindPiece(a.Piece) is null)
        {
            fixedStart = (hit.Piece.Id, hit.At);
            walkerStart = null;
            return;
        }
        if (hit.Piece.Id == a.Piece)
        {
            report("La que camina tiene que ser otra pieza.");
            return;
        }
        walkerStart = (hit.Piece.Id, hit.At);
        ClearSkips();
        (s, hereLine) = (0, 0);
    }

    /// <summary>Un clic del trozo que se salta: el primero dice en qué pieza está; el segundo lo cierra.</summary>
    private void Skip(Vec2 screenPx, Vec2 worldMm)
    {
        var (a, b) = (fixedStart!.Value.Piece, walkerStart!.Value.Piece);
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit || (hit.Piece.Id != a && hit.Piece.Id != b))
        {
            report("Haz clic en el contorno de una de las dos piezas (en su sitio, no en la que se mueve con el ratón).");
            return;
        }
        if (skipFrom is not { } from)
        {
            skipFrom = (hit.Piece.Id, hit.At);
            return;
        }
        if (hit.Piece.Id != from.Piece)
        {
            report("El trozo tiene que acabar en la misma pieza en la que empieza.");
            return;
        }
        var list = from.Piece == a ? skipFixed : skipWalker;
        list.Add((from.At, hit.At));
        (skipFrom, path) = (null, null);
        try
        {
            _ = Walk;
        }
        catch (ArgumentException e)
        {
            list.RemoveAt(list.Count - 1);
            report(e.Message);
        }
    }

    private void ClearSkips()
    {
        skipFixed.Clear();
        skipWalker.Clear();
        (skipFrom, path) = (null, null);
    }

    public void Submit()
    {
        if (Walk is not { } walk)
        {
            report("Primero elige las dos salidas.");
            return;
        }
        if (!Typed)
        {
            report("Escribe el recorrido, o mueve el ratón por el contorno.");
            return;
        }
        try
        {
            s = Written(walk);
        }
        catch (ArgumentException e)
        {
            report(e.Message);
            return;
        }
        if (Marks) Mark(walk);
    }

    /// <summary>El recorrido escrito: directo, o contando desde el principio o el final de la línea por la que se va.</summary>
    private double Written(WalkPath walk)
    {
        if (!Inputs.IsEmpty(Dist)) return Math.Clamp(EditRun.Mm(Inputs, Dist), 0, walk.LengthA);
        var line = editor.Document.LinePolyline(editor.Document.FindLine(hereLine) ?? editor.Document.FindLine(EdgeHere(walk).LineId)!);
        var length = Polyline.Length(line);
        var along = !Inputs.IsEmpty(Ini) ? EditRun.Mm(Inputs, Ini) : length - EditRun.Mm(Inputs, Fin);
        if (along < 0 || along > length) throw new ArgumentException($"Esa línea mide {VerifyPick.Cm(length)}.");
        return walk.ClosestA(Polyline.AtDistance(line, along).Point);
    }

    private (int LineId, double Along) EdgeHere(WalkPath walk) =>
        PiecePlacing.EdgeAt(editor.Document, editor.Document.FindPiece(fixedStart!.Value.Piece)!, walk.PointA(s));

    private void Mark(WalkPath walk)
    {
        var marks = new List<(int Piece, Vec2 At)>();
        var mode = Inputs.Choice(OnClick);
        if (mode is MarkFixed or MarkBoth) marks.Add((fixedStart!.Value.Piece, walk.PointA(s)));
        if (mode is MarkWalker or MarkBoth) marks.Add((walkerStart!.Value.Piece, walk.PointB(s)));
        EditRun.Run(editor, () => new SequenceCommand("Piquete al caminar", [.. marks.Select<(int Piece, Vec2 At), Func<PatternDocument, ICommand>>(m => d =>
        {
            var (line, along) = PiecePlacing.EdgeAt(d, d.FindPiece(m.Piece)!, m.At);
            return new AddNotchCommand(m.Piece, line, along);
        })]), report, _ => { });
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (Walk is { } walk) Follow(walk, worldMm);
    }

    /// <summary>Hasta dónde ha caminado: lo escrito, mientras se escribe, o donde está el ratón (null = no se ha movido).</summary>
    private void Follow(WalkPath walk, Vec2? mouse)
    {
        if (!Typed)
        {
            if (mouse is not { } at) return;
            s = walk.ClosestA(at);
            hereLine = EdgeHere(walk).LineId;
            return;
        }
        try
        {
            s = Written(walk);
        }
        catch (ArgumentException)
        {
            // A medio escribir: se queda donde estaba.
        }
    }

    public double? Live(DataField field)
    {
        if (Walk is not { } walk) return null;
        Follow(walk, null);
        if (field == DataField.Dist) return s;
        if (field is not (DataField.Ini or DataField.Fin)) return null;
        var (line, along) = EdgeHere(walk);
        return field == DataField.Ini ? along : Polyline.Length(editor.Document.LinePolyline(editor.Document.FindLine(line)!)) - along;
    }

    public void Cancel()
    {
        if (skipFrom is not null)
        {
            skipFrom = null;
            return;
        }
        (fixedStart, walkerStart) = (null, null);
        ClearSkips();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (fixedStart is { } a) Preview.Marker(dc, v, a.At);
        if (Walk is not { } walk || editor.Document.FindPiece(walkerStart!.Value.Piece) is not { } walker) return;
        Follow(walk, null);
        var t = walk.At(s);
        var here = walk.PointA(s);
        if (Inputs.Options[OtherSide])
        {
            var along = walk.TangentA(s);
            t = t.Then(Affine2.Reflection(here, here + along * 10));
        }
        var sew = editor.Document.PieceSewLine(walker).Select(t.Apply).ToList();
        sew.Add(sew[0]);
        Preview.Polyline(dc, v, sew, Preview.Highlight);
        // Lo que se salta, tachado, y el trozo que se está marcando.
        foreach (var gap in walk.SkippedA.Concat(walk.SkippedB)) Preview.Skipped(dc, v, gap);
        if (skipFrom is { } open) Preview.Pin(dc, v, open.At);
        // Piquetes de la que camina, ya movidos, y los de la quieta, para ver si coinciden.
        foreach (var n in walk.NotchesB) Preview.Marker(dc, v, t.Apply(walk.PointB(n)));
        Preview.Marker(dc, v, here);
        var nextA = walk.NotchesA.Where(n => n >= s - 0.01).Select(n => n - s).DefaultIfEmpty(double.NaN).Min();
        var nextB = walk.NotchesB.Where(n => n >= s - 0.01).Select(n => n - s).DefaultIfEmpty(double.NaN).Min();
        var text = $"Recorrido {VerifyPick.Cm(s)}";
        if (!double.IsNaN(nextA) && !double.IsNaN(nextB))
            text += $" · próximo piquete: quieta a {VerifyPick.Cm(nextA)}, la otra a {VerifyPick.Cm(nextB)}" + (Math.Abs(nextA - nextB) > 0.5 ? $" (no casan por {VerifyPick.Cm(Math.Abs(nextA - nextB))})" : " (casan)");
        Preview.LabelAt(dc, v, here, text);
    }
}
