using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Medir pieza a pieza: clic dentro de una pieza y dentro de otra. Da la distancia más corta entre sus líneas de
/// corte y la deja marcada hasta el siguiente clic. No crea nada.
/// </summary>
internal sealed class MeasurePiecesTool(Editor editor, Action<string> showResult, Action<string> report) : ITool
{
    private int? first;
    private (Vec2 A, Vec2 B, string Text)? shown;

    public string Hint => first is null
        ? "Pieza a pieza: haz clic dentro de la primera pieza"
        : "Pieza a pieza: haz clic dentro de la otra pieza (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (first is not int a || editor.Document.FindPiece(a) is null)
        {
            (first, shown) = (piece.Id, null);
            editor.SelectPiece(piece.Id);
            return;
        }
        if (piece.Id == a)
        {
            report("Haz clic dentro de otra pieza.");
            return;
        }
        var (distance, onA, onB) = Measurements.PieceToPiece(editor.Document, a, piece.Id);
        var text = $"{Units.Format(distance)} {Units.Symbol}";
        showResult($"Pieza a pieza: {text} (entre las líneas de corte de {editor.Document.FindPiece(a)!.Name} y {piece.Name})"
            + (distance == 0 ? ". Se tocan o se montan." : ""));
        (first, shown) = (null, (onA, onB, text));
    }

    public void Cancel() => (first, shown) = (null, null);

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (shown is not { } s) return;
        Preview.Polyline(dc, v, [s.A, s.B], Preview.Highlight);
        Preview.LabelAt(dc, v, (s.A + s.B) * 0.5, s.Text);
    }
}

/// <summary>
/// Entre líneas (0.36: «Distance 2 Line»): la distancia más corta, o en vertical, en horizontal o según el hilo; en estas, la medida
/// corre con el ratón por la primera línea y un clic la fija.
/// </summary>
internal sealed class MeasureLinesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int How = 0, Ini = 1, Fin = 2;
    private const int Shortest = 0, Vertical = 1, Horizontal = 2, AlongGrain = 3;

    private int? first;
    private int? second;
    private (Vec2 A, Vec2 B, string Text)? shown;

    public override ToolInputs Inputs { get; } = new("Entre líneas", ("Cómo se mide", "0"), ("Ini: sitio en la primera línea (cm, vacío = con el ratón)", ""), ("Fin: sitio en la primera línea (cm, vacío = con el ratón)", ""))
    {
        Map = [null, (DataField.Ini, "desde dónde se mide"), (DataField.Fin, "")],
        Choices = [(How, () => ["Lo más corto entre las dos", "En vertical", "En horizontal", "Paralela al hilo", "Perpendicular al hilo"])],
        OptionTexts = ["Dejar la cota dibujada"],
        ShowIf = [(Ini, x => x.Choice(How) != Shortest), (Fin, x => x.Choice(How) != Shortest)],
    };

    private int Mode => Inputs.Choice(How);

    public override string Hint => first is null ? "Entre líneas: haz clic en la primera línea"
        : second is null ? "Entre líneas: haz clic en la otra línea (Esc cancela)"
        : "Entre líneas: mueve el ratón por la primera línea y haz clic para fijar la medida · Esc termina";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (first is int a && second is int b && Doc.FindLine(a) is not null && Doc.FindLine(b) is not null)
        {
            Try(() =>
            {
                var (from, to) = Across(a, b);
                Fix(from, to, Names[Mode]);
            });
            return;
        }
        if (LineUnder(screenPx) is not { } line) return;
        if (first is not int one || Doc.FindLine(one) is null)
        {
            (first, second, shown) = (line.Id, null, null);
            Editor.SelectLine(line.Id);
            return;
        }
        if (line.Id == one)
        {
            Say("Haz clic en otra línea.");
            return;
        }
        if (Mode != Shortest)
        {
            second = line.Id;
            return;
        }
        var (distance, onA, onB) = Measurements.LineToLine(Doc, one, line.Id);
        first = null;
        Fix(onA, onB, distance == 0 ? "se cruzan o se tocan" : "lo más corto entre las dos");
    }

    private static readonly string[] Names = ["", "en vertical", "en horizontal", "paralela al hilo", "perpendicular al hilo"];

    private void Fix(Vec2 from, Vec2 to, string how)
    {
        var text = Cm(from.DistanceTo(to));
        shown = (from, to, text);
        if (Inputs.Option && from.DistanceTo(to) > 1e-6) Run(() => new AddDimensionCommand(new Dimension(new DimensionEnd(null, from), new DimensionEnd(null, to))));
        Tell($"Entre líneas: {text} ({how})");
    }

    private (Vec2 From, Vec2 To) Across(int a, int b)
    {
        var line = Doc.FindLine(a)!;
        return Measurements.Across(Doc, a, PlaceOn(line, MouseScreen, Mouse, Ini, Fin).At, b, Direction(a, b));
    }

    private Vec2 Direction(int a, int b)
    {
        if (Mode is Vertical or Horizontal) return Mode == Vertical ? new Vec2(0, 1) : new Vec2(1, 0);
        var piece = new[] { a, b }.Select(id => Doc.PiecesInUse.FirstOrDefault(p => p.UsesLine(id) || p.UsesInternal(id))).OfType<PieceEntity>().FirstOrDefault()
            ?? throw new ArgumentException("Esas líneas no son de ninguna pieza: no hay hilo con el que medir.");
        var grain = (piece.GrainEnd - piece.GrainStart).Normalized();
        return Mode == AlongGrain ? grain : new Vec2(-grain.Y, grain.X);
    }

    public override double? Live(DataField field)
    {
        if (first is not int a || second is null || Doc.FindLine(a) is not { } line || field is not (DataField.Ini or DataField.Fin)) return null;
        var poly = Doc.LinePolyline(line);
        var along = Polyline.Closest(poly, Mouse).Along;
        return field == DataField.Ini ? along : Polyline.Length(poly) - along;
    }

    public override void Cancel() => (first, second, shown) = (null, null, null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, first);
        Glow(dc, v, second);
        if (first is null || second is null) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        if (shown is { } s) Draw(s.A, s.B, s.Text);
        if (first is not int a || second is not int b || Doc.FindLine(a) is null || Doc.FindLine(b) is null) return;
        try
        {
            var (from, to) = Across(a, b);
            Preview.Marker(dc, v, from);
            Draw(from, to, Cm(from.DistanceTo(to)));
        }
        catch (ArgumentException)
        {
        }

        void Draw(Vec2 from, Vec2 to, string text)
        {
            Preview.Polyline(dc, v, [from, to], Preview.Highlight);
            Preview.LabelAt(dc, v, (from + to) * 0.5, text);
        }
    }
}

/// <summary>Medir ángulo (0.36): el que forman dos líneas, en grados.</summary>
internal sealed class MeasureAngleTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private static readonly ToolInputs None = new("Medir ángulo");

    private (int Line, Vec2 At)? first;
    private (Vec2 At, string Text)? shown;

    public override ToolInputs Inputs => None;

    protected override bool HasInputs => false;

    public override string Hint => first is null ? "Medir ángulo: haz clic en la primera línea" : "Medir ángulo: haz clic en la otra línea (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        if (first is not { } a || Doc.FindLine(a.Line) is null)
        {
            (first, shown) = ((line.Id, worldMm), null);
            return;
        }
        Try(() =>
        {
            var text = Degrees(Measurements.Angle(Doc, a.Line, a.At, line.Id, worldMm));
            (first, shown) = (null, (worldMm, text));
            Tell($"Ángulo: {text}");
        });
    }

    private static string Degrees(double angle) => angle.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + "°";

    public override void Cancel() => (first, shown) = (null, null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        var under = Editor.HitLine(MouseScreen, v)?.Id;
        Glow(dc, v, under);
        Glow(dc, v, first?.Line);
        if (shown is { } s) Preview.LabelAt(dc, v, s.At, s.Text);
        if (first is { } a && under is int b && b != a.Line && Doc.FindLine(a.Line) is not null)
            Preview.LabelAt(dc, v, Mouse, Degrees(Measurements.Angle(Doc, a.Line, a.At, b, Mouse)));
    }
}
