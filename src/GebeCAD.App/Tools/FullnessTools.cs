using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Cortar y abrir (0.33: «Parallel», «Tapered» y «Variable Fullness», y «Slash n Spread» con varias piezas): dos clics en el borde por
/// donde se corta y cuánto se abre, escrito o con el ratón.
/// </summary>
internal sealed class SlashTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Way = 0, Open = 1, Second = 2, Angle = 3, Ini = 4, Fin = 5;
    private const int Several = 0, Stack = 1, AskHold = 2, Both = 3;
    private const int Parallel = 0, Taper = 1, Variable = 2;

    private readonly List<(Vec2 From, Vec2 To)> cuts = [];
    private int? pieceId;
    private Vec2? first;
    private Vec2? hold;
    private bool cutsDone;

    /// <summary>En «distinto en cada punta» con el ratón: lo que ya se ha dado en la primera.</summary>
    private double? startByMouse;

    public override ToolInputs Inputs { get; } = new("Cortar y abrir",
        ("Cómo se abre", "0"),
        ("Se abre (cm, vacío = con el ratón)", ""),
        ("En la segunda punta (cm, solo si es distinta; vacío = con el ratón)", ""),
        ("Se abre en grados (°, vacío = con el ratón)", ""),
        ("Ini: sitio en la línea (cm, vacío = con el ratón)", ""),
        ("Fin: sitio en la línea (cm, vacío = con el ratón)", ""))
    {
        Map = [null, (DataField.Dist, "lo que se abre"), null, (DataField.Ang, "lo que se abre, en grados"), (DataField.Ini, "por dónde se corta"), (DataField.Fin, "")],
        Choices = [(Way, () => ["Paralela: igual en las dos puntas", "Cónica: gira en el primer clic", "Variable: distinta en cada punta"])],
        OptionTexts = ["Varios cortes (Intro para terminar)", "Varias piezas a la vez: todas las que cruce el corte", "Elegir la parte que no se mueve", "A los dos lados por igual"],
        ButtonText = "Aplicar",
        ShowIf = [(Second, x => x.Choice(Way) == Variable), (Angle, x => x.Choice(Way) != Parallel)],
        MoreOptions = [Stack, AskHold, Both],
    };

    private int Mode => Inputs.Choice(Way);

    public override bool UsesFinish => Inputs.Options[Several];

    protected override bool AtStart => cuts.Count == 0 && first is null;

    private bool NeedCut => !cutsDone;
    private bool NeedHold => cutsDone && Inputs.Options[AskHold] && hold is null;

    /// <summary>¿Está escrito todo lo que se abre?</summary>
    private bool Typed2 => Mode switch
    {
        Variable => !Inputs.IsEmpty(Open) && (!Inputs.IsEmpty(Second) || !Inputs.IsEmpty(Angle)),
        Taper => !Inputs.IsEmpty(Open) || !Inputs.IsEmpty(Angle),
        _ => !Inputs.IsEmpty(Open),
    };

    public override string Hint =>
        NeedCut && first is null && cuts.Count == 0 ? Mode == Taper
            ? "Cortar y abrir: haz clic en el borde, en la punta que no se abre (ahí gira)"
            : "Cortar y abrir: haz clic en el borde, donde empieza el corte"
        : NeedCut && first is not null ? "Cortar y abrir: haz clic en el otro borde, hasta donde se corta (Esc cancela)"
        : NeedCut ? "Cortar y abrir: otro corte, o Intro para terminar (Esc cancela)"
        : NeedHold ? "Cortar y abrir: haz clic en la parte que no se mueve"
        : Mode == Variable && startByMouse is null && Inputs.IsEmpty(Open) ? "Cortar y abrir: aleja el ratón del corte y haz clic para la primera punta"
        : "Cortar y abrir: aleja el ratón del corte y haz clic para dar lo que se abre (o escríbelo)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (pieceId is int id && Doc.FindPiece(id) is null) Cancel();
        if (NeedCut)
        {
            if (PlaceAt(screenPx, worldMm) is not { } at) return;
            Inputs.Values[Ini] = Inputs.Values[Fin] = "";
            if (first is null)
            {
                first = at;
                return;
            }
            var cut = (first.Value, at);
            if (!Try(() => Check([.. cuts, cut]))) return;
            cuts.Add(cut);
            first = null;
            if (!Inputs.Options[Several]) CutsReady();
            return;
        }
        if (NeedHold)
        {
            hold = worldMm;
            if (Typed2) Apply(worldMm);
            return;
        }
        if (Mode == Variable && startByMouse is null && Inputs.IsEmpty(Open))
        {
            startByMouse = ByMouse(worldMm);
            return;
        }
        Apply(worldMm);
    }

    private Vec2? PlaceAt(Vec2 screenPx, Vec2 worldMm)
    {
        var edge = Editor.HitPieceEdge(screenPx, worldMm, View);
        if (Inputs.Options[Stack] && edge is null) return Cursor; // con varias piezas, el corte puede empezar fuera de ellas
        if (edge is not { } e || (pieceId is int only && e.Piece.Id != only && !Inputs.Options[Stack]))
        {
            Say(pieceId is null ? "Haz clic en el borde de una pieza." : "Haz clic en el borde de la misma pieza.");
            return null;
        }
        LinePlace? place = null;
        if (!Try(() => place = PlaceOn(e.Line, screenPx, worldMm, Ini, Fin))) return null;
        if (pieceId is null)
        {
            pieceId = e.Piece.Id;
            Editor.SelectPiece(e.Piece.Id);
        }
        return place!.Value.At;
    }

    private void CutsReady()
    {
        cutsDone = true;
        if (!NeedHold && Typed2) Apply(Mouse);
    }

    public override void Submit()
    {
        if (NeedCut) Finish();
        else if (NeedHold) Say("Haz clic en la parte que no se mueve.");
        else if (Typed2) Apply(Mouse);
        else Say("Escribe cuánto se abre, o haz clic alejando el ratón del corte.");
    }

    public override void Finish()
    {
        if (cuts.Count == 0) Say("Marca por dónde se corta: dos puntos del borde.");
        else CutsReady();
    }

    private IReadOnlyList<int> Pieces(PatternDocument doc, IReadOnlyList<(Vec2 From, Vec2 To)> list)
    {
        if (!Inputs.Options[Stack]) return pieceId is int id ? [id] : [];
        // Primero la del primer clic: su hilo dice qué parte se queda si no se elige.
        return [.. doc.PiecesInUse.Where(p =>
        {
            var sew = doc.PieceSewLine(p);
            return list.Any(c => Polyline.Intersections([c.From, c.To], [.. sew, sew[0]]).Count > 0);
        }).OrderBy(p => p.Id == pieceId ? 0 : 1).Select(p => p.Id)];
    }

    private void Check(IReadOnlyList<(Vec2, Vec2)> list)
    {
        var copy = Doc.CloneForPreview();
        Fullness.Slash(copy, Pieces(copy, list), list, 1, 1, null, false).Do(copy);
    }

    /// <summary>Lo que se abre según el ratón: lo que se aleja del último corte.</summary>
    private double ByMouse(Vec2 at)
    {
        var (from, to) = cuts[^1];
        return Math.Abs((to - from).Normalized().Cross(at - from));
    }

    private (double Start, double End) Amounts(Vec2 mouse)
    {
        var length = cuts[^1].From.DistanceTo(cuts[^1].To);
        double? angle = Inputs.IsEmpty(Angle) ? null : 2 * length * Math.Sin(EditRun.Number(Inputs, Angle) * Math.PI / 360);
        var open = EditRun.OptionalMm(Inputs, Open);
        if (Mode == Parallel) return (open ?? ByMouse(mouse), open ?? ByMouse(mouse));
        if (Mode == Taper) return (0, open ?? angle ?? ByMouse(mouse));
        var start = open ?? startByMouse ?? ByMouse(mouse);
        return (start, EditRun.OptionalMm(Inputs, Second) ?? (angle is double a ? start + a : open is null && startByMouse is null ? start : ByMouse(mouse)));
    }

    private ICommand Make(PatternDocument doc, Vec2 mouse)
    {
        var (start, end) = Amounts(mouse);
        return Fullness.Slash(doc, Pieces(doc, cuts), cuts, start, end, hold, Inputs.Options[Both]);
    }

    private void Apply(Vec2 mouse)
    {
        if (!Run(() => Make(Doc, mouse)))
        {
            // Con todo escrito no hay otro clic que dar: se vuelve a marcar el corte.
            if (Typed2) Cancel();
            return;
        }
        if (pieceId is int id) Editor.SelectPiece(id);
        Cancel();
    }

    public override void Cancel()
    {
        cuts.Clear();
        (pieceId, first, hold, startByMouse, cutsDone) = (null, null, null, null, false);
        Previews.Clear();
    }

    public override double? Live(DataField field) =>
        field == DataField.Dist && cutsDone && !NeedHold ? ByMouse(Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var (from, to) in cuts) Preview.Polyline(dc, v, [from, to], Preview.Highlight);
        if (NeedCut)
        {
            if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not null) MarkPlace(dc, v, Ini, Fin);
            if (first is { } f)
            {
                Preview.Marker(dc, v, f);
                Preview.Polyline(dc, v, [f, Cursor], Preview.Pen);
            }
            return;
        }
        if (NeedHold && !Typed2) return;
        var mouse = Mouse;
        var still = NeedHold ? Mouse : hold;
        Ghost(dc, v, $"{string.Join(";", cuts)}|{still}|{(Typed2 ? default : mouse)}|{startByMouse}", d =>
        {
            var (start, end) = Amounts(mouse);
            return Fullness.Slash(d, Pieces(d, cuts), cuts, start, end, still, Inputs.Options[Both]);
        });
        if (!Typed2) Preview.LabelAt(dc, v, Mouse, $"Se abre {Cm(ByMouse(Mouse))}");
    }
}

/// <summary>
/// Holgura en línea (0.33: «Fullness» y «1 Point Fullness»): clic en la línea que cambia, en la de enfrente (o en una de dentro, 0.54) y en la que no se mueve. Lo que
/// se añade se reparte por igual a lo largo de la línea.
/// </summary>
internal sealed class FullnessTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Amount = 0, Ini = 1, Fin = 2;

    private int? pieceId;
    private LinePlace? line;
    private LinePlace? toward;

    public override ToolInputs Inputs { get; } = new("Holgura en línea",
        ("Se añade (cm, negativo para quitar)", ""),
        ("Ini: desde dónde (cm, vacío = con el ratón)", ""),
        ("Fin: desde dónde (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "lo que se añade"), (DataField.Ini, "desde dónde, si no es entera"), (DataField.Fin, "")],
        OptionTexts = ["Solo desde un punto: el del clic, hasta el final de la línea"],
        ShowIf = [(Ini, x => x.Options[0]), (Fin, x => x.Options[0])],
    };

    private bool OnePoint => Inputs.Option;

    public override string Hint => line is null
        ? OnePoint ? "Holgura en línea: haz clic en la línea, en el punto desde el que cambia" : "Holgura en línea: haz clic en la línea del contorno que se alarga o se acorta"
        : toward is null
            ? OnePoint ? "Holgura en línea: haz clic en la línea de enfrente, o en una de dentro, en el punto hasta donde se cortaría" : "Holgura en línea: haz clic en la línea de enfrente, o en una de dentro: de ella para allá no cambia nada"
            : "Holgura en línea: haz clic en el lado que no se mueve (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (pieceId is int id && Doc.FindPiece(id) is null) Cancel();
        if (line is not null && toward is null && pieceId is int own && InnerUnder(screenPx, own) is { } inner)
        {
            LinePlace? spot = null;
            if (!Try(() => spot = PlaceOn(inner, screenPx, worldMm, Ini, Fin))) return;
            toward = spot;
            if (OnePoint) Inputs.Values[Ini] = Inputs.Values[Fin] = "";
            return;
        }
        if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } edge || (pieceId is int only && edge.Piece.Id != only))
        {
            Say(pieceId is null ? "Haz clic en el borde de una pieza." : "Haz clic en el borde de la misma pieza.");
            return;
        }
        if (line is null || toward is null)
        {
            if (line?.LineId == edge.Line.Id)
            {
                Say("Esa es la línea que cambia: haz clic en la de enfrente.");
                return;
            }
            LinePlace? place = null;
            if (!Try(() => place = PlaceOn(edge.Line, screenPx, worldMm, Ini, Fin))) return;
            if (line is null) line = place;
            else toward = place;
            pieceId = edge.Piece.Id;
            if (OnePoint) Inputs.Values[Ini] = Inputs.Values[Fin] = "";
            Editor.SelectPiece(edge.Piece.Id);
            return;
        }
        if (Inputs.IsEmpty(Amount))
        {
            Say("Escribe cuánto se añade (cm; negativo para quitar) y haz clic en el lado que no se mueve.");
            return;
        }
        if (!Run(() => Make(Doc, edge.Line.Id))) return;
        Editor.SelectPiece(edge.Piece.Id);
        Cancel();
    }

    /// <summary>La línea de dentro de la pieza que hay bajo el ratón (0.54).</summary>
    private LineEntity? InnerUnder(Vec2 screenPx, int piece) => Editor.HitLine(screenPx, View) is { } l && Doc.FindPiece(piece)?.UsesInternal(l.Id) == true ? l : null;

    private ICommand Make(PatternDocument doc, int holdLine) =>
        Fullness.Along(doc, pieceId!.Value, line!.Value.LineId, toward!.Value.LineId, holdLine, EditRun.Mm(Inputs, Amount),
            OnePoint ? line.Value.At : null, OnePoint ? toward.Value.At : null);

    public override void Cancel()
    {
        (pieceId, line, toward) = (null, null, null);
        Previews.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        Glow(dc, v, line?.LineId);
        Glow(dc, v, toward?.LineId);
        if (OnePoint)
        {
            if (line is { } l) Preview.Marker(dc, v, l.At);
            if (toward is { } t) Preview.Marker(dc, v, t.At);
            if (toward is null && Editor.HitPieceEdge(MouseScreen, Mouse, v) is not null) MarkPlace(dc, v, Ini, Fin);
        }
        if (line is not null && toward is null) Glow(dc, v, InnerUnder(MouseScreen, pieceId!.Value)?.Id);
        if (line is null || toward is null || Inputs.IsEmpty(Amount)) return;
        if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is { } side && side.Piece.Id == pieceId && side.Line.Id != line.Value.LineId && side.Line.Id != toward.Value.LineId)
            Ghost(dc, v, $"{line}|{toward}|{side.Line.Id}", d => Make(d, side.Line.Id));
    }
}
