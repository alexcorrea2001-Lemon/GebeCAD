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
        foreach (var piece in doc.PiecesInUse)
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

/// <summary>
/// Pinza («Add Dart»): clic en el borde, donde va el centro; clic hacia dentro, que da el largo; y el ancho, escrito o con el ratón. Apunta a
/// escuadra con el borde, siguiendo el hilo o hacia el clic.
/// </summary>
internal sealed class DartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Width = 0, Length = 1, Back = 2, Ini = 3, Fin = 4, Way = 5, Inside = 6;
    private const int Marks = 0, PressB = 1, Legs = 2;

    private (int PieceId, LinePlace Place)? first;

    /// <summary>Hacia dónde va la punta, a la espera del ancho.</summary>
    private Vec2? tip;

    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Pinza",
            ("Ancho (cm, vacío = con el ratón)", ""),
            ("Largo (cm, vacío = con el ratón)", ""),
            ("Acortar la punta (cm, vacío = nada)", ""),
            ("Ini: sitio de la pinza en la línea (cm, vacío = con el ratón)", ""),
            ("Fin: sitio de la pinza en la línea (cm, vacío = con el ratón)", ""),
            ("Hacia dónde apunta", "0"),
            ("Taladro metido hacia dentro de la pinza (cm, vacío = en la punta)", ""))
        {
            Map = [null, (DataField.Dist, "largo"), null, (DataField.Ini, "dónde va"), (DataField.Fin, ""), null, null],
            Choices = [(Way, () => ["A escuadra con el borde", "Siguiendo el hilo", "Hacia donde haga clic"])],
            OptionTexts = ["Con marcas (dos piquetes en el borde y un taladro en la punta)", "Plancharla hacia el otro lado", "Un taladro también en cada pata"],
            ButtonText = "Aplicar",
            ShowIf = [(Inside, x => x.Options[Marks])],
            ShowOptionIf = [(Legs, x => x.Options[Marks])],
            More = [Back, Inside],
            MoreOptions = [PressB, Legs],
        };
        made.Options[Marks] = true;
        return made;
    }

    private DartAxis Axis => Inputs.Choice(Way) switch { 1 => DartAxis.Grain, 2 => DartAxis.Free, _ => DartAxis.Square };

    public override string Hint => first is null ? "Pinza: haz clic en el borde, donde va el centro de la pinza"
        : tip is null ? "Pinza: haz clic dentro de la pieza, hasta donde llega la punta (Esc cancela)"
        : "Pinza: separa el ratón para dar el ancho y haz clic, o escríbelo y pulsa «Aplicar» (Esc cancela)";

    /// <summary>Dónde va, contando el Ini o el Fin escritos después del clic.</summary>
    private (int PieceId, LinePlace Place)? First => first is { } f ? (f.PieceId, Placed(f.Place, Ini, Fin)) : null;

    protected override bool AtStart => first is null;

    public override Vec2? Anchor => first?.Place.At;

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (first is { } old && (Doc.FindPiece(old.PieceId) is null || Doc.FindLine(old.Place.LineId) is null)) Cancel();
        if (First is not { } a)
        {
            if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } hit)
            {
                Say("Haz clic sobre el borde de una pieza.");
                return;
            }
            if (!Try(() => first = (hit.Piece.Id, PlaceOn(hit.Line, screenPx, worldMm, Ini, Fin)))) return;
            Editor.SelectPiece(hit.Piece.Id);
            // Si apunta donde no puede (el hilo a lo largo del borde), se dice ya.
            if (!Try(() => Direction(first!.Value))) first = null;
            return;
        }
        if (tip is null)
        {
            if (Inputs.IsEmpty(Width))
            {
                // Se comprueba con una pinza fina que la punta vale; el ancho viene después.
                if (Try(() => Make(Doc, a, worldMm, 2).Do(Doc.CloneForPreview()))) tip = worldMm;
                return;
            }
            Create(a, worldMm, null);
            return;
        }
        Create(a, tip.Value, WidthAt(a, worldMm));
    }

    public override void Submit()
    {
        if (First is not { } a) Say("Primero haz clic en el borde, donde va la pinza.");
        else if (Inputs.IsEmpty(Width)) Say(tip is null ? "Haz clic dentro de la pieza, hasta donde llega la punta." : "Escribe el ancho, o dalo con el ratón y haz clic.");
        else Create(a, tip ?? Mouse, null);
    }

    private void Create((int PieceId, LinePlace Place) a, Vec2 to, double? width)
    {
        if (!Try(() => Placed(a.Place, Ini, Fin, strict: true)) || !Run(() => Make(Doc, a, to, width ?? EditRun.Mm(Inputs, Width)))) return;
        Editor.SelectPiece(a.PieceId);
        Cancel();
    }

    private ICommand Make(PatternDocument doc, (int PieceId, LinePlace Place) a, Vec2 to, double width) =>
        Darts.Create(doc, a.PieceId, a.Place.LineId, a.Place.At, to, width, EditRun.OptionalMm(Inputs, Length), EditRun.OptionalMm(Inputs, Back) ?? 0,
            Inputs.Options[PressB] ? DartPress.TowardB : DartPress.TowardA, Inputs.Options[Marks], Axis,
            Inputs.IsEmpty(Inside) && !Inputs.Options[Legs] ? null : new DartDrills(EditRun.OptionalMm(Inputs, Inside) ?? 0, Inputs.Options[Legs]));

    /// <summary>Dirección de la pinza; null si va hacia el clic.</summary>
    private Vec2? Direction((int PieceId, LinePlace Place) a) => Axis == DartAxis.Free ? null
        : Darts.AxisDirection(Doc.FindPiece(a.PieceId)!, Polyline.AtDistance(Doc.LinePolyline(Doc.FindLine(a.Place.LineId)!), a.Place.Along).Tangent, Axis);

    /// <summary>Punta que saldría con el ratón ahí.</summary>
    private Vec2 TipAt((int PieceId, LinePlace Place) a, Vec2 at)
    {
        var center = a.Place.At;
        var u = Direction(a) ?? (at - center).Normalized();
        var reach = (at - center).Dot(u);
        if (EditRun.OptionalMm(Inputs, Length) is double typed) reach = typed * Math.Sign(reach);
        return center + u * (reach - Math.Sign(reach) * (EditRun.OptionalMm(Inputs, Back) ?? 0));
    }

    /// <summary>Ancho que da el ratón: el doble de lo que se separa de la línea del medio.</summary>
    private double WidthAt((int PieceId, LinePlace Place) a, Vec2 at)
    {
        var u = (TipAt(a, tip!.Value) - a.Place.At).Normalized();
        return 2 * Math.Abs(u.Cross(at - a.Place.At));
    }

    public override void Cancel()
    {
        (first, tip) = (null, null);
        Previews.Clear();
    }

    public override double? Live(DataField field)
    {
        if (First is not { } a)
        {
            if (field is not (DataField.Ini or DataField.Fin) || Editor.HitPieceEdge(MouseScreen, Mouse, View) is not { } edge) return null;
            var poly = Doc.LinePolyline(edge.Line);
            var along = Polyline.Closest(poly, Cursor).Along;
            return field == DataField.Ini ? along : Polyline.Length(poly) - along;
        }
        try
        {
            return field == DataField.Dist ? TipAt(a, tip ?? Mouse).DistanceTo(a.Place.At) : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (First is not { } a)
        {
            if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not null) MarkPlace(dc, v, Ini, Fin);
            return;
        }
        if (Doc.FindPiece(a.PieceId) is null || Doc.FindLine(a.Place.LineId) is null) return;
        Preview.Marker(dc, v, a.Place.At);
        try
        {
            var to = tip ?? Mouse;
            var end = TipAt(a, to);
            Preview.Polyline(dc, v, [a.Place.At, end], Preview.Pen);
            var width = !Inputs.IsEmpty(Width) ? EditRun.Mm(Inputs, Width) : tip is not null ? WidthAt(a, Mouse) : 0;
            Preview.LabelAt(dc, v, tip is null ? end : Mouse, tip is null ? $"Largo {Cm(end.DistanceTo(a.Place.At))}" : $"Ancho {Cm(width)}");
            if (width > 0) Ghost(dc, v, $"{a}|{to}|{width}", d => Make(d, a, to, width));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>
/// Ajustar pinza: con boca o largo escritos, clic en la pinza los aplica; con los campos vacíos, te dice sus medidas.
/// Opciones: cambiar el lado de planchado y ver la pinza cerrada al pasar por encima. La boca (0.32) se puede cambiar por una sola pata
/// y cortando la pieza hasta otro borde, que así gana o pierde holgura («Balanced Resize» y «One Sided Resize»).
/// </summary>
internal sealed class AdjustDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> showResult) : ITool
{
    private readonly PreviewCache previews = new();
    private Vec2 hoverScreen;
    private Vec2 hoverWorld;
    private (int PieceId, int Index)? chosen;

    /// <summary>La pata del clic (la que se mueve si es solo una) y hasta dónde se corta.</summary>
    private DartSide leg;
    private Vec2? slash;

    /// <summary>Pinza a la que se le está moviendo la punta con el ratón.</summary>
    private (int PieceId, int Index)? moving;

    private const int Side = 2, Ini = 3, Fin = 4, Slash = 2;

    public ToolInputs Inputs { get; } = new("Ajustar pinza",
        ("Ancho (cm, o +10 % / −10 %; vacío = no cambiar)", ""),
        ("Largo (cm; vacío = no cambiar, o clic en la punta)", ""),
        ("Al cambiar el ancho se mueven", "0"),
        ("Ini: hasta dónde se corta (cm, vacío = con el ratón)", ""),
        ("Fin: hasta dónde se corta (cm, vacío = con el ratón)", ""))
    {
        OptionTexts = ["Plancharla hacia el otro lado", "Ver cómo queda cerrada al pasar por encima", "Cortar hasta otro borde (la pieza gana o pierde holgura)"],
        ButtonText = "Aplicar",
        Map = [null, (DataField.Dist, "largo"), null, (DataField.Ini, "hasta dónde se corta"), (DataField.Fin, "")],
        Choices = [(Side, () => ["Las dos patas", "Solo la pata del clic"])],
        ShowIf = [(Ini, x => x.Options[Slash]), (Fin, x => x.Options[Slash])],
    };

    private bool NeedSlash => Inputs.Options[Slash] && !Inputs.IsEmpty(0) && slash is null;

    private bool Changes => !Inputs.IsEmpty(0) || !Inputs.IsEmpty(1) || Inputs.Options[0];

    public string Hint => Moving() is not null ? "Ajustar pinza: mueve la punta por el centro de la pinza y haz clic (Esc cancela)" : Chosen() is not null
        ? NeedSlash ? "Ajustar pinza: haz clic en el borde hasta donde se corta la pieza (Esc cancela)" : "Ajustar pinza: mira la vista previa y pulsa «Aplicar» o Intro (o haz clic otra vez en la pinza) · Esc cancela"
        : "Ajustar pinza: escribe lo que cambia y haz clic en la pinza · sin escribir nada: clic en la punta la mueve, clic en una pata dice sus medidas";

    /// <summary>La pinza elegida, si sigue existiendo.</summary>
    private (int PieceId, int Index)? Chosen() => Alive(chosen);

    private (int PieceId, int Index)? Moving() => Alive(moving);

    private (int PieceId, int Index)? Alive((int PieceId, int Index)? dart) =>
        dart is { } c && editor.Document.FindPiece(c.PieceId) is { } p && c.Index < p.Darts.Count ? c : null;

    /// <summary>Largo que tendría la pinza con la punta donde está el ratón (sobre su centro).</summary>
    private double LengthAt((int PieceId, int Index) c, Vec2 at)
    {
        var piece = editor.Document.FindPiece(c.PieceId)!;
        var s = DartGeometry.Shape(editor.Document, piece, piece.Darts[c.Index]);
        return (at - s.MouthCenter).Dot((s.Apex - s.MouthCenter).Normalized());
    }

    /// <summary>Sitio del borde de la pieza elegida bajo el ratón, o el de Ini o Fin.</summary>
    private Vec2? SlashAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (Chosen() is not { } c || editor.HitPieceEdge(screenPx, worldMm, view()) is not { } edge || edge.Piece.Id != c.PieceId) return null;
        if (editor.HitPoint(screenPx, view()) is { } p && edge.Line.Uses(p.Id) && Inputs.IsEmpty(Ini) && Inputs.IsEmpty(Fin)) return p.Position;
        var poly = editor.Document.LinePolyline(edge.Line);
        var length = Polyline.Length(poly);
        var along = EditRun.OptionalMm(Inputs, Ini) ?? length - EditRun.OptionalMm(Inputs, Fin) ?? Polyline.Closest(poly, worldMm).Along;
        if (along < 0 || along > length) throw new ArgumentException($"La línea mide {Units.Format(length)} {Units.Symbol}: esa distancia se sale.");
        return Polyline.AtDistance(poly, along).Point;
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var doc = editor.Document;
        if (Moving() is { } m)
        {
            if (EditRun.Run(editor, () => MoveTip(doc, m, worldMm), report, _ => { })) moving = null;
            return;
        }
        if (Chosen() is not null && NeedSlash && DartPick.Hit(editor, screenPx, view()) is null)
        {
            try
            {
                slash = SlashAt(screenPx, worldMm);
                if (slash is null) report("Haz clic en el borde de la misma pieza, hasta donde se corta.");
            }
            catch (ArgumentException e)
            {
                report(e.Message);
            }
            return;
        }
        if (DartPick.Hit(editor, screenPx, view()) is not { } hit)
        {
            report("Haz clic en una pata de una pinza.");
            return;
        }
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
            if (view().WorldToScreen(s.Apex).DistanceTo(screenPx) <= 10)
            {
                moving = hit;
                return;
            }
            showResult($"Pinza: ancho {Units.Format(s.MouthMm)} {Units.Symbol} · largo {Units.Format(s.LengthMm)} {Units.Symbol} · "
                + $"se plancha hacia {SideName((dart.Press == DartPress.TowardA ? s.MouthA : s.MouthB) - s.MouthCenter)}");
            return;
        }
        // #36: primero se elige y se ve cómo queda; se aplica con «Aplicar» o con otro clic en la misma pinza.
        if (Chosen() == (hit.PieceId, hit.Index))
        {
            Apply();
            return;
        }
        chosen = (hit.PieceId, hit.Index);
        slash = null;
        double To(int line) => Polyline.Closest(doc.LinePolyline(doc.FindLine(line)!), worldMm).Distance;
        leg = To(dart.LegALineId) <= To(dart.LegBLineId) ? DartSide.A : DartSide.B;
        showResult(NeedSlash ? "Pinza elegida: haz clic ahora en el borde hasta donde se corta la pieza." : "Pinza elegida: mira la vista previa y pulsa «Aplicar» (o haz clic otra vez en ella).");
    }

    /// <summary>El largo de la pinza cuya punta se está moviendo: el escrito, aunque se escriba después de cogerla (0.53), o hasta el ratón.</summary>
    private double LengthNow((int PieceId, int Index) m, Vec2 mouse) => EditRun.OptionalMm(Inputs, 1) ?? LengthAt(m, mouse);

    private ICommand MoveTip(PatternDocument doc, (int PieceId, int Index) m, Vec2 mouse)
    {
        var (percent, mouth) = DartStepTool.Amount(Inputs, 0);
        var piece = doc.FindPiece(m.PieceId)!;
        if (percent is double pc) mouth = DartGeometry.Shape(doc, piece, piece.Darts[m.Index]).MouthMm * (1 + pc / 100);
        return Darts.Adjust(doc, m.PieceId, m.Index, mouth, LengthNow(m, mouse));
    }

    public void Submit()
    {
        if (Moving() is { } m)
        {
            if (Inputs.IsEmpty(0) && Inputs.IsEmpty(1)) report("Escribe el largo, o haz clic donde va la punta.");
            else if (EditRun.Run(editor, () => MoveTip(editor.Document, m, hoverWorld), report, _ => { })) (moving, Inputs.Values[0], Inputs.Values[1]) = (null, "", "");
            return;
        }
        if (Chosen() is null)
        {
            report("Primero haz clic en la pinza que quieres ajustar.");
            return;
        }
        if (!Changes)
        {
            report("Escribe el ancho o el largo, o marca «Plancharla hacia el otro lado».");
            return;
        }
        Apply();
    }

    private void Apply()
    {
        if (Chosen() is not { } c) return;
        if (NeedSlash)
        {
            report("Haz clic en el borde hasta donde se corta la pieza.");
            return;
        }
        if (EditRun.Run(editor, () => Make(editor.Document, c), report, _ => { })) (chosen, slash) = (null, null);
    }

    private ICommand Make(PatternDocument doc, (int PieceId, int Index) c)
    {
        var piece = doc.FindPiece(c.PieceId)!;
        var dart = piece.Darts[c.Index];
        var steps = new List<Func<PatternDocument, ICommand>>();
        if (!Inputs.IsEmpty(0) || !Inputs.IsEmpty(1))
        {
            var (percent, mouth) = DartStepTool.Amount(Inputs, 0);
            // «+10 %» y «−10 %»: sobre lo que mide ahora.
            if (percent is double pc) mouth = DartGeometry.Shape(doc, piece, dart).MouthMm * (1 + pc / 100);
            double? length = EditRun.OptionalMm(Inputs, 1);
            var side = Inputs.Choice(Side) == 0 ? DartSide.Both : leg;
            if (mouth is double m && (side != DartSide.Both || Inputs.Options[Slash]))
            {
                var at = Inputs.Options[Slash] ? slash : null;
                steps.Add(d => Darts.Resize(d, c.PieceId, c.Index, m, side, at));
                mouth = null;
            }
            if (mouth is not null || length is not null) steps.Add(d => Darts.Adjust(d, c.PieceId, c.Index, mouth, length));
        }
        if (Inputs.Options[0])
            steps.Add(_ => new SetDartPressCommand(c.PieceId, c.Index, dart.Press == DartPress.TowardA ? DartPress.TowardB : DartPress.TowardA));
        if (steps.Count == 0) throw new ArgumentException("Escribe el ancho o el largo, o marca «Plancharla hacia el otro lado».");
        return steps.Count == 1 ? steps[0](doc) : new SequenceCommand("Ajustar pinza", [.. steps]);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => (hoverScreen, hoverWorld) = (screenPx, worldMm);

    /// <summary>«la derecha», «arriba»…: hacia dónde queda en la pantalla.</summary>
    private static string SideName(Vec2 d) => Math.Abs(d.X) >= Math.Abs(d.Y) ? d.X >= 0 ? "la derecha" : "la izquierda" : d.Y >= 0 ? "arriba" : "abajo";

    public void Cancel()
    {
        (chosen, slash, moving) = (null, null, null);
        previews.Clear();
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Moving() is { } m)
        {
            double length;
            try
            {
                length = LengthNow(m, hoverWorld);
            }
            catch (ArgumentException)
            {
                return;
            }
            DartPick.HighlightLegs(dc, v, editor.Document, editor.Document.FindPiece(m.PieceId)!.Darts[m.Index]);
            previews.Draw(dc, v, editor.Document, $"{m}|{length}|{Inputs.Values[0]}", d => MoveTip(d, m, hoverWorld));
            Preview.LabelAt(dc, v, hoverWorld, $"Largo {Units.Format(Math.Max(0, length))} {Units.Symbol}");
            return;
        }
        if (Chosen() is { } c && Changes)
        {
            // Vista previa de lo que va a quedar: la pinza ajustada y, si cambia, la pata hacia la que se planchará.
            var doc = editor.Document;
            var piece = doc.FindPiece(c.PieceId)!;
            var dart = piece.Darts[c.Index];
            if (slash is { } to && Inputs.Options[Slash]) Preview.Marker(dc, v, to);
            if (NeedSlash)
            {
                DartPick.HighlightLegs(dc, v, doc, dart);
                try
                {
                    if (SlashAt(hoverScreen, hoverWorld) is not { } at) return;
                    Preview.Marker(dc, v, at);
                    if (doc.FindPoint(dart.ApexPointId) is { } tip) Preview.Polyline(dc, v, [tip.Position, at], Preview.Pen);
                }
                catch (ArgumentException)
                {
                }
                return;
            }
            if (!Inputs.IsEmpty(0) || !Inputs.IsEmpty(1))
                previews.Draw(dc, v, doc, $"{c.PieceId}|{c.Index}|{slash}|{leg}|{string.Join("|", Inputs.Values)}|{string.Join("|", Inputs.Options)}", d => Make(d, c));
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

    public ToolInputs Inputs { get; } = new("Pinza desde marcas", ("Las dos patas", "0")) { Choices = [(0, () => ["Se quedan como salgan", "Iguales, como la más larga", "Iguales, como la más corta"])] };

    public bool HasPopup => false;

    public string Hint => "Pinza desde marcas: con dos piquetes en el borde y un taladro donde va la punta, haz clic en el taladro";

    private DartEqualize Mode => Inputs.Choice(0) switch { 1 => DartEqualize.Longer, 2 => DartEqualize.Shorter, _ => DartEqualize.None };

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        var mode = Mode;
        var doc = editor.Document;
        if (DartPick.Hit(editor, screenPx, view()) is { } dart)
        {
            if (mode == DartEqualize.None)
            {
                report("Esa pinza ya está hecha. Para igualar sus patas, elige a la derecha «Iguales».");
                return;
            }
            if (EditRun.Run(editor, () => Darts.Equalize(doc, dart.PieceId, dart.Index, mode), report, _ => { }))
                showResult(Legs(dart.PieceId, dart.Index));
            return;
        }
        if (doc.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic en el taladro de la punta, dentro de la pieza.");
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
        return $"Pinza: ancho {Units.Format(s.MouthMm)} {Units.Symbol} · patas {Units.Format(s.Apex.DistanceTo(s.MouthA))} y {Units.Format(s.Apex.DistanceTo(s.MouthB))} {Units.Symbol}";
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
        var mode = Mode;
        if (DartPick.Hit(editor, hoverScreen, v) is not null) return;
        if (editor.Document.PieceAt(cursor) is not { } piece || piece.Drills.Count == 0) return;
        var (id, at) = (piece.Id, cursor);
        var drill = piece.Drills.MinBy(d => d.Position.DistanceTo(at)).Position;
        previews.Draw(dc, v, editor.Document, $"{id}|{drill}|{mode}", d => Darts.FromMarks(d, id, drill, mode, DartPress.TowardA));
    }
}
