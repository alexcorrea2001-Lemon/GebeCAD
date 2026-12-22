using System.Globalization;
using System.Windows.Media;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;
using GebeCAD.Core.View;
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
        var (sew, cut) = Outline.Perimeters(editor.Document, hit.Piece);
        editor.SelectPiece(hit.Piece.Id);
        showResult($"{hit.Piece.Name}: perímetro de costura {VerifyPick.Cm(sew)} · de corte {VerifyPick.Cm(cut)}");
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
        var gaps = Outline.NotchGaps(editor.Document, hit.Piece);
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
        if (shown is null || editor.Document.FindPiece(shown.Id) is not { } piece) return;
        var gaps = Outline.NotchGaps(editor.Document, piece);
        for (var k = 0; k < gaps.Count; k++)
        {
            try
            {
                var (outer, _) = editor.Document.NotchGeometry(piece, piece.Notches[gaps[k].From]);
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
    private (PieceEntity Piece, Vec2 At)? fixedStart;
    private WalkPath? walk;
    private int? walkerId;
    private double s;

    public ToolInputs Inputs { get; } = new("Caminar pieza", ("Recorrido (cm, vacío = con el ratón)", ""))
    {
        Map = [(GebeCAD.Core.Input.DataField.Dist, "recorrido")],
        OptionTexts = ["Recorrer la otra pieza en el mismo sentido"],
        ButtonText = "Aplicar",
    };

    public string Hint => walk is not null
        ? "Caminar: mueve el ratón por el contorno de la pieza quieta (o escribe el recorrido) · clic o Esc: terminar"
        : fixedStart is null
            ? "Caminar pieza: haz clic en el punto de salida de la pieza que se queda quieta"
            : "Caminar pieza: haz clic en el punto de salida de la pieza que camina · Esc cancela";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (walk is not null)
        {
            Cancel();
            return;
        }
        if (VerifyPick.Contour(editor, screenPx, worldMm, view()) is not { } hit)
        {
            report("Haz clic en el contorno de una pieza.");
            return;
        }
        if (fixedStart is not { } a)
        {
            fixedStart = hit;
            return;
        }
        if (hit.Piece.Id == a.Piece.Id)
        {
            report("La que camina tiene que ser otra pieza.");
            return;
        }
        walk = Outline.Walk(editor.Document, a.Piece, a.At, hit.Piece, hit.At, reverseB: !Inputs.Option);
        walkerId = hit.Piece.Id;
        s = 0;
    }

    public void Submit()
    {
        if (walk is null)
        {
            report("Primero elige las dos salidas.");
            return;
        }
        if (!Inputs.TryGetMm(0, report, out var mm)) return;
        s = Math.Clamp(mm, 0, walk.LengthA);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (walk is null || !Inputs.IsEmpty(0)) return;
        s = Polyline.Closest(walk.PathA, worldMm).Along;
    }

    public void Cancel()
    {
        fixedStart = null;
        walk = null;
        walkerId = null;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (fixedStart is { } a) Preview.Marker(dc, v, a.At);
        if (walk is null || walkerId is not int id || editor.Document.FindPiece(id) is not { } walker) return;
        var t = walk.At(s);
        var sew = editor.Document.PieceSewLine(walker).Select(t.Apply).ToList();
        sew.Add(sew[0]);
        Preview.Polyline(dc, v, sew, Preview.Highlight);
        // Piquetes de la que camina, ya movidos, y los de la quieta, para ver si coinciden.
        foreach (var n in walk.NotchesB) Preview.Marker(dc, v, t.Apply(walk.PointB(n)));
        var here = walk.PointA(s);
        Preview.Marker(dc, v, here);
        var nextA = walk.NotchesA.Where(n => n >= s - 0.01).Select(n => n - s).DefaultIfEmpty(double.NaN).Min();
        var nextB = walk.NotchesB.Where(n => n >= s - 0.01).Select(n => n - s).DefaultIfEmpty(double.NaN).Min();
        var text = $"Recorrido {VerifyPick.Cm(s)}";
        if (!double.IsNaN(nextA) && !double.IsNaN(nextB))
            text += $" · próximo piquete: quieta a {VerifyPick.Cm(nextA)}, la otra a {VerifyPick.Cm(nextB)}" + (Math.Abs(nextA - nextB) > 0.5 ? $" (no casan por {VerifyPick.Cm(Math.Abs(nextA - nextB))})" : " (casan)");
        Preview.LabelAt(dc, v, here, text);
    }
}
