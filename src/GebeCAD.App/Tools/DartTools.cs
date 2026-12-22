using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Ayudas comunes de las herramientas de pinzas: encontrar la pinza bajo el cursor y dibujarla cerrada.</summary>
internal static class DartPick
{
    private const double ReachPx = 8;

    /// <summary>Pinza cuya pata o ápice queda bajo el cursor: pieza e índice de la pinza.</summary>
    public static (int PieceId, int Index)? Hit(Editor editor, Vec2 screenPx, ViewTransform v)
    {
        var doc = editor.Document;
        (int, int, double)? best = null;
        foreach (var piece in doc.Pieces)
            for (var i = 0; i < piece.Darts.Count; i++)
            {
                var d = piece.Darts[i];
                foreach (var leg in new[] { d.LegALineId, d.LegBLineId })
                {
                    if (doc.FindLine(leg) is not { } line) continue;
                    var px = Polyline.Closest(doc.LinePolyline(line).Select(v.WorldToScreen).ToArray(), screenPx).Distance;
                    if (px <= ReachPx && (best is null || px < best.Value.Item3)) best = (piece.Id, i, px);
                }
            }
        return best is { } b ? (b.Item1, b.Item2) : null;
    }

    /// <summary>Bordes a cada lado de la pinza con la pinza cerrada (el lado B girado sobre el A), para verla.</summary>
    public static (IReadOnlyList<Vec2> Before, IReadOnlyList<Vec2> After)? Closed(PatternDocument doc, PieceEntity piece, Dart dart)
    {
        if (DartGeometry.Problem(doc, piece, dart) is not null) return null;
        var s = DartGeometry.Shape(doc, piece, dart);
        var polys = doc.PieceEdgePolylines(piece);
        var n = polys.Count;
        var va = s.MouthA - s.Apex;
        var vb = s.MouthB - s.Apex;
        var close = Math.Atan2(vb.X * va.Y - vb.Y * va.X, vb.X * va.X + vb.Y * va.Y);
        var (cos, sin) = (Math.Cos(close), Math.Sin(close));
        Vec2 Rotate(Vec2 p)
        {
            var r = p - s.Apex;
            return s.Apex + new Vec2(r.X * cos - r.Y * sin, r.X * sin + r.Y * cos);
        }
        // Solo cerca de la pinza: al cerrarla gira todo el borde siguiente, y entero se sale de la vista.
        var reach = Math.Max(3 * s.MouthA.DistanceTo(s.MouthB), 50);
        var before = polys[(s.LegAIndex - 1 + n) % n];
        var after = polys[(s.LegAIndex + 2) % n];
        before = Polyline.Split(before, Math.Max(0, Polyline.Length(before) - reach)).Second;
        after = Polyline.Split(after, Math.Min(Polyline.Length(after), reach)).First;
        return ([.. before, s.Apex], [s.MouthA, .. after.Select(Rotate)]);
    }

    public static void HighlightLegs(DrawingContext dc, ViewTransform v, PatternDocument doc, Dart dart)
    {
        foreach (var leg in new[] { dart.LegALineId, dart.LegBLineId })
            if (doc.FindLine(leg) is { } line) Preview.Polyline(dc, v, doc.LinePolyline(line), Preview.Highlight);
    }
}

/// <summary>Pinza: clic en el borde de una pieza (centro de la boca) y clic en el ápice.</summary>
internal sealed class DartTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int LineId, Vec2 Mouth)? first;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var inputs = new ToolInputs("Pinza",
            ("Profundidad / boca (cm)", ""),
            ("Largo (cm, vacío = con el ratón)", ""),
            ("Retroceso del ápice (cm, vacío = 0)", ""))
        {
            Map = [null, (DataField.Dist, "largo"), null],
            OptionTexts =
            [
                "Marcas de pinza (piquetes en la boca y taladro en el vértice)",
                "Planchar hacia la otra pata",
                "Eje perpendicular al borde (sin marcar: paralelo al hilo, como el libro)",
                "Eje libre, hacia el clic",
            ],
        };
        inputs.Options[0] = true;
        return inputs;
    }

    private DartAxis Axis => Inputs.Options[3] ? DartAxis.Free : Inputs.Options[2] ? DartAxis.Square : DartAxis.Grain;

    public string Hint => first is null
        ? "Pinza: escribe la profundidad y haz clic en el borde, en el punto de la pinza (la mitad a cada lado del eje)"
        : Axis == DartAxis.Free
            ? "Pinza: haz clic en el ápice, el punto de más volumen (Esc cancela)"
            : "Pinza: haz clic hacia dentro de la pieza; el ratón da el largo sobre el eje (Esc cancela)";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (first is not { } a)
        {
            if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } hit)
            {
                report("Haz clic sobre el borde de una pieza.");
                return;
            }
            first = (hit.Piece.Id, hit.Line.Id, Polyline.Closest(editor.Document.LinePolyline(hit.Line), worldMm).Point);
            editor.SelectPiece(hit.Piece.Id);
            return;
        }
        if (editor.Document.FindPiece(a.PieceId) is null || editor.Document.FindLine(a.LineId) is null)
        {
            first = null;
            return;
        }
        if (EditRun.Run(editor, () => Make(a, worldMm), report, _ => { }))
        {
            editor.SelectPiece(a.PieceId);
            first = null;
        }
    }

    private ICommand Make((int PieceId, int LineId, Vec2 Mouth) a, Vec2 apex)
    {
        var mouth = Inputs.IsEmpty(0) ? double.NaN : EditRun.Mm(Inputs, 0);
        string? error = null;
        if (!Inputs.TryGetOptionalMm(1, m => error = m, out var length) || !Inputs.TryGetOptionalMm(2, m => error = m, out var backoff))
            throw new ArgumentException(error);
        return Make(editor.Document, a, apex, mouth, length, backoff ?? 0);
    }

    private ICommand Make(PatternDocument doc, (int PieceId, int LineId, Vec2 Mouth) a, Vec2 apex, double mouth, double? length, double backoff) =>
        Darts.Create(doc, a.PieceId, a.LineId, a.Mouth, apex, mouth, length, backoff,
            Inputs.Options[1] ? DartPress.TowardB : DartPress.TowardA, Inputs.Options[0], Axis);

    private readonly PreviewCache previews = new();

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel()
    {
        first = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (first is not { } a) return;
        Preview.Marker(dc, v, a.Mouth);
        if (Axis != DartAxis.Free && !Inputs.IsEmpty(0) && editor.Document.FindLine(a.LineId) is not null)
        {
            // Vista previa de la pinza que va a salir (eje escuadrado, la boca repartida a cada lado).
            if (Inputs.TryGetMm(0, _ => { }, out var mouthMm) && Inputs.TryGetOptionalMm(1, _ => { }, out var length)
                && Inputs.TryGetOptionalMm(2, _ => { }, out var backoff))
            {
                var at = cursor;
                previews.Draw(dc, v, editor.Document, $"{a}|{at}|{Inputs.Values[0]}|{Inputs.Values[1]}|{Inputs.Values[2]}|{Axis}",
                    d => Make(d, a, at, mouthMm, length, backoff ?? 0));
                return;
            }
        }
        Preview.Polyline(dc, v, [a.Mouth, cursor], Preview.Pen);
        Preview.LabelAt(dc, v, cursor, $"Largo {Units.Format(a.Mouth.DistanceTo(cursor))} {Units.Symbol}");
    }
}

/// <summary>Trasladar pinza: clic en la pinza y clic en el sitio del borde donde debe abrirse.</summary>
internal sealed class TransferDartTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private (int PieceId, int Index)? picked;
    private Vec2 cursor;

    public ToolInputs Inputs { get; } = new("Trasladar pinza", ("Parte a trasladar (%, por ejemplo 50; vacío = toda)", ""));

    public string Hint => picked is null
        ? "Trasladar pinza: haz clic en una pata de la pinza"
        : "Trasladar pinza: haz clic en el borde, donde debe abrirse la pinza (Esc cancela)";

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
        if (editor.Document.FindPiece(p.PieceId) is null)
        {
            picked = null;
            return;
        }
        if (editor.HitPieceEdge(screenPx, worldMm, view()) is not { } edge || edge.Piece.Id != p.PieceId)
        {
            report("Haz clic en el borde de la misma pieza.");
            return;
        }
        // «50» y «50 %» valen igual.
        Inputs.Values[0] = Inputs.Values[0].Trim().TrimEnd('%').Trim();
        if (EditRun.Run(editor, () => Darts.Transfer(editor.Document, p.PieceId, p.Index, edge.Line.Id, worldMm,
                Inputs.IsEmpty(0) ? 100 : EditRun.Number(Inputs, 0)), report, _ => { }))
        {
            editor.SelectPiece(p.PieceId);
            picked = null;
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => cursor = worldMm;

    public void Cancel() => picked = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (picked is not { } p || editor.Document.FindPiece(p.PieceId) is not { } piece || p.Index >= piece.Darts.Count) return;
        DartPick.HighlightLegs(dc, v, editor.Document, piece.Darts[p.Index]);
        if (editor.Document.FindPoint(piece.Darts[p.Index].ApexPointId) is { } apex) Preview.Polyline(dc, v, [apex.Position, cursor], Preview.Pen);
    }
}

/// <summary>
/// Ajustar pinza: con boca o largo escritos, clic en la pinza los aplica; con los campos vacíos, te dice sus medidas.
/// Opciones: cambiar el lado de planchado y ver la pinza cerrada al pasar por encima.
/// </summary>
internal sealed class AdjustDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private readonly PreviewCache previews = new();
    private Vec2 hoverScreen;
    private (int PieceId, int Index)? chosen;

    public ToolInputs Inputs { get; } = new("Ajustar pinza",
        ("Boca (cm, vacío = no cambiar)", ""),
        ("Largo (cm, vacío = no cambiar)", ""))
    {
        OptionTexts = ["Cambiar el lado de planchado", "Ver la pinza cerrada al pasar por encima"],
        ButtonText = "Aplicar",
        Map = [null, (DataField.Dist, "largo")],
    };

    private bool Changes => !Inputs.IsEmpty(0) || !Inputs.IsEmpty(1) || Inputs.Options[0];

    public string Hint => Chosen() is not null
        ? "Ajustar pinza: mira la vista previa y pulsa «Aplicar» o Intro (o haz clic otra vez en la pinza) · Esc cancela"
        : "Ajustar pinza: haz clic en una pata de la pinza (con los campos vacíos te dice sus medidas)";

    /// <summary>La pinza elegida, si sigue existiendo.</summary>
    private (int PieceId, int Index)? Chosen() =>
        chosen is { } c && editor.Document.FindPiece(c.PieceId) is { } p && c.Index < p.Darts.Count ? c : null;

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (DartPick.Hit(editor, screenPx, view()) is not { } hit)
        {
            report("Haz clic en una pata de una pinza.");
            return;
        }
        var doc = editor.Document;
        var piece = doc.FindPiece(hit.PieceId)!;
        var dart = piece.Darts[hit.Index];
        editor.SelectPiece(hit.PieceId);
        if (!Changes)
        {
            chosen = null;
            if (DartGeometry.Problem(doc, piece, dart) is { } problem)
            {
                report(problem);
                return;
            }
            var s = DartGeometry.Shape(doc, piece, dart);
            showResult($"Pinza: boca {Units.Format(s.MouthMm)} {Units.Symbol} · largo {Units.Format(s.LengthMm)} {Units.Symbol} · "
                + $"planchada hacia la {(dart.Press == DartPress.TowardA ? "primera" : "segunda")} pata");
            return;
        }
        // #36: primero se elige y se ve cómo queda; se aplica con «Aplicar» o con otro clic en la misma pinza.
        if (Chosen() == (hit.PieceId, hit.Index))
        {
            Apply();
            return;
        }
        chosen = (hit.PieceId, hit.Index);
        showResult("Pinza elegida: mira la vista previa y pulsa «Aplicar» (o haz clic otra vez en ella).");
    }

    public void Submit()
    {
        if (Chosen() is null)
        {
            report("Primero haz clic en la pinza que quieres ajustar.");
            return;
        }
        if (!Changes)
        {
            report("Escribe la boca o el largo, o marca «Cambiar el lado de planchado».");
            return;
        }
        Apply();
    }

    private void Apply()
    {
        if (Chosen() is not { } c) return;
        if (EditRun.Run(editor, () => Make(editor.Document, c), report, _ => { })) chosen = null;
    }

    private ICommand Make(PatternDocument doc, (int PieceId, int Index) c)
    {
        var dart = doc.FindPiece(c.PieceId)!.Darts[c.Index];
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (!Inputs.IsEmpty(0) || !Inputs.IsEmpty(1))
        {
            double? mouth = Inputs.IsEmpty(0) ? null : EditRun.Mm(Inputs, 0);
            double? length = Inputs.IsEmpty(1) ? null : EditRun.Mm(Inputs, 1);
            var adjust = Darts.Adjust(doc, c.PieceId, c.Index, mouth, length);
            steps.Add(_ => adjust);
        }
        if (Inputs.Options[0])
            steps.Add(_ => new SetDartPressCommand(c.PieceId, c.Index, dart.Press == DartPress.TowardA ? DartPress.TowardB : DartPress.TowardA));
        if (steps.Count == 0) throw new ArgumentException("Escribe la boca o el largo, o marca «Cambiar el lado de planchado».");
        return steps.Count == 1 ? steps[0](doc) : new SequenceCommand("Ajustar pinza", [.. steps]);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverScreen = screenPx;

    public void Cancel()
    {
        chosen = null;
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Chosen() is { } c && Changes)
        {
            // Vista previa de lo que va a quedar: la pinza ajustada y, si cambia, la pata hacia la que se planchará.
            var doc = editor.Document;
            var piece = doc.FindPiece(c.PieceId)!;
            var dart = piece.Darts[c.Index];
            if (!Inputs.IsEmpty(0) || !Inputs.IsEmpty(1))
                previews.Draw(dc, v, doc, $"{c.PieceId}|{c.Index}|{Inputs.Values[0]}|{Inputs.Values[1]}|{Inputs.Options[0]}", d => Make(d, c));
            DartPick.HighlightLegs(dc, v, doc, dart);
            if (Inputs.Options[0] && DartGeometry.Problem(doc, piece, dart) is null)
            {
                var shape = DartGeometry.Shape(doc, piece, dart);
                var toward = dart.Press == DartPress.TowardA ? shape.MouthB : shape.MouthA;
                Preview.Polyline(dc, v, [shape.Apex, toward], Preview.Highlight);
                Preview.LabelAt(dc, v, toward, "Se planchará hacia esta pata");
            }
            return;
        }
        if (DartPick.Hit(editor, hoverScreen, v) is not { } hit) return;
        var hp = editor.Document.FindPiece(hit.PieceId)!;
        var hd = hp.Darts[hit.Index];
        DartPick.HighlightLegs(dc, v, editor.Document, hd);
        if (!Inputs.Options[1] || DartPick.Closed(editor.Document, hp, hd) is not { } closed) return;
        Preview.Polyline(dc, v, closed.Before, Preview.Pen);
        Preview.Polyline(dc, v, closed.After, Preview.Pen);
    }
}

/// <summary>
/// Crear pinza (0.20, salida de pinza): con dos piquetes en el borde y un taladro en el ápice, clic en el taladro hace
/// la pinza. Con «Igualar…», las patas quedan del mismo largo (la boca de la otra pata se alarga o se acorta a lo largo
/// de ella). Clic en una pata de una pinza que ya existe: la iguala.
/// </summary>
internal sealed class DartFromMarksTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private readonly PreviewCache previews = new();
    private Vec2 cursor;
    private Vec2 hoverScreen;

    public ToolInputs Inputs { get; } = new("Crear pinza") { OptionTexts = ["Igualar al lado más largo", "Igualar al lado más corto"] };

    public bool HasPopup => false;

    public string Hint => "Crear pinza: con dos piquetes en el borde y un taladro en el ápice, haz clic en el taladro (en una pata de una pinza: la iguala)";

    private bool TryMode(out DartEqualize mode)
    {
        mode = (Inputs.Options[0], Inputs.Options[1]) switch
        {
            (true, false) => DartEqualize.Longer,
            (false, true) => DartEqualize.Shorter,
            _ => DartEqualize.None,
        };
        return !(Inputs.Options[0] && Inputs.Options[1]);
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (!TryMode(out var mode))
        {
            report("Marca solo una: igualar al lado más largo o al más corto.");
            return;
        }
        var doc = editor.Document;
        if (DartPick.Hit(editor, screenPx, view()) is { } dart)
        {
            if (mode == DartEqualize.None)
            {
                report("Para igualar esta pinza, marca a la derecha «Igualar al lado más largo» o «al más corto».");
                return;
            }
            if (EditRun.Run(editor, () => Darts.Equalize(doc, dart.PieceId, dart.Index, mode), report, _ => { }))
                showResult(Legs(dart.PieceId, dart.Index));
            return;
        }
        if (doc.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic en el taladro del ápice, dentro de la pieza.");
            return;
        }
        if (EditRun.Run(editor, () => Darts.FromMarks(doc, piece.Id, worldMm, mode, DartPress.TowardA), report, _ => { }))
        {
            editor.SelectPiece(piece.Id);
            showResult(Legs(piece.Id, editor.Document.FindPiece(piece.Id)!.Darts.Count - 1));
        }
    }

    private string Legs(int pieceId, int index)
    {
        var doc = editor.Document;
        var piece = doc.FindPiece(pieceId)!;
        var s = DartGeometry.Shape(doc, piece, piece.Darts[index]);
        return $"Pinza: boca {Units.Format(s.MouthMm)} {Units.Symbol} · patas {Units.Format(s.Apex.DistanceTo(s.MouthA))} y {Units.Format(s.Apex.DistanceTo(s.MouthB))} {Units.Symbol}";
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        cursor = worldMm;
        hoverScreen = screenPx;
    }

    public void Cancel() => previews.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        // Vista previa de la pinza que saldría (si hay marcas para ella).
        if (!TryMode(out var mode) || DartPick.Hit(editor, hoverScreen, v) is not null) return;
        if (editor.Document.PieceAt(cursor) is not { } piece || piece.Drills.Count == 0) return;
        var (id, at) = (piece.Id, cursor);
        var drill = piece.Drills.MinBy(d => d.Position.DistanceTo(at)).Position;
        previews.Draw(dc, v, editor.Document, $"{id}|{drill}|{mode}", d => Darts.FromMarks(d, id, drill, mode, DartPress.TowardA));
    }
}
