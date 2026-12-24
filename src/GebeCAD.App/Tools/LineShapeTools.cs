using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Paralela desigual (0.30): clic en la línea y, en cada punto, la distancia (escrita o con otro clic). Intro la crea.</summary>
internal sealed class OffsetUnevenTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private int? lineId;
    private int? pending;
    private readonly Dictionary<int, double> offsets = [];

    public override ToolInputs Inputs { get; } = new("Paralela desigual", ("Distancia de este punto (cm, + fuera, − dentro, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "del punto elegido (+ fuera, − dentro)")],
        OptionTexts = ["Llegar hasta las líneas vecinas", "Reemplazar la línea (no copiarla)"],
        ButtonText = "Aplicar",
    };

    public override bool UsesFinish => true;

    public override bool HasPopup => false;

    public override Vec2? Anchor => pending is int id ? Doc.FindPoint(id)?.Position : null;

    public override string Hint => Find(lineId) is null
        ? "Paralela desigual: haz clic en la línea"
        : pending is not null ? "Paralela desigual: haz clic hasta donde va ese punto (o escribe su distancia y pulsa Intro)"
        : offsets.Count < 2 ? "Paralela desigual: haz clic en un punto de la línea para darle su distancia"
        : "Paralela desigual: haz clic en otro punto, o pulsa Intro para crearla · Esc cancela";

    /// <summary>Lo que se separa el punto con el ratón ahí: positivo, hacia fuera.</summary>
    private double Measure(LineEntity line, int pointId, Vec2 mouse)
    {
        var (at, unit) = Way(line, pointId);
        return (mouse - at).Dot(unit.Normalized()) / unit.Length;
    }

    /// <summary>El punto y hacia dónde va por cada milímetro que se separa.</summary>
    private (Vec2 At, Vec2 Unit) Way(LineEntity line, int pointId)
    {
        var k = line.PointIds.ToList().IndexOf(pointId);
        var vertices = Doc.LineVertices(line);
        return (vertices[k], GebeCAD.Core.Geometry.LineGeometry.OffsetVertices(vertices, line.Corners, LineEdits.OutwardSign(Doc, line.Id))[k] - vertices[k]);
    }

    /// <summary>La distancia del punto elegido: la escrita o, si no, la del ratón.</summary>
    private double Given(LineEntity line, int pointId, Vec2 mouse) => EditRun.OptionalMm(Inputs, 0) ?? Measure(line, pointId, mouse);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Find(lineId) is not { } line)
        {
            Cancel();
            lineId = LineUnder(screenPx)?.Id;
            if (lineId is not null) Editor.SelectLine(lineId);
            return;
        }
        if (pending is int waiting && line.Uses(waiting))
        {
            if (Try(() => offsets[waiting] = Given(line, waiting, worldMm)))
            {
                pending = null;
                Inputs.Values[0] = "";
            }
            return;
        }
        if (Editor.HitPoint(screenPx, View) is not { } p || !line.Uses(p.Id))
        {
            Say("Haz clic en uno de los puntos de esa línea.");
            return;
        }
        if (Inputs.IsEmpty(0)) pending = p.Id;
        else Try(() => offsets[p.Id] = EditRun.Mm(Inputs, 0));
    }

    public override void Submit()
    {
        if (Find(lineId) is not { } line)
        {
            Say("Primero haz clic en la línea.");
            return;
        }
        if (pending is int waiting)
        {
            if (Inputs.IsEmpty(0)) Say("Escribe la distancia de ese punto, o haz clic hasta donde va.");
            else if (Try(() => offsets[waiting] = EditRun.Mm(Inputs, 0)))
            {
                pending = null;
                Inputs.Values[0] = "";
            }
            return;
        }
        if (Run(() => Make(Doc, line.Id))) Cancel();
    }

    public override void Finish() => Submit();

    private ICommand Make(PatternDocument doc, int id) =>
        LineEdits.OffsetUneven(doc, id, [.. offsets.Select(o => (o.Key, o.Value))], replace: Inputs.Options[1], extend: Inputs.Options[0]);

    public override void Cancel()
    {
        (lineId, pending) = (null, null);
        offsets.Clear();
    }

    public override double? Live(DataField field) =>
        field == DataField.Dist && pending is int id && Find(lineId) is { } line && line.Uses(id) ? Measure(line, id, Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Find(lineId) is not { } line) return;
        Glow(dc, v, lineId);
        foreach (var (id, mm) in offsets)
            if (Doc.FindPoint(id) is { } p)
            {
                Preview.Pin(dc, v, p.Position);
                Preview.LabelAt(dc, v, p.Position, Cm(mm));
            }
        if (pending is int waiting && Doc.FindPoint(waiting) is { } at)
        {
            Preview.Marker(dc, v, at.Position);
            try
            {
                var distance = Given(line, waiting, Mouse);
                var to = at.Position + Way(line, waiting).Unit * distance;
                Preview.Polyline(dc, v, [at.Position, to], Preview.Pen);
                Preview.LabelAt(dc, v, to, Cm(distance));
            }
            catch (ArgumentException)
            {
            }
        }
        if (offsets.Count >= 2) Ghost(dc, v, $"{line.Id}|{string.Join(",", offsets)}", d => Make(d, line.Id));
    }
}

/// <summary>Empalme (0.30): clic donde empalma, cerca del extremo que se abre, y clic hasta donde se abre.</summary>
internal sealed class BlendTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Open = 0, Ini = 1, Fin = 2;

    private LinePlace? chosen;
    private bool towardEnd;

    public override ToolInputs Inputs { get; } = new("Empalme",
        ("Cuánto se abre el extremo (cm, vacío = con el ratón)", ""),
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "lo que se abre el extremo"), (DataField.Ini, "dónde empalma"), (DataField.Fin, "")],
    };

    private LinePlace? Pivot => chosen is { } place ? Placed(place, Ini, Fin) : null;

    protected override bool AtStart => chosen is null;

    protected override bool IsDrawn => Pivot is { } on && Find(on.LineId) is not null;

    public override Vec2? Anchor => Pivot?.At;

    public override string Hint => Pivot is null
        ? "Empalme: haz clic en la línea donde empalma, cerca del extremo que se abre"
        : Inputs.IsEmpty(Open) ? "Empalme: haz clic hasta donde se abre el extremo (o escribe cuánto) · Esc cancela"
        : "Empalme: haz clic en el lado hacia el que se abre, o pulsa Intro · Esc cancela";

    private double Amount(LinePlace at, Vec2 mouse)
    {
        if (EditRun.OptionalMm(Inputs, Open) is double typed) return typed;
        var line = Doc.FindLine(at.LineId)!;
        var end = Doc.FindPoint(towardEnd ? line.EndPointId : line.StartPointId)!.Position;
        var (a, b) = (end - at.At, mouse - at.At);
        if (a.Length < 0.01 || b.Length < 0.01) return 0;
        return 2 * a.Length * Math.Sin(Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b))) / 2);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Pivot is not { } at || Find(at.LineId) is not { } line)
        {
            chosen = PlaceUnder(screenPx, worldMm, Ini, Fin);
            if (chosen is not { } p) return;
            towardEnd = p.Along > Doc.LineLength(Doc.FindLine(p.LineId)!) / 2;
            Editor.SelectLine(p.LineId);
            return;
        }
        if (Run(() => LineEdits.Blend(Doc, line.Id, Placed(at, Ini, Fin, strict: true).Along, Amount(at, worldMm), worldMm, towardEnd))) Cancel();
    }

    public override void Cancel() => chosen = null;

    public override double? Live(DataField field) => field == DataField.Dist && Pivot is { } at && Find(at.LineId) is not null && Inputs.IsEmpty(Open) ? Amount(at, Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Pivot is not { } at || Find(at.LineId) is not { } line)
        {
            MarkPlace(dc, v, Ini, Fin);
            return;
        }
        Preview.Marker(dc, v, at.At);
        try
        {
            var (amount, mouse) = (Amount(at, Mouse), Mouse);
            Ghost(dc, v, $"{at}|{mouse}", d => LineEdits.Blend(d, line.Id, at.Along, amount, mouse, towardEnd));
            Preview.LabelAt(dc, v, mouse, Cm(amount));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Suavizar y Aplanar (0.30): clic en la línea; dos chinchetas marcan el tramo; Aplicar o Intro.</summary>
internal sealed class RangeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool flatten) : StepTool(editor, view, report, note)
{
    private const int Ini = 0, Fin = 1;

    private int? lineId;

    /// <summary>De la primera chincheta al inicio de la línea y de la segunda al final.</summary>
    private double first, last;
    private ToolInputs? inputs;

    private string Name => flatten ? "Aplanar" : "Suavizar";

    public override ToolInputs Inputs => inputs ??= new(Name, ("Ini (cm, vacío = con el ratón)", ""), ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Ini, "dónde empieza el tramo"), (DataField.Fin, "dónde acaba")],
        OptionTexts = flatten ? ["Quitar también los piquetes del tramo"] : [],
        ButtonText = "Aplicar",
    };

    public override bool UsesFinish => true;

    public override bool HasPopup => false;

    public override string Hint => Find(lineId) is null
        ? $"{Name}: haz clic en la línea"
        : $"{Name}: Intro o Aplicar. Para hacerlo solo en un tramo, haz clic en la línea y acerca las chinchetas · Esc cancela";

    private (double From, double To) Range(LineEntity line) =>
        (EditRun.OptionalMm(Inputs, Ini) ?? first, Doc.LineLength(line) - (EditRun.OptionalMm(Inputs, Fin) ?? last));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } hit) return;
        if (Find(lineId) is not { } line || hit.Id != line.Id)
        {
            (lineId, first, last) = (hit.Id, 0, 0);
            Editor.SelectLine(hit.Id);
            return;
        }
        var length = Doc.LineLength(line);
        var along = Polyline.Closest(Doc.LinePolyline(line), worldMm).Along;
        var (from, to) = (first, length - last);
        if (!Try(() => (from, to) = Range(line))) return;
        if (Math.Abs(along - from) <= Math.Abs(along - to)) (first, Inputs.Values[Ini]) = (along, "");
        else (last, Inputs.Values[Fin]) = (length - along, "");
    }

    private ICommand Make(PatternDocument doc, int id, (double From, double To) range) => flatten
        ? LineEdits.Flatten(doc, id, range.From, range.To, Inputs.Option)
        : LineEdits.Smooth(doc, id, range.From, range.To);

    public override void Submit()
    {
        if (Find(lineId) is not { } line)
        {
            Say("Primero haz clic en la línea.");
            return;
        }
        if (!Run(() => Make(Doc, line.Id, Range(line)))) return;
        // Suavizar se puede repetir sobre la misma línea; aplanar, no.
        if (flatten) lineId = null;
        else Tell("Hecho. Si hace falta, pulsa Intro otra vez para alisarla más.");
    }

    public override void Finish() => Submit();

    public override void Cancel() => lineId = null;

    public override double? Live(DataField field) => Find(lineId) is null ? null : field == DataField.Ini ? first : field == DataField.Fin ? last : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Find(lineId) is not { } line) return;
        Glow(dc, v, lineId);
        try
        {
            var range = Range(line);
            var poly = Doc.LinePolyline(line);
            Ghost(dc, v, $"{line.Id}|{range}", d => Make(d, line.Id, range));
            Preview.Pin(dc, v, Polyline.AtDistance(poly, range.From).Point);
            Preview.Pin(dc, v, Polyline.AtDistance(poly, range.To).Point);
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Redondear esquina (0.30): clic en la esquina y clic (o el radio escrito) para el tamaño del arco.</summary>
internal sealed class RoundCornerTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private int? firstLine;
    private int? secondLine;
    private int? corner;

    public override ToolInputs Inputs { get; } = new("Redondear esquina", ("Radio (cm, vacío = con el ratón)", "")) { Map = [(DataField.Dist, "radio")] };

    protected override bool IsDrawn => Anchor is not null;

    public override Vec2? Anchor => corner is int id ? Doc.FindPoint(id)?.Position : null;

    public override string Hint => corner is not null
        ? "Redondear esquina: haz clic para darle el tamaño (o escribe el radio) · Esc cancela"
        : firstLine is not null ? "Redondear esquina: haz clic en la otra línea de la esquina (Esc cancela)"
        : "Redondear esquina: haz clic en la esquina, o en las dos líneas que la forman";

    private double Radius(Vec2 mouse) => EditRun.OptionalMm(Inputs, 0) ?? Anchor!.Value.DistanceTo(mouse);

    private ICommand Make(PatternDocument doc, double radius) => firstLine is int a && secondLine is int b
        ? LineEdits.RoundCorner(doc, a, b, radius) : LineEdits.RoundCorner(doc, corner!.Value, radius);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (corner is int c && Doc.FindPoint(c) is null) Cancel();
        var fresh = corner is null;
        if (corner is null)
        {
            if (firstLine is null && Editor.HitPoint(screenPx, View) is { } p) corner = p.Id;
            else if (LineUnder(screenPx) is not { } line) return;
            else if (Find(firstLine) is not { } first)
            {
                firstLine = line.Id;
                Editor.SelectLine(line.Id);
            }
            else
            {
                int[] shared = [.. new[] { first.StartPointId, first.EndPointId }.Intersect([line.StartPointId, line.EndPointId])];
                if (line.Id == first.Id || shared.Length == 0)
                {
                    Say("Haz clic en la línea que forma esquina con la primera.");
                    return;
                }
                (secondLine, corner) = (line.Id, shared[0]);
            }
            // Con el radio escrito no hace falta otro clic.
            if (corner is null || Inputs.IsEmpty(0)) return;
        }
        if (Run(() => Make(Doc, Radius(worldMm)))) Cancel();
        else if (fresh) Cancel();
    }

    public override void Cancel() => (firstLine, secondLine, corner) = (null, null, null);

    public override double? Live(DataField field) => field == DataField.Dist && Anchor is { } a && Inputs.IsEmpty(0) ? a.DistanceTo(Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, firstLine);
        Glow(dc, v, secondLine);
        if (Anchor is not { } at)
        {
            var over = firstLine is null ? Editor.HitPoint(MouseScreen, v) : null;
            if (over is { } p) Preview.Marker(dc, v, p.Position);
            if (Inputs.IsEmpty(0)) return;
            // Con el radio escrito, el clic siguiente ya la redondea: se ve antes de hacerlo (0.53).
            var second = firstLine is null ? null : Editor.HitLine(MouseScreen, v);
            if (over is null && (second is null || second.Id == firstLine)) return;
            try
            {
                var typed = EditRun.OptionalMm(Inputs, 0)!.Value;
                Ghost(dc, v, $"{over?.Id}|{firstLine}|{second?.Id}|{typed:0.##}",
                    d => over is { } point ? LineEdits.RoundCorner(d, point.Id, typed) : LineEdits.RoundCorner(d, firstLine!.Value, second!.Id, typed));
            }
            catch (ArgumentException)
            {
            }
            return;
        }
        Preview.Marker(dc, v, at);
        try
        {
            var radius = Radius(Mouse);
            Ghost(dc, v, $"{corner}|{firstLine}|{radius:0.##}", d => Make(d, radius));
            Preview.LabelAt(dc, v, Mouse, $"radio {Cm(radius)}");
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Recortar línea (0.30): clic en el trozo que se queda.</summary>
internal sealed class ClipLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Recortar línea") { OptionTexts = ["Todas las de la pieza de una vez"] };

    public override bool HasPopup => false;

    public override string Hint => Inputs.Option ? "Recortar línea: haz clic en la pieza; se recorta todo lo de dentro que se sale de ella"
        : "Recortar línea: haz clic en el trozo de la línea que se queda; lo que sale de la pieza se quita";

    /// <summary>La pieza de la línea o del sitio bajo el ratón.</summary>
    private PieceEntity? PieceUnder(Vec2 screenPx, Vec2 worldMm) =>
        Editor.HitLine(screenPx, View) is { } line && Doc.PiecesInUse.FirstOrDefault(p => p.UsesInternal(line.Id) || p.UsesLine(line.Id)) is { } piece ? piece : Doc.PieceAt(worldMm);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Inputs.Option)
        {
            if (PieceUnder(screenPx, worldMm) is { } piece) Run(() => ContourSwap.ClipAll(Doc, piece.Id));
            else Say("Haz clic en una pieza.");
            return;
        }
        if (LineUnder(screenPx) is { } line) Run(() => ContourSwap.Clip(Doc, line.Id, worldMm));
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Inputs.Option)
        {
            if (PieceUnder(MouseScreen, Mouse) is { } piece) Ghost(dc, v, $"todas|{piece.Id}", d => ContourSwap.ClipAll(d, piece.Id));
            return;
        }
        if (Editor.HitLine(MouseScreen, v) is not { } line) return;
        var at = Mouse;
        Ghost(dc, v, $"{line.Id}|{at}", d => ContourSwap.Clip(d, line.Id, at));
    }
}

/// <summary>Cambiar contorno (0.30, reemplazar o intercambiar): clic en las líneas de dentro y clic en el contorno que sustituyen.</summary>
internal sealed class ReplaceLineTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private readonly List<int> picked = [];

    public override ToolInputs Inputs { get; } = new("Cambiar contorno", ("Qué se hace con la línea vieja", "0"))
    {
        Choices = [(0, () => ["Se borra (reemplazar)", "Se queda dentro (intercambiar)"])],
    };

    public override bool HasPopup => false;

    public override string Hint => picked.Count == 0
        ? "Cambiar contorno: haz clic en la línea de dentro que será el contorno"
        : "Cambiar contorno: haz clic en el lado del contorno que se cambia (o en otra línea de dentro que siga) · Esc cancela";

    private (PieceEntity Piece, LineEntity Line)? Edge(Vec2 screenPx, Vec2 worldMm) =>
        Editor.HitLine(screenPx, View) is { } line && Doc.PiecesInUse.FirstOrDefault(p => p.UsesLine(line.Id)) is { } piece ? (piece, line)
            : Editor.HitPieceEdge(screenPx, worldMm, View);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        picked.RemoveAll(id => Doc.FindLine(id) is null);
        if (Edge(screenPx, worldMm) is { } edge)
        {
            if (picked.Count == 0) Say("Esa línea ya es del contorno: haz clic antes en la de dentro.");
            else if (Run(() => ContourSwap.Replace(Doc, edge.Piece.Id, [.. picked], worldMm, Inputs.Choice(0) == 1)))
            {
                Cancel();
                Editor.SelectPiece(edge.Piece.Id);
            }
            return;
        }
        if (LineUnder(screenPx) is not { } line) return;
        if (picked.Count > 0 && picked[^1] == line.Id) picked.RemoveAt(picked.Count - 1);
        else if (picked.Contains(line.Id)) Say("Esa línea ya está elegida.");
        else picked.Add(line.Id);
    }

    public override void Cancel() => picked.Clear();

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var id in picked) Glow(dc, v, id);
        if (picked.Count == 0 || Edge(MouseScreen, Mouse) is not { } edge) return;
        var (ids, at) = (picked.ToArray(), Mouse);
        Ghost(dc, v, $"{string.Join(",", ids)}|{at}", d => ContourSwap.Replace(d, edge.Piece.Id, ids, at, Inputs.Choice(0) == 1));
    }
}

/// <summary>Dibuja los nombres que tienen las líneas.</summary>
internal static class LineNameTags
{
    public static void Draw(DrawingContext dc, ViewTransform v, PatternDocument doc)
    {
        foreach (var line in doc.Lines)
            if (line.Name is { } name)
            {
                var poly = doc.LinePolyline(line);
                Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) / 2).Point, name);
            }
    }
}

/// <summary>Nombre de línea (0.30): se escribe y se hace clic en la línea. Mayús+clic lo quita.</summary>
internal sealed class LineNameTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Nombre de línea", ("Nombre (hasta 10 letras)", "")) { TextFields = [0], ButtonText = "Aplicar" };

    public override bool HasPopup => false;

    public override string Hint => Inputs.IsEmpty(0)
        ? "Nombre de línea: escribe el nombre a la derecha y haz clic en la línea · Mayús+clic en una la deja sin nombre"
        : $"Nombre de línea: haz clic en la línea que se llama «{Inputs.Values[0].Trim()}» · Mayús+clic en una la deja sin nombre";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        Editor.SelectLine(line.Id);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Run(() => LineNames.Set(Doc, line.Id, null));
        else if (!Inputs.IsEmpty(0)) Run(() => LineNames.Set(Doc, line.Id, Inputs.Values[0]));
        else if (line.Name is { } name)
        {
            // Para cambiarlo: el nombre pasa al recuadro.
            Inputs.Values[0] = name;
            Tell("Cambia el nombre a la derecha y pulsa Intro.");
        }
        else Say("Escribe antes el nombre a la derecha.");
    }

    public override void Submit()
    {
        if (Editor.SelectedLine is { } line && !Inputs.IsEmpty(0)) Run(() => LineNames.Set(Doc, line.Id, Inputs.Values[0]));
        else Say(Inputs.IsEmpty(0) ? "Escribe el nombre." : "Haz clic en la línea que se llama así.");
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v) => LineNameTags.Draw(dc, v, Doc);
}

/// <summary>Copiar nombres de línea (0.30): de una línea a otra, o de todo el contorno de una pieza al de otra.</summary>
internal sealed class CopyLineNamesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private int? source;
    private int? sourcePiece;

    public override ToolInputs Inputs { get; } = new("Copiar nombres") { OptionTexts = ["Los de todo el contorno de la pieza"] };

    public override bool HasPopup => false;

    private bool Whole => Inputs.Option;

    public override string Hint => (Whole, Find(source) is null) switch
    {
        (false, true) => "Copiar nombres: haz clic en la línea que tiene el nombre",
        (false, false) => "Copiar nombres: haz clic en la línea que lo recibe (Esc cancela)",
        (true, true) => "Copiar nombres: haz clic en una línea del contorno de la pieza que tiene los nombres",
        _ => "Copiar nombres: haz clic en la línea que le corresponde en la otra pieza (Esc cancela)",
    };

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        var piece = Doc.PiecesInUse.FirstOrDefault(p => p.UsesLine(line.Id));
        if (Whole && piece is null)
        {
            Say("Haz clic en el contorno de una pieza.");
            return;
        }
        if (Find(source) is not { } from || (Whole && sourcePiece is null))
        {
            if (!Whole && line.Name is null)
            {
                Say("Esa línea no tiene nombre que copiar.");
                return;
            }
            (source, sourcePiece) = (line.Id, piece?.Id);
            return;
        }
        if (Run(() => Whole ? LineNames.CopyContour(Doc, sourcePiece!.Value, from.Id, piece!.Id, line.Id) : LineNames.Copy(Doc, from.Id, line.Id))) Cancel();
    }

    public override void Cancel() => (source, sourcePiece) = (null, null);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, source);
        LineNameTags.Draw(dc, v, Doc);
    }
}
