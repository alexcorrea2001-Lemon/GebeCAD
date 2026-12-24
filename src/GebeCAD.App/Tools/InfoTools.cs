using System.Globalization;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using GebeCAD.Core.Verification;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

internal enum InfoFieldKind
{
    Text,
    Choice,
    Check,

    /// <summary>Atributos del punto: un botón por letra.</summary>
    Letters,

    /// <summary>Solo se lee.</summary>
    Note,
}

/// <summary>Un dato del panel. El valor va siempre como texto: en una lista, el índice; en una casilla, «1» o vacío.</summary>
internal sealed record InfoField(string Key, string Label, InfoFieldKind Kind, string Value, IReadOnlyList<string>? Items = null, string? Tip = null);

/// <summary>
/// Datos de un punto, una línea o una pieza (0.37: «Edit Point / Line / Piece Info»), en el panel de la derecha. Un clic elige; las
/// flechas y «Seguimiento» pasan al siguiente en el sentido del reloj sin cerrar nada.
/// </summary>
internal abstract class InfoTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action<Vec2> show) : StepTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("");

    protected override bool HasInputs => false;

    /// <summary>Se ha elegido otro (o ninguno).</summary>
    public event Action? Moved;

    public abstract string Title { get; }

    /// <summary>Lo que se puede dejar pasar en el seguimiento (el primero, todo). Vacío: sin filtro.</summary>
    public virtual IReadOnlyList<string> Filters => [];

    public int Filter { get; set; }

    /// <summary>Qué se está viendo: «Delantero · 3 de 8». Null si no hay nada elegido.</summary>
    public abstract string? Where { get; }

    /// <summary>Pasa al siguiente (1) o al anterior (−1). False si no hay a dónde.</summary>
    public abstract bool Go(int direction);

    public abstract IReadOnlyList<InfoField> Fields();

    /// <summary>El cambio que piden esos valores; null si no cambia nada.</summary>
    protected abstract ICommand? Build(Func<string, string> value);

    /// <summary>Aplica los valores del panel. Devuelve el aviso si algo no vale.</summary>
    public string? Apply(Func<string, string> value)
    {
        try
        {
            return Build(value) is { } command ? Editor.TryExecute(command) : null;
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }

    protected void Arrive(Vec2? at)
    {
        if (at is { } place) show(place);
        Moved?.Invoke();
    }

    protected static double Number(string text, string what) => string.IsNullOrWhiteSpace(text) ? 0
        : Calculator.TryEvaluate(text, out var n, out _) ? n : throw new ArgumentException($"{what}: «{text}» no es un número.");

    protected static string Text(double value) => value.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"));

    /// <summary>Pieza de una línea; si es de varias, la que se está viendo.</summary>
    protected int? OwnerOf(int lineId, int? current)
    {
        var owners = Doc.PiecesInUse.Where(p => p.UsesLine(lineId) || p.UsesInternal(lineId)).Select(p => p.Id).ToArray();
        return current is int now && owners.Contains(now) ? now : owners.Cast<int?>().FirstOrDefault();
    }
}

internal sealed class PointInfoTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action<Vec2> show) : InfoTool(editor, view, report, note, show)
{
    private const InfoShow Everything = InfoShow.Numbers | InfoShow.Rules | InfoShow.Notches | InfoShow.Attributes;

    private TrackPoint? current;

    public override string Title => "Datos del punto";

    public override IReadOnlyList<string> Filters => ["Todos los puntos y piquetes", "Solo los escalados", "Solo las puntas de línea", "Solo los de en medio", "Solo los piquetes", "Solo los sueltos"];

    public override string Hint => current is null
        ? "Datos del punto: haz clic en un punto o en un piquete, o pasa el ratón por una línea para ver los suyos"
        : "Datos del punto: cambia lo que quieras a la derecha · las flechas pasan al siguiente y guardan lo cambiado";

    /// <summary>El sitio elegido tal como está ahora (los índices de los piquetes cambian al ponerlos y quitarlos).</summary>
    private TrackPoint? Now
    {
        get
        {
            if (current is not { } c || (c.PieceId is int piece && Doc.FindPiece(piece) is null)) return null;
            foreach (var t in Tracking.Points(Doc, c.PieceId, PointFilter.All))
                if (c.PointId is int id ? t.PointId == id : t.At.DistanceTo(c.At) < 0.1) return t;
            return null;
        }
    }

    private IReadOnlyList<TrackPoint> Path => Tracking.Points(Doc, current?.PieceId ?? (current is null ? Editor.SelectedPiece?.Id ?? Doc.PiecesInUse.FirstOrDefault()?.Id : null), (PointFilter)Filter);

    public override string? Where
    {
        get
        {
            if (Now is not { } now) return null;
            var all = Path.ToList();
            var place = all.IndexOf(now);
            return $"{(now.PieceId is int piece ? Doc.FindPiece(piece)!.Name : "Fuera de las piezas")} · {(now.PointId is int id ? Doc.FindPoint(id)!.Name : "piquete")}"
                + (place >= 0 ? $" ({place + 1} de {all.Count})" : "");
        }
    }

    public void Show(int pointId)
    {
        var piece = Doc.PiecesInUse.FirstOrDefault(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId)).Any(l => Doc.FindLine(l)?.Uses(pointId) == true))?.Id;
        Choose(Tracking.Points(Doc, piece, PointFilter.All).Where(t => t.PointId == pointId).Cast<TrackPoint?>().FirstOrDefault());
    }

    private void Choose(TrackPoint? place)
    {
        current = place;
        Editor.SelectPoint(place?.PointId);
        Arrive(place?.At);
    }

    public override bool Go(int direction)
    {
        var path = Path;
        if (path.Count == 0) return false;
        // Si el de ahora no pasa el filtro, se sigue desde su sitio.
        if (Now is { } now && !path.Contains(now))
        {
            var all = Tracking.Points(Doc, now.PieceId, PointFilter.All).ToList();
            var from = all.IndexOf(now);
            for (var i = 1; i <= all.Count; i++)
                if (all[((from + direction * i) % all.Count + all.Count) % all.Count] is var next && path.Contains(next))
                {
                    Choose(next);
                    return true;
                }
        }
        Choose(Now is { } here ? Tracking.Step(path, here, direction) : path[0]);
        return true;
    }

    /// <summary>El punto o piquete que se elegiría con el ratón ahí: el que está debajo o, sobre una línea, el suyo más cercano.</summary>
    private TrackPoint? Under(Vec2 screenPx, Vec2 worldMm)
    {
        if (NotchHelp.Hit(Editor, View, screenPx) is { } notch && Editor.HitPoint(screenPx, View) is null)
            return Tracking.Points(Doc, notch.Piece.Id, PointFilter.Notches).Where(t => t.NotchIndex == notch.Index).Cast<TrackPoint?>().FirstOrDefault();
        var line = Editor.HitLine(screenPx, View, 10);
        if (Editor.HitPoint(screenPx, View) is { } point)
        {
            line = Doc.Lines.FirstOrDefault(l => l.Uses(point.Id) && OwnerOf(l.Id, current?.PieceId) is int o && o == current?.PieceId) ?? Doc.Lines.FirstOrDefault(l => l.Uses(point.Id));
            return Tracking.Points(Doc, line is null ? null : OwnerOf(line.Id, current?.PieceId), PointFilter.All).Where(t => t.PointId == point.Id).Cast<TrackPoint?>().FirstOrDefault();
        }
        if (line is null) return null;
        var near = Tracking.Points(Doc, OwnerOf(line.Id, current?.PieceId), (PointFilter)Filter)
            .Where(t => Polyline.Closest(Doc.LinePolyline(line), t.At).Distance < 0.1).ToArray();
        return near.Length == 0 ? null : near.MinBy(t => t.At.DistanceTo(worldMm));
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx, worldMm) is { } hit) Choose(hit);
        else Say("Haz clic en un punto, en un piquete o en una línea.");
    }

    public override IReadOnlyList<InfoField> Fields()
    {
        if (Now is not { } now) return [];
        var form = InfoEdits.Read(Doc, now);
        var list = new List<InfoField>();
        if (now.PointId is not null)
        {
            list.Add(new("name", "Nombre", InfoFieldKind.Text, form.Name));
            list.Add(new("number", "Número de punto (vacío = ninguno)", InfoFieldKind.Text, form.Number?.ToString(CultureInfo.InvariantCulture) ?? "", null, "Para casar puntos y para las alteraciones a medida. No se repite en la pieza."));
            list.Add(new("rule", "Regla de escalado", InfoFieldKind.Choice, RuleIndex(form.Rule).ToString(CultureInfo.InvariantCulture),
                ["Sin escalado", "Propio, sin número", .. Doc.GradeRules.Select(r => r.ToString())]));
            if (form.Corner is bool corner) list.Add(new("corner", "La línea pasa por él", InfoFieldKind.Choice, corner ? "0" : "1", ["En esquina", "En curva"]));
        }
        if (now is { PieceId: int piece, LineId: int line } && Doc.FindPiece(piece)!.UsesLine(line))
        {
            list.Add(new("notch", "Piquete", InfoFieldKind.Choice, form.NotchType.ToString(CultureInfo.InvariantCulture), ["Sin piquete", .. NotchHelp.Names(Editor)]));
            list.Add(new("angle", "Inclinación del piquete (°)", InfoFieldKind.Text, Text(form.NotchAngle)));
        }
        if (now.PointId is not null) list.Add(new("attributes", "Atributos", InfoFieldKind.Letters, form.Attributes));
        return list;
    }

    private int RuleIndex(int rule) => rule switch
    {
        PointForm.NoRule => 0,
        PointForm.OwnRule => 1,
        _ => 2 + Doc.GradeRules.Select(r => r.Number).ToList().IndexOf(rule),
    };

    protected override ICommand? Build(Func<string, string> value)
    {
        if (Now is not { } now) return null;
        var form = InfoEdits.Read(Doc, now);
        var keys = Fields().Select(f => f.Key).ToHashSet();
        if (keys.Contains("name"))
        {
            var text = value("number").Trim();
            var rule = int.Parse(value("rule"), CultureInfo.InvariantCulture);
            form = form with
            {
                Name = value("name"),
                Number = text.Length == 0 ? null : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new ArgumentException("El número de punto es un número entero, sin decimales."),
                Rule = rule switch { 0 => PointForm.NoRule, 1 => PointForm.OwnRule, _ => Doc.GradeRules[rule - 2].Number },
                Attributes = value("attributes"),
            };
        }
        if (keys.Contains("corner")) form = form with { Corner = value("corner") == "0" };
        if (keys.Contains("notch")) form = form with { NotchType = int.Parse(value("notch"), CultureInfo.InvariantCulture), NotchAngle = Number(value("angle"), "Inclinación") };
        return InfoEdits.Point(Doc, now, form);
    }

    public override void Cancel() => Choose(null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Now is { } now) Preview.Pin(dc, v, now.At);
        if (Under(MouseScreen, Mouse) is not { } under) return;
        Preview.Marker(dc, v, under.At);
        var data = InfoLabels.Describe(Doc, under, Everything);
        var name = under.PointId is int id ? Doc.FindPoint(id)!.Name : "";
        Preview.LabelAt(dc, v, under.At, string.Join(" · ", new[] { name, data }.Where(t => t.Length > 0)));
    }
}

internal sealed class LineInfoTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action<Vec2> show) : InfoTool(editor, view, report, note, show)
{
    private static readonly char[] Letters = [.. LineLabels.Known.Select(k => k.Letter), .. Enumerable.Range('A', 26).Select(c => (char)c).Where(c => LineLabels.Known.All(k => k.Letter != c))];

    private int? current;
    private int? piece;

    public override string Title => "Datos de la línea";

    public override IReadOnlyList<string> Filters => ["Todas las líneas", "Solo las del contorno", "Solo las de dentro"];

    public override string Hint => current is null ? "Datos de la línea: haz clic en una línea"
        : "Datos de la línea: cambia lo que quieras a la derecha · las flechas pasan a la siguiente y guardan lo cambiado";

    private int? Now => current is int id && Doc.FindLine(id) is not null ? id : null;

    private IReadOnlyList<int> Path => Tracking.Lines(Doc, piece is int p && Doc.FindPiece(p) is not null ? p : Now is null ? Editor.SelectedPiece?.Id ?? Doc.PiecesInUse.FirstOrDefault()?.Id : null, (LineFilter)Filter);

    public override string? Where
    {
        get
        {
            if (Now is not int now) return null;
            var all = Path.ToList();
            var place = all.IndexOf(now);
            return (piece is int p && Doc.FindPiece(p) is { } owner ? owner.Name : "Fuera de las piezas") + (place >= 0 ? $" · línea {place + 1} de {all.Count}" : "");
        }
    }

    public void Show(int? lineId)
    {
        if (lineId is int id) piece = OwnerOf(id, piece);
        current = lineId;
        Editor.SelectLine(lineId);
        Arrive(lineId is int line && Doc.FindLine(line) is { } l && Doc.LinePolyline(l) is var poly ? Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point : null);
    }

    public override bool Go(int direction)
    {
        var path = Path;
        if (path.Count == 0) return false;
        if (Now is int now) Show(Tracking.Step(path, now, direction));
        else
        {
            piece = OwnerOf(path[0], piece);
            Show(path[0]);
        }
        return true;
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is { } line) Show(line.Id);
    }

    public override IReadOnlyList<InfoField> Fields()
    {
        if (Now is not int id) return [];
        var form = InfoEdits.ReadLine(Doc, id);
        var line = Doc.FindLine(id)!;
        var list = new List<InfoField> { new("name", $"Nombre (hasta {LineEntity.MaxNameLength} letras)", InfoFieldKind.Text, form.Name) };
        if (form.Label is { } label)
            list.Add(new("label", "Etiqueta", InfoFieldKind.Choice, Array.IndexOf(Letters, label[0]).ToString(CultureInfo.InvariantCulture),
                [.. Letters.Select(c => LineLabels.Known.FirstOrDefault(k => k.Letter == c).Use is { } use ? $"{c} · {use}" : c.ToString())]));
        if (form.SeamMm is double seam) list.Add(new("seam", $"Margen de costura ({Units.Symbol})", InfoFieldKind.Text, Units.Format(seam)));
        if (form.Fold is bool fold) list.Add(new("fold", "Es la línea del lomo", InfoFieldKind.Check, fold ? "1" : ""));
        if (form.OneSide is bool only) list.Add(new("oneSide", "Solo en esta mitad (la pieza es simétrica)", InfoFieldKind.Check, only ? "1" : ""));
        list.Add(new("kind", "", InfoFieldKind.Note, $"{(form.SeamMm is not null ? "Del contorno" : form.Label is not null ? "De dentro" : "Suelta")} · {line.KindLabel} · {line.PointIds.Count} puntos · {Cm(Doc.LineLength(line))}"));
        return list;
    }

    protected override ICommand? Build(Func<string, string> value)
    {
        if (Now is not int id) return null;
        var form = InfoEdits.ReadLine(Doc, id);
        form = form with { Name = value("name") };
        if (form.Label is not null) form = form with { Label = Letters[int.Parse(value("label"), CultureInfo.InvariantCulture)].ToString() };
        // Si no se ha tocado, se deja el valor exacto (el campo lo enseña redondeado).
        if (form.SeamMm is double seam && value("seam") != Units.Format(seam))
            form = form with { SeamMm = Units.TryParse(value("seam"), out var mm) ? mm : throw new ArgumentException("El margen no es una medida.") };
        if (form.Fold is not null) form = form with { Fold = value("fold") == "1" };
        if (form.OneSide is not null) form = form with { OneSide = value("oneSide") == "1" };
        return InfoEdits.Line(Doc, id, form);
    }

    public override void Cancel()
    {
        piece = null;
        Show(null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, Now);
        if (Editor.HitLine(MouseScreen, v) is not { } under) return;
        Glow(dc, v, under.Id);
        var inner = Doc.Pieces.Any(p => p.UsesInternal(under.Id));
        Preview.LabelAt(dc, v, Mouse, string.Join(" · ", new[] { under.Name ?? "", inner ? under.Label ?? LineLabels.Default : "", Cm(Doc.LineLength(under)) }.Where(t => t.Length > 0)));
    }
}

internal sealed class PieceInfoTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action<Vec2> show) : InfoTool(editor, view, report, note, show)
{
    private int? current;

    public override string Title => "Datos de la pieza";

    public override string Hint => current is null ? "Datos de la pieza: haz clic dentro de una pieza"
        : "Datos de la pieza: cambia lo que quieras a la derecha · las flechas pasan a la siguiente y guardan lo cambiado";

    private int? Now => current is int id && Doc.FindPiece(id) is not null ? id : null;

    private int[] Path => [.. Doc.PiecesInUse.Select(p => p.Id)];

    public override string? Where => Now is int id && Array.IndexOf(Path, id) is >= 0 and var place ? $"{Doc.FindPiece(id)!.Name} · pieza {place + 1} de {Path.Length}" : null;

    public void Show(int? pieceId)
    {
        current = pieceId;
        Editor.SelectPiece(pieceId);
        Arrive(pieceId is int id && Doc.FindPiece(id) is { } piece ? Polygon.Centroid(Doc.PieceSewLine(piece)) : null);
    }

    public override bool Go(int direction)
    {
        var path = Path;
        if (path.Length == 0) return false;
        Show(Now is int now ? Tracking.Step(path, now, direction) : path[0]);
        return true;
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if ((Doc.PieceAt(worldMm) ?? Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece) is { } piece) Show(piece.Id);
        else Say("Haz clic dentro de una pieza.");
    }

    public override IReadOnlyList<InfoField> Fields()
    {
        if (Now is not int id) return [];
        var form = InfoEdits.ReadPiece(Doc, id);
        var points = Tracking.Points(Doc, id, PointFilter.All);
        var rules = points.Select(t => t.PointId is int p ? Doc.RuleNumberOf(p) : null).OfType<int>().Distinct().Order().ToArray();
        return
        [
            new("name", "Nombre", InfoFieldKind.Text, form.Name),
            new("category", "Categoría (delantero, manga, cuello…)", InfoFieldKind.Text, form.Category),
            new("description", "Descripción", InfoFieldKind.Text, form.Description),
            new("note", "", InfoFieldKind.Note, (Cutting.Label(Doc, Doc.FindPiece(id)!) is { } cut ? cut + "\n" : "")
                + $"Tallas {Doc.Sizes.Names[0]} a {Doc.Sizes.Names[^1]}, base {Doc.Sizes.BaseName}\n"
                + $"Puntos: {Tracking.PointCount(Doc, id)} · escalados: {points.Count(t => t.PointId is int p && Doc.FindPoint(p)!.Grade is not null)}"
                + (rules.Length > 0 ? $"\nReglas que usa: {string.Join(", ", rules)}" : "")
                + (Doc.InfoOfPiece(id).Touched is { } touched ? $"\nTocada por última vez: {touched:d/M/yyyy, H:mm}" : "")),
        ];
    }

    protected override ICommand? Build(Func<string, string> value) =>
        Now is int id ? InfoEdits.Piece(Doc, id, new PieceForm(value("name"), value("category"), value("description"))) : null;

    public override void Cancel() => Show(null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Now is int id && Doc.PieceSewLine(Doc.FindPiece(id)!) is { Count: > 0 } sew) Preview.Polyline(dc, v, [.. sew, sew[0]], Preview.Highlight);
        if (Doc.PieceAt(Mouse) is not { } under) return;
        var info = Doc.InfoOfPiece(under.Id);
        Preview.LabelAt(dc, v, Mouse, string.Join(" · ", new[] { under.Name, info.Category, info.Description }.Where(t => t.Length > 0)));
    }
}

/// <summary>Copiar números de punto («Copy Point Num»): uno, o todos los del contorno de una pieza a otra.</summary>
internal sealed class CopyPointNumbersTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private int? source;

    public override ToolInputs Inputs { get; } = new("Copiar números") { OptionTexts = ["Todos los del contorno de la pieza"] };

    public override bool HasPopup => false;

    private bool Whole => Inputs.Option;

    public override string Hint => (Whole, source) switch
    {
        (false, null) => "Copiar números: haz clic en el punto que tiene el número",
        (false, _) => "Copiar números: haz clic en el punto de otra pieza que lo recibe · Esc cancela",
        (true, null) => "Copiar números: haz clic en un punto de la pieza que ya tiene los números",
        _ => "Copiar números: haz clic en el punto que le corresponde en la otra pieza · Esc cancela",
    };

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitPoint(screenPx, View) is not { } hit) Say("Haz clic sobre un punto.");
        else if (source is not int from || Doc.FindPoint(from) is null) source = hit.Id;
        else if (Run(() => Whole ? InfoEdits.CopyNumbers(Doc, Owner(from), from, Owner(hit.Id), hit.Id) : InfoEdits.CopyNumber(Doc, from, hit.Id)))
        {
            Tell(Whole ? "Números copiados a la otra pieza." : $"Número copiado a {hit.Name}.");
            Cancel();
        }
    }

    private int Owner(int point) => Doc.PiecesInUse.FirstOrDefault(p => p.Edges.Any(e => Doc.FindLine(e.LineId)!.Uses(point)))?.Id ?? throw new ArgumentException("Elige un punto del contorno de una pieza.");

    public override void Cancel() => source = null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var (at, text) in InfoLabels.Of(Doc, InfoShow.Numbers)) Preview.LabelAt(dc, v, at, text);
        if (source is int id && Doc.FindPoint(id) is { } p) Preview.Marker(dc, v, p.Position);
    }
}

/// <summary>Datos en el dibujo («Verify Points», «Line Names», «Types/Labels»): qué se ve escrito. Vale también con las demás herramientas.</summary>
internal sealed class ShowInfoTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Datos en el dibujo")
    {
        OptionTexts = ["Números de punto", "Reglas de escalado", "Número de piquete", "Atributos de los puntos", "Nombres de línea", "Etiquetas de las líneas de dentro"],
    };

    public override bool HasPopup => false;

    public override string Hint => "Datos en el dibujo: marca a la derecha lo que quieres ver escrito; se queda así con las demás herramientas";

    public InfoShow Chosen => Inputs.Options.Select((on, i) => on ? (InfoShow)(1 << i) : InfoShow.None).Aggregate(InfoShow.None, (a, b) => a | b);

    protected override void Click(Vec2 screenPx, Vec2 worldMm) { }

    public override void Cancel() { }
}
