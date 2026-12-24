using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Pliegue: clic en el borde por donde entra y clic en el borde opuesto (de borde a borde, o cosido si se escribe) o
/// dentro de la pieza (hasta un punto). Empezando dentro de la pieza, es un pliegue flotante (solo se marca). Empezando en una
/// línea de dentro (0.33), el pliegue va por ella y el segundo clic dice hacia qué lado se abre. Pueden hacerse varios iguales.
/// </summary>
internal sealed class PleatTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private (int PieceId, Vec2 At, bool OnEdge)? first;
    private Vec2 cursor;

    /// <summary>Línea de dentro elegida como doblez, y por dónde cruza la pieza.</summary>
    private (int LineId, Vec2 To)? fold;

    private readonly PreviewCache previews = new();
    private const int Count = 3, Spacing = 4, Ini = 5, Fin = 6, OtherSide = 4;

    public ToolInputs Inputs { get; } = new("Pliegue",
        ("Profundidad (cm)", ""),
        ("Profundidad al otro extremo (cm, vacío = igual)", ""),
        ("Cosido desde el borde (cm, vacío = no va cosido)", ""),
        ("Número de pliegues (vacío = 1)", ""),
        ("Distancia entre pliegues (cm)", ""),
        ("Ini: por dónde entra (cm, vacío = con el ratón)", ""),
        ("Fin: por dónde entra (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "profundidad"), null, null, null, null, (DataField.Ini, "por dónde entra"), (DataField.Fin, "")],
        OptionTexts = ["Hueco (tabla hacia fuera)", "Encontrado (tabla hacia dentro)", "Solo marcar (no añade tela)", "Planchar hacia el otro lado", "Abrir la pieza (y poner los demás) hacia el otro lado"],
        ShowIf = [(Spacing, x => int.TryParse(x.Values[Count].Trim(), out var n) && n > 1)],
        More = [1],
        MoreOptions = [3, OtherSide],
    };

    public string Hint => first is null
        ? "Pliegue: haz clic en el borde por donde entra, o en una línea de dentro (o dentro de la pieza: pliegue flotante)"
        : fold is not null ? "Pliegue: haz clic hacia el lado al que se abre la pieza (Esc cancela)"
        : Inputs.IsEmpty(0)
            ? "Pliegue: falta la profundidad. Escríbela en el panel y haz clic en el borde opuesto (Esc cancela)"
            : "Pliegue: haz clic en el borde opuesto, o dentro de la pieza donde termina (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (first is not { } a)
        {
            if (editor.HitPieceEdge(screenPx, worldMm, view()) is { } hit)
            {
                try
                {
                    var poly = editor.Document.LinePolyline(hit.Line);
                    var along = EditRun.OptionalMm(Inputs, Ini) ?? Polyline.Length(poly) - EditRun.OptionalMm(Inputs, Fin) ?? Polyline.Closest(poly, worldMm).Along;
                    first = (hit.Piece.Id, Polyline.AtDistance(poly, along).Point, true);
                }
                catch (ArgumentException wrong)
                {
                    report(wrong.Message);
                    return;
                }
            }
            else if (editor.HitLine(screenPx, view()) is { } inner && editor.Document.PiecesInUse.FirstOrDefault(p => p.UsesInternal(inner.Id)) is { } owner)
            {
                try
                {
                    var (enter, exit) = Pleats.AcrossPiece(editor.Document, owner.Id, inner.Id);
                    first = (owner.Id, enter, true);
                    fold = (inner.Id, exit);
                }
                catch (ArgumentException wrong)
                {
                    report(wrong.Message);
                    return;
                }
            }
            else if (editor.Document.PieceAt(worldMm) is { } inside)
                first = (inside.Id, worldMm, false);
            else
            {
                report("Haz clic en el borde de una pieza.");
                return;
            }
            editor.SelectPiece(first.Value.PieceId);
            // #33: que se note que el clic ha valido, y qué falta.
            showResult(Inputs.IsEmpty(0)
                ? "Inicio del pliegue marcado. Falta la profundidad: escríbela en el panel."
                : "Inicio del pliegue marcado. Ahora haz clic en el borde opuesto, o dentro de la pieza donde termina.");
            return;
        }
        if (editor.Document.FindPiece(a.PieceId) is null || (fold is { } chosen && editor.Document.FindLine(chosen.LineId) is null))
        {
            Cancel();
            return;
        }
        if (fold is { } line)
        {
            if (EditRun.Run(editor, () => Make(editor.Document, a, line.To, true, worldMm), report, _ => { }))
            {
                editor.SelectPiece(a.PieceId);
                Cancel();
            }
            return;
        }
        var edge = editor.HitPieceEdge(screenPx, worldMm, view());
        var onEdge = edge is { } e && e.Piece.Id == a.PieceId;
        var to = onEdge ? Polyline.Closest(editor.Document.LinePolyline(edge!.Value.Line), worldMm).Point : worldMm;
        if (EditRun.Run(editor, () => Make(editor.Document, a, to, onEdge, null), report, _ => { }))
        {
            editor.SelectPiece(a.PieceId);
            first = null;
        }
    }

    private ICommand Make(PatternDocument doc, (int PieceId, Vec2 At, bool OnEdge) a, Vec2 to, bool toEdge, Vec2? openSide)
    {
        var count = EditRun.Copies(Inputs, Count);
        var spacing = count > 1 ? EditRun.OptionalMm(Inputs, Spacing) ?? 0 : 0;
        var depth = Inputs.IsEmpty(0) ? double.NaN : EditRun.Mm(Inputs, 0);
        double? depthEnd = Inputs.IsEmpty(1) ? null : EditRun.Mm(Inputs, 1);
        double? sewn = Inputs.IsEmpty(2) ? null : EditRun.Mm(Inputs, 2);
        var kind = Inputs.Options[1] ? PleatKind.Inverted : Inputs.Options[0] ? PleatKind.Box : PleatKind.Knife;
        var reach = !a.OnEdge ? PleatReach.Floating : !toEdge ? PleatReach.ToPoint : sewn is not null ? PleatReach.Sewn : PleatReach.EdgeToEdge;
        if (openSide is null && Inputs.Options[OtherSide] && doc.FindPiece(a.PieceId) is { } piece)
        {
            // El otro lado: el del hilo, que es el que se queda si no se dice nada.
            openSide = (piece.GrainStart + piece.GrainEnd) * 0.5;
        }
        return Pleats.Create(doc, a.PieceId, a.At, to, kind, reach, depth, depthEnd, sewn,
            Inputs.Options[3] ? PleatSide.TowardMoved : PleatSide.TowardFixed, Inputs.Options[2], count, spacing, openSide, fold?.LineId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel()
    {
        (first, fold) = (null, null);
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is not { } a) return;
        if (fold is { } line && editor.Document.FindLine(line.LineId) is not null)
        {
            Preview.Polyline(dc, v, [a.At, line.To], Preview.Highlight);
            var side = cursor;
            var right = (line.To - a.At).Cross(side - a.At) < 0;
            if (Inputs.IsEmpty(0)) Preview.LabelAt(dc, v, cursor, "Escribe la profundidad para ver el pliegue");
            else previews.Draw(dc, v, editor.Document, $"{a}|{line}|{right}|{string.Join("|", Inputs.Values)}|{string.Join("|", Inputs.Options)}", d => Make(d, a, line.To, true, side));
            return;
        }
        // #33: el inicio bien visible (anillo grande con cruz), no un punto que pase desapercibido.
        var s = v.WorldToScreen(a.At);
        dc.DrawEllipse(null, Preview.Highlight, Preview.P(s), 9, 9);
        dc.DrawLine(Preview.Highlight, Preview.P(s + new Vec2(-5, 0)), Preview.P(s + new Vec2(5, 0)));
        dc.DrawLine(Preview.Highlight, Preview.P(s + new Vec2(0, -5)), Preview.P(s + new Vec2(0, 5)));
        Preview.Polyline(dc, v, [a.At, cursor], Preview.Pen);
        var axis = cursor - a.At;
        if (axis.Length < 1) return;
        if (Inputs.IsEmpty(0) || !Inputs.TryGetMm(0, _ => { }, out var depth))
        {
            Preview.LabelAt(dc, v, cursor, "Escribe la profundidad para ver el pliegue");
            return;
        }
        // #36: vista previa en vivo de la tela que se añade y de las líneas que quedarán (doblez, colocación, centro).
        var kind = Inputs.Options[1] ? PleatKind.Inverted : Inputs.Options[0] ? PleatKind.Box : PleatKind.Knife;
        var fabric = Pleats.AddedFabricMm(kind, depth, Inputs.Options[2]);
        if (a.OnEdge && editor.HitPieceEdge(v.WorldToScreen(cursor), cursor, v) is { } opposite)
        {
            // Sobre el otro borde, donde el clic ya lo hace, se enseña la pieza como va a quedar.
            if (Inputs.IsEmpty(Count)) Preview.LabelAt(dc, v, cursor, fabric > 0 ? $"+{Units.Format(fabric)} {Units.Symbol} de tela" : "Solo marcas: no añade tela");
            var to = Polyline.Closest(editor.Document.LinePolyline(opposite.Line), cursor).Point;
            previews.Draw(dc, v, editor.Document, $"{a}|{to}|{string.Join("|", Inputs.Values)}|{string.Join("|", Inputs.Options)}", d => Make(d, a, to, true, null));
            return;
        }
        var unit = new Vec2(-axis.Y, axis.X) * (1 / axis.Length);
        var width = Pleats.Factor(kind) * depth;
        foreach (var f in Pleats.Fractions(kind))
            Preview.Polyline(dc, v, [a.At + unit * (width * f), cursor + unit * (width * f)], f is 0 or 1 ? Preview.Highlight : Preview.Pen);
        Preview.LabelAt(dc, v, cursor, fabric > 0 ? $"+{Units.Format(fabric)} {Units.Symbol} de tela" : "Solo marcas: no añade tela");
    }
}

/// <summary>
/// Fruncido: clic en el borde donde empieza el tramo y clic donde acaba. Mayús+clic en una línea toma de ella la
/// medida final (se copia como número).
/// </summary>
internal sealed class GatherTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private (int PieceId, Vec2 At)? first;
    private int? target;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Fruncido",
        ("Largo a fruncir (cm)", ""),
        ("Medida final (cm, o Mayús+clic en la línea donde se cose)", ""),
        ("Cortes (vacío = uno cada 5 cm)", ""))
    {
        Map = [(DataField.Dist, "largo a fruncir"), null, null],
        OptionTexts = ["En abanico (solo se abre el borde fruncido)", "Líneas de hilván en el margen"],
    };

    public string Hint => first is null
        ? "Fruncido: haz clic en el borde donde empieza el tramo (Mayús+clic en una línea: medida final)"
        : "Fruncido: haz clic donde acaba el tramo (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            if (editor.HitLine(screenPx, view()) is not { } line)
            {
                report("Mayús+clic sobre la línea donde se cose el fruncido.");
                return;
            }
            target = line.Id;
            Inputs.Values[1] = "";
            showResult($"Medida final: {Units.Format(doc.LineLength(line))} {Units.Symbol} (de la línea elegida).");
            return;
        }
        if (first is not { } a)
        {
            if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
            {
                report("Haz clic en el borde de una pieza.");
                return;
            }
            first = (hit.Piece.Id, Polyline.Closest(doc.LinePolyline(hit.Line), worldMm).Point);
            editor.SelectPiece(hit.Piece.Id);
            return;
        }
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } end || end.Piece.Id != a.PieceId)
        {
            report("Haz clic en el borde de la misma pieza.");
            return;
        }
        var at = Polyline.Closest(doc.LinePolyline(end.Line), worldMm).Point;
        ICommand? made = null;
        if (EditRun.Run(editor, () => made = Make(a, at), report, showResult))
        {
            if (made is GebeCAD.Core.Commands.SequenceCommand seq && seq.Steps.OfType<GebeCAD.Core.Commands.ApplyEditCommand>().LastOrDefault()?.Batch?.Note is { } note)
                showResult(note);
            editor.SelectPiece(a.PieceId);
            first = null;
            target = null;
        }
    }

    private ICommand Make((int PieceId, Vec2 At) a, Vec2 end)
    {
        var gathered = Inputs.IsEmpty(0) ? throw new ArgumentException("Escribe el largo a fruncir (cm).") : EditRun.Mm(Inputs, 0);
        double? final = Inputs.IsEmpty(1) ? null : EditRun.Mm(Inputs, 1);
        int? cuts = Inputs.IsEmpty(2) ? null : (int)Math.Round(EditRun.Number(Inputs, 2));
        return Gathers.Create(editor.Document, a.PieceId, a.At, end, gathered, final, final is null ? target : null, cuts, Inputs.Options[0], Inputs.Options[1]);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel()
    {
        first = null;
        target = null;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (target is int t && editor.Document.FindLine(t) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Highlight);
        if (first is not { } a) return;
        Preview.Marker(dc, v, a.At);
        Preview.Marker(dc, v, cursor);
    }
}

/// <summary>
/// Holgura: por cada pieza, clic en su línea de referencia (pecho, cadera…) y clic en su costado (y en el otro si es
/// entera). Escribe la holgura total y pulsa «Aplicar». Con «Solo en un tramo», Mayús+clic marca los dos sitios.
/// </summary>
internal sealed class EaseTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private readonly List<(int PieceId, int? Reference, List<int> Sides)> chosen = [];
    private readonly List<Vec2> spanPoints = [];

    public ToolInputs Inputs { get; } = new("Holgura",
        ("Holgura total de contorno (cm, negativa para quitar)", ""),
        ("% de la primera pieza (vacío = a partes iguales)", ""))
    {
        Map = [(DataField.Dist, "holgura total"), null],
        OptionTexts =
        [
            "Igual en todo el costado (sin degradado)", "Solo en un tramo del costado (Mayús+clic en los dos sitios)",
            "Pieza entera: toda la holgura en el único costado elegido",
        ],
        ButtonText = "Aplicar",
    };

    public string Hint
    {
        get
        {
            if (chosen.Count == 0) return "Holgura: haz clic en la línea de referencia de una pieza (pecho, cadera…) o directamente en su costado";
            var summary = Summary();
            return chosen[^1].Sides.Count == 0
                ? $"Holgura: haz clic en el costado de «{Name(chosen[^1].PieceId)}» · {summary}"
                : $"Holgura: otra pieza, otro costado, o «Aplicar» · {summary}";
        }
    }

    private string Name(int pieceId) => editor.Document.FindPiece(pieceId)?.Name ?? "?";

    /// <summary>«Delantero: +2,0 cm en costado (medio patrón) · Espalda: …», o lo que falta para calcularlo.</summary>
    private string Summary()
    {
        if (Inputs.IsEmpty(0) || !Inputs.TryGetMm(0, _ => { }, out var total)) return "escribe la holgura total";
        if (Math.Abs(total) < 1e-9) return "escribe una holgura distinta de 0";
        try
        {
            var shares = Ease.Plan(Pieces(), total);
            return string.Join(" · ", shares.Select((s, i) =>
            {
                var piece = editor.Document.FindPiece(s.PieceId)!;
                var one = chosen[i].Sides.Count > 0 && Ease.IsHalfPattern(editor.Document, piece, chosen[i].Sides);
                var where = !one ? "en cada costado" : Inputs.Options[2] ? "en este costado (toda la holgura)" : "en este costado (50 % por medio patrón)";
                return $"{piece.Name}: se aplicarán {(s.PerSideMm >= 0 ? "+" : "")}{Units.Format(s.PerSideMm)} {Units.Symbol} {where}";
            }));
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
    }

    private List<EasePiece> Pieces()
    {
        double? firstPercent = Inputs.IsEmpty(1) ? null : EditRun.Number(Inputs, 1);
        return chosen.Select((c, i) => new EasePiece(c.PieceId, c.Reference, c.Sides, i == 0 ? firstPercent : null, null, Inputs.Options[2])).ToList();
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            if (spanPoints.Count >= 2) spanPoints.Clear();
            spanPoints.Add(worldMm);
            return;
        }
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is { } edge)
        {
            var at = chosen.FindLastIndex(c => c.PieceId == edge.Piece.Id);
            if (at < 0)
            {
                // Sin línea de referencia: vale para «igual en todo el costado» y «solo en un tramo».
                chosen.Add((edge.Piece.Id, null, [edge.Line.Id]));
                editor.SelectPiece(edge.Piece.Id);
                return;
            }
            if (!chosen[at].Sides.Contains(edge.Line.Id)) chosen[at].Sides.Add(edge.Line.Id);
            return;
        }
        if (editor.HitLine(screenPx, view()) is { } line && doc.PieceAt(worldMm) is { } piece)
        {
            chosen.RemoveAll(c => c.PieceId == piece.Id);
            chosen.Add((piece.Id, line.Id, []));
            editor.SelectPiece(piece.Id);
            return;
        }
        report("Haz clic en la línea de referencia (dentro de una pieza) o en un costado.");
    }

    public void Submit()
    {
        if (chosen.Count == 0 || chosen.Any(c => c.Sides.Count == 0))
        {
            report("A cada pieza le falta su costado.");
            return;
        }
        var mode = Inputs.Options[1] ? EaseMode.Span : Inputs.Options[0] ? EaseMode.Uniform : EaseMode.Gradual;
        (Vec2, Vec2)? span = spanPoints.Count == 2 ? (spanPoints[0], spanPoints[1]) : null;
        var summary = Summary();
        if (EditRun.Run(editor, () =>
        {
            var total = Inputs.IsEmpty(0) ? throw new ArgumentException("Escribe la holgura total (cm).") : EditRun.Mm(Inputs, 0);
            return Ease.Apply(editor.Document, Pieces(), total, mode, span);
        }, report, _ => { }))
        {
            showResult("Holgura aplicada: " + summary);
            Cancel();
        }
    }

    public void Cancel()
    {
        chosen.Clear();
        spanPoints.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        var doc = editor.Document;
        foreach (var (_, reference, sides) in chosen)
            foreach (var id in reference is int r ? sides.Append(r) : sides)
                if (doc.FindLine(id) is { } line) Preview.Polyline(dc, v, doc.LinePolyline(line), Preview.Highlight);
        foreach (var p in spanPoints) Preview.Marker(dc, v, p);
    }
}
