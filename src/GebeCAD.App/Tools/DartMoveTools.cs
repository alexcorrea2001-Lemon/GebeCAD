using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Base de las herramientas de pinzas que van por pasos (0.32): elegir la pinza, sitios del borde y medidas en cm o en %.</summary>
internal abstract class DartStepTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    protected (int PieceId, int Index)? Picked { get; private set; }

    protected const string IniLabel = "Ini: dónde se abre (cm, vacío = con el ratón)", FinLabel = "Fin: dónde se abre (cm, vacío = con el ratón)";

    /// <summary>La pieza de la pinza elegida, si las dos siguen existiendo.</summary>
    protected PieceEntity? PickedPiece =>
        Picked is { } p && Doc.FindPiece(p.PieceId) is { } piece && p.Index < piece.Darts.Count ? piece : null;

    protected Dart PickedDart => PickedPiece!.Darts[Picked!.Value.Index];

    protected bool PickDart(Vec2 screenPx)
    {
        if (DartPick.Hit(Editor, screenPx, View) is not { } hit)
        {
            Say("Haz clic en una pata de una pinza.");
            return false;
        }
        Picked = hit;
        Editor.SelectPiece(hit.PieceId);
        return true;
    }

    protected void Pick(int pieceId, int index) => Picked = (pieceId, index);

    public override void Cancel()
    {
        Picked = null;
        Previews.Clear();
    }

    /// <summary>Sitio del borde de una pieza bajo el ratón, o el de Ini o Fin si están escritos.</summary>
    protected (int PieceId, LinePlace Place)? EdgePlace(Vec2 screenPx, Vec2 worldMm, int ini, int fin, int? onlyPiece)
    {
        if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } edge || (onlyPiece is int only && edge.Piece.Id != only))
        {
            Say(onlyPiece is null ? "Haz clic en el borde de una pieza." : "Haz clic en el borde de la misma pieza.");
            return null;
        }
        (int, LinePlace)? place = null;
        return Try(() => place = (edge.Piece.Id, PlaceOn(edge.Line, screenPx, worldMm, ini, fin))) ? place : null;
    }

    /// <summary>Punto dentro de la pieza: con imán a los puntos y, cerca del eje de la pinza elegida, al eje.</summary>
    /// <param name="always">Al cerrar la pinza entera el giro tiene que estar en su centro: si no, sus dos lados no casan.</param>
    protected Vec2 PivotAt(Vec2 at, bool always)
    {
        if (PickedPiece is not { } piece || (!always && Editor.HitPoint(MouseScreen, View) is not null) || DartGeometry.Problem(Doc, piece, PickedDart) is not null) return at;
        var s = DartGeometry.Shape(Doc, piece, PickedDart);
        var axis = s.Apex - s.MouthCenter;
        var foot = s.MouthCenter + axis * ((at - s.MouthCenter).Dot(axis) / axis.Dot(axis));
        return always || View.WorldToScreen(foot).DistanceTo(View.WorldToScreen(at)) <= 10 ? foot : at;
    }

    /// <summary>Lee «50 %» como porcentaje y «1,5» como medida (mm). Vacío = ninguno.</summary>
    internal static (double? Percent, double? Mm) Amount(ToolInputs inputs, int index)
    {
        if (inputs.IsEmpty(index)) return (null, null);
        return inputs.Values[index].TrimEnd().EndsWith('%') ? (EditRun.Number(inputs, index), null) : (null, EditRun.Mm(inputs, index));
    }

    protected void GlowDart(DrawingContext dc, ViewTransform v)
    {
        if (PickedPiece is not null) DartPick.HighlightLegs(dc, v, Doc, PickedDart);
        else if (DartPick.Hit(Editor, MouseScreen, v) is { } hit) DartPick.HighlightLegs(dc, v, Doc, Doc.FindPiece(hit.PieceId)!.Darts[hit.Index]);
    }

    /// <summary>Línea resaltada bajo el ratón, para elegir la que no se mueve.</summary>
    protected void GlowEdge(DrawingContext dc, ViewTransform v)
    {
        if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is { } edge) Glow(dc, v, edge.Line.Id);
    }

    /// <summary>Distancia al inicio y al final de la línea del borde bajo el ratón, para la caja de datos.</summary>
    protected double? LivePlace(DataField field)
    {
        if (field is not (DataField.Ini or DataField.Fin) || Editor.HitPieceEdge(MouseScreen, Mouse, View) is not { } edge) return null;
        var poly = Doc.LinePolyline(edge.Line);
        var along = Polyline.Closest(poly, Cursor).Along;
        return field == DataField.Ini ? along : Polyline.Length(poly) - along;
    }
}

/// <summary>
/// Trasladar pinza (toda: «Rotate»; una parte: «Distribute/Rotate»): clic en la pinza y clic en el sitio del borde donde se abre. Se
/// puede elegir además el punto de giro, la línea que no se mueve y dónde queda la punta.
/// </summary>
internal sealed class TransferDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int Part = 0, Ini = 1, Fin = 2, Length = 3;
    private const int AskPivot = 0, AskHold = 1, AskTip = 2;

    private Vec2? pivot;
    private Vec2? hold;
    private LinePlace? opening;

    /// <summary>Con la abertura puesta: centro de la boca nueva y punto de giro, para poner la punta sobre el eje.</summary>
    private (Vec2 Center, Vec2 Pivot)? axis;

    public override ToolInputs Inputs { get; } = new("Trasladar pinza",
        ("Parte que se lleva (cm, o con % detrás; vacío = toda)", ""), (IniLabel, ""), (FinLabel, ""),
        ("Largo de la pinza nueva (cm, vacío = hasta el punto de giro)", ""))
    {
        Map = [null, (DataField.Ini, "dónde se abre"), (DataField.Fin, ""), (DataField.Dist, "largo de la nueva")],
        OptionTexts = ["Elegir el punto de giro (si no, la punta)", "Elegir la línea que no se mueve", "Poner la punta nueva con el ratón"],
        ButtonText = "Aplicar",
    };

    /// <summary>¿Se lleva la pinza entera?</summary>
    private bool Whole => Inputs.IsEmpty(Part) || Inputs.Values[Part].Replace(" ", "", StringComparison.Ordinal) == "100%";

    private bool NeedPivot => Inputs.Options[AskPivot] && pivot is null;
    private bool NeedHold => Inputs.Options[AskHold] && hold is null;

    public override string Hint => PickedPiece is null ? "Trasladar pinza: haz clic en una pata de la pinza"
        : NeedPivot ? "Trasladar pinza: haz clic en el punto de giro (se pega al centro de la pinza)"
        : NeedHold ? "Trasladar pinza: haz clic en la línea del borde que no se mueve"
        : opening is null ? "Trasladar pinza: haz clic en el borde, donde debe abrirse la pinza (Esc cancela)"
        : "Trasladar pinza: haz clic donde debe quedar la punta, sobre el eje de la pinza nueva";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PickedPiece is not { } piece)
        {
            Cancel();
            PickDart(screenPx);
            return;
        }
        if (NeedPivot)
        {
            pivot = PivotAt(Cursor, Whole);
            return;
        }
        if (NeedHold)
        {
            if (Editor.HitPieceEdge(screenPx, worldMm, View) is { } side && side.Piece.Id == piece.Id) hold = worldMm;
            else Say("Haz clic en el borde de la misma pieza.");
            return;
        }
        if (opening is null)
        {
            if (EdgePlace(screenPx, worldMm, Ini, Fin, piece.Id) is not { } edge) return;
            if (Inputs.Options[AskTip] && Inputs.IsEmpty(Length))
            {
                if (Try(() => axis = AxisOf(edge.Place))) opening = edge.Place;
                return;
            }
            opening = edge.Place;
        }
        Apply(opening.Value, piece);
    }

    /// <summary>Hasta dónde llega la pinza nueva: lo escrito manda; si no, donde está el ratón (o hasta el punto de giro).</summary>
    private double? Tip => axis is null || !Inputs.IsEmpty(Length) ? null : TipLength(Cursor);

    public override void Submit()
    {
        if (PickedPiece is not { } piece || opening is not { } place) Say(Chrome.DataBox.StepOf(this));
        else if (Inputs.IsEmpty(Length)) Say("Escribe el largo de la pinza nueva, o haz clic donde va la punta.");
        else Apply(place, piece);
    }

    private void Apply(LinePlace place, PieceEntity piece)
    {
        var length = Tip;
        if (Run(() => Make(Doc, place, length)))
        {
            Editor.SelectPiece(piece.Id);
            Cancel();
        }
        else if (axis is null) opening = null;
    }

    private ICommand Make(PatternDocument doc, LinePlace place, double? tip)
    {
        var (piece, index) = Picked!.Value;
        var (percent, mm) = Amount(Inputs, Part);
        return Darts.Transfer(doc, piece, index, place.LineId, place.At, Darts.Fraction(doc, piece, index, percent, mm) * 100, pivot,
            tip ?? EditRun.OptionalMm(Inputs, Length), holdAt: hold);
    }

    private (Vec2, Vec2) AxisOf(LinePlace place)
    {
        var copy = Doc.CloneForPreview();
        Make(copy, place, null).Do(copy);
        var piece = copy.FindPiece(Picked!.Value.PieceId)!;
        var s = DartGeometry.Shape(copy, piece, piece.Darts[^1]);
        return (s.MouthCenter, s.Apex);
    }

    private double TipLength(Vec2 at) => (at - axis!.Value.Center).Dot((axis.Value.Pivot - axis.Value.Center).Normalized());

    public override void Cancel()
    {
        base.Cancel();
        (pivot, hold, opening, axis) = (null, null, null, null);
    }

    public override double? Live(DataField field) =>
        field == DataField.Dist && axis is not null ? TipLength(Cursor) : PickedPiece is not null && opening is null ? LivePlace(field) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowDart(dc, v);
        if (PickedPiece is not { } piece) return;
        if (pivot is { } g) Preview.Marker(dc, v, g);
        if (NeedPivot) Preview.Marker(dc, v, PivotAt(Cursor, Whole));
        else if (NeedHold) GlowEdge(dc, v);
        else
        {
            LinePlace? place = opening;
            try
            {
                if (place is null && Editor.HitPieceEdge(MouseScreen, Mouse, v) is { } edge && edge.Piece.Id == piece.Id) place = PlaceOn(edge.Line, MouseScreen, Mouse, Ini, Fin);
            }
            catch (ArgumentException)
            {
            }
            if (place is not { } p)
            {
                if (Doc.FindPoint(PickedDart.ApexPointId) is { } apex) Preview.Polyline(dc, v, [pivot ?? apex.Position, Cursor], Preview.Pen);
                return;
            }
            var tip = Tip;
            Preview.Marker(dc, v, p.At);
            Ghost(dc, v, $"{Picked}|{p}|{pivot}|{hold}|{tip}", d => Make(d, p, tip));
            if (tip is double l) Preview.LabelAt(dc, v, Cursor, $"Largo {Cm(l)}");
        }
    }
}

/// <summary>Copiar pinza (0.49; «Copy Dart» en AccuMark 2024): clic en la pinza y clic en el borde de cualquier pieza. Se puede seguir poniendo más.</summary>
internal sealed class CopyDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int Ini = 0, Fin = 1;

    public override ToolInputs Inputs { get; } = new("Copiar pinza", ("Ini: dónde se pone (cm, vacío = con el ratón)", ""), ("Fin: dónde se pone (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Ini, "dónde se pone"), (DataField.Fin, "")],
        OptionTexts = ["Inclinada al revés, como en un espejo"],
    };

    public override string Hint => PickedPiece is null ? "Copiar pinza: haz clic en una pata de la pinza que se copia"
        : "Copiar pinza: haz clic en el borde donde va la otra, en esta pieza o en otra (Esc para acabar)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PickedPiece is null)
        {
            Cancel();
            PickDart(screenPx);
            return;
        }
        if (EdgePlace(screenPx, worldMm, Ini, Fin, null) is not { } to) return;
        var from = (Picked!.Value.PieceId, PickedDart);
        if (!Run(() => Make(Doc, to.PieceId, to.Place))) return;
        Tell("Pinza copiada. Haz clic en otro borde para poner otra igual.");
        // Al poner otra en la misma pieza, la copiada puede cambiar de número.
        if (Doc.FindPiece(from.PieceId) is { } piece && piece.Darts.ToList().FindIndex(d => d.ApexPointId == from.PickedDart.ApexPointId) is var index and >= 0) Pick(from.PieceId, index);
        else Cancel();
    }

    private ICommand Make(PatternDocument doc, int pieceId, LinePlace place) =>
        Darts.Copy(doc, Picked!.Value.PieceId, Picked.Value.Index, pieceId, place.LineId, place.At, Inputs.Option);

    public override double? Live(DataField field) => PickedPiece is not null ? LivePlace(field) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowDart(dc, v);
        if (PickedPiece is null || Editor.HitPieceEdge(MouseScreen, Mouse, v) is not { } edge) return;
        try
        {
            var place = PlaceOn(edge.Line, MouseScreen, Mouse, Ini, Fin);
            Preview.Marker(dc, v, place.At);
            Ghost(dc, v, $"{Picked}|{edge.Piece.Id}|{place}|{Inputs.Option}", d => Make(d, edge.Piece.Id, place));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Repartir pinza («Distribute Same Line»): clic en la pinza, clic en cada sitio de su misma línea y terminar.</summary>
internal sealed class SpreadDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int Total = 0, Ini = 1, Fin = 2;

    private readonly List<Vec2> places = [];

    public override ToolInputs Inputs { get; } = new("Repartir pinza", ("Cuánto se reparte en total (cm, o con % detrás)", "50 %"), (IniLabel, ""), (FinLabel, ""))
    {
        Map = [null, (DataField.Ini, "dónde se abre"), (DataField.Fin, "")],
        ButtonText = "Aplicar",
    };

    public override bool UsesFinish => true;

    public override string Hint => PickedPiece is null
        ? "Repartir pinza: haz clic en una pata de la pinza"
        : places.Count == 0
            ? "Repartir pinza: haz clic en su misma línea, donde se abre la pinza nueva (o varias)"
            : "Repartir pinza: otra pinza nueva, o «Aplicar» o Intro para terminar (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PickedPiece is not { } piece)
        {
            Cancel();
            PickDart(screenPx);
            return;
        }
        if (EdgePlace(screenPx, worldMm, Ini, Fin, piece.Id) is not { } edge) return;
        if (!Try(() => Check(edge.Place.At))) return;
        places.Add(edge.Place.At);
        Inputs.Values[Ini] = Inputs.Values[Fin] = "";
    }

    /// <summary>Si ese sitio no vale, lo dice ya, sin esperar al final.</summary>
    private void Check(Vec2 at)
    {
        var copy = Doc.CloneForPreview();
        Make(copy, [.. places, at]).Do(copy);
    }

    private ICommand Make(PatternDocument doc, IReadOnlyList<Vec2> at)
    {
        var (piece, index) = Picked!.Value;
        if (Inputs.IsEmpty(Total)) throw new ArgumentException("Escribe cuánto se reparte: una medida (1,5) o un porcentaje (50 %).");
        var (percent, mm) = Amount(Inputs, Total);
        if (percent is <= 0 or > 100) throw new ArgumentException("El porcentaje debe estar entre 0 y 100.");
        var pc = doc.FindPiece(piece)!;
        return Darts.Spread(doc, piece, index, at, mm ?? DartGeometry.Shape(doc, pc, pc.Darts[index]).MouthMm * percent!.Value / 100);
    }

    public override void Submit() => Finish();

    public override void Finish()
    {
        if (PickedPiece is not { } piece || places.Count == 0)
        {
            Say("Elige la pinza y, en su misma línea, dónde se abre cada pinza nueva.");
            return;
        }
        if (!Run(() => Make(Doc, places))) return;
        Editor.SelectPiece(piece.Id);
        Cancel();
    }

    public override void Cancel()
    {
        base.Cancel();
        places.Clear();
    }

    public override double? Live(DataField field) => PickedPiece is null ? null : LivePlace(field);

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowDart(dc, v);
        if (PickedPiece is not { } piece) return;
        foreach (var p in places) Preview.Marker(dc, v, p);
        var all = places.ToList();
        try
        {
            if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is { } edge && edge.Piece.Id == piece.Id)
            {
                var at = PlaceOn(edge.Line, MouseScreen, Mouse, Ini, Fin).At;
                Preview.Marker(dc, v, at);
                if (all.All(q => q.DistanceTo(at) >= 1)) all.Add(at);
            }
        }
        catch (ArgumentException)
        {
        }
        if (all.Count > 0) Ghost(dc, v, $"{Picked}|{string.Join(";", all)}", d => Make(d, all));
    }
}

/// <summary>Juntar pinzas («Combine Same Line» y «Combine Diff Line»): clic en la que se cierra y clic en la que se queda con las dos.</summary>
internal sealed class CombineDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int Way = 0, Length = 1;
    private const int AskPivot = 0, AskHold = 1;

    private Vec2? pivot;
    private Vec2? hold;

    public override ToolInputs Inputs { get; } = new("Juntar pinzas", ("Dónde está la otra", "0"), ("Largo final (cm, vacío = el de la que se queda)", ""))
    {
        Map = [null, (DataField.Dist, "largo final")],
        Choices = [(Way, () => ["En la misma línea (se mueve)", "En otra línea (gira)"])],
        OptionTexts = ["Al girar: elegir el punto de giro (si no, la punta de la primera)", "Al girar: elegir la línea que no se mueve"],
        ShowOptionIf = [(AskPivot, x => x.Choice(Way) == 1), (AskHold, x => x.Choice(Way) == 1)],
    };

    private bool Rotate => Inputs.Choice(Way) == 1;
    private bool NeedPivot => Rotate && Inputs.Options[AskPivot] && pivot is null;
    private bool NeedHold => Rotate && Inputs.Options[AskHold] && hold is null;

    public override string Hint => PickedPiece is null ? "Juntar pinzas: haz clic en la pinza que se cierra"
        : NeedPivot ? "Juntar pinzas: haz clic en el punto de giro (se pega al centro de la pinza)"
        : NeedHold ? "Juntar pinzas: haz clic en la línea del borde que no se mueve"
        : "Juntar pinzas: haz clic en la pinza que se queda con el ancho de las dos (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PickedPiece is not { } piece)
        {
            Cancel();
            PickDart(screenPx);
            return;
        }
        if (NeedPivot)
        {
            pivot = PivotAt(Cursor, true);
            return;
        }
        if (NeedHold)
        {
            if (Editor.HitPieceEdge(screenPx, worldMm, View) is { } edge && edge.Piece.Id == piece.Id) hold = worldMm;
            else Say("Haz clic en el borde de la misma pieza.");
            return;
        }
        if (Target(screenPx) is not { } into)
        {
            Say("Haz clic en una pata de otra pinza de la misma pieza.");
            return;
        }
        if (!Run(() => Make(Doc, into))) return;
        Editor.SelectPiece(piece.Id);
        Cancel();
    }

    private int? Target(Vec2 screenPx) =>
        DartPick.Hit(Editor, screenPx, View) is { } hit && hit.PieceId == Picked!.Value.PieceId && hit.Index != Picked.Value.Index ? hit.Index : null;

    private ICommand Make(PatternDocument doc, int into) =>
        Darts.Combine(doc, Picked!.Value.PieceId, Picked.Value.Index, into, Rotate, EditRun.OptionalMm(Inputs, Length), pivot, hold);

    public override void Cancel()
    {
        base.Cancel();
        (pivot, hold) = (null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowDart(dc, v);
        if (PickedPiece is not { } piece) return;
        if (pivot is { } g) Preview.Marker(dc, v, g);
        if (NeedPivot) Preview.Marker(dc, v, PivotAt(Cursor, true));
        else if (NeedHold) GlowEdge(dc, v);
        else if (Target(MouseScreen) is int into)
        {
            DartPick.HighlightLegs(dc, v, Doc, piece.Darts[into]);
            Ghost(dc, v, $"{Picked}|{into}|{pivot}|{hold}", d => Make(d, into));
        }
    }
}

/// <summary>
/// Pinza con holgura («Add Dart With Fullness»): clic donde se abre, clic en la punta y clic en el otro borde, hasta donde se corta. El
/// ancho se escribe (en cm o en grados) o lo da un clic más.
/// </summary>
internal sealed class DartFullnessTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int Width = 0, Angle = 1, Ini = 2, Fin = 3;
    private const int Marks = 0, Other = 1, PressB = 2;

    private (int PieceId, Vec2 At)? opening;
    private Vec2? apex;
    private Vec2? slash;
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Pinza con holgura",
            ("Ancho de la pinza (cm, vacío = con el ratón)", ""), ("Ancho en grados (°, vacío = con el ratón)", ""),
            ("Ini: sitio en la línea (cm, vacío = con el ratón)", ""), ("Fin: sitio en la línea (cm, vacío = con el ratón)", ""))
        {
            Map = [(DataField.Dist, "ancho"), (DataField.Ang, "ancho en grados"), (DataField.Ini, "la abertura o el corte"), (DataField.Fin, "")],
            OptionTexts = ["Con marcas (dos piquetes en el borde y un taladro en la punta)", "Se mueve la otra parte de la pieza", "Plancharla hacia el otro lado"],
        };
        made.Options[Marks] = true;
        return made;
    }

    protected override bool AtStart => opening is null;

    protected override bool IsDrawn => slash is not null;

    public override string Hint => opening is null ? "Pinza con holgura: haz clic en el borde, donde se abre la pinza"
        : apex is null ? "Pinza con holgura: haz clic en la punta de la pinza, dentro de la pieza"
        : slash is null ? "Pinza con holgura: haz clic en el otro borde, hasta donde se corta la pieza"
        : "Pinza con holgura: aleja el ratón de la abertura y haz clic para dar el ancho (o escríbelo) · Esc cancela";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (opening is { } first && Doc.FindPiece(first.PieceId) is null) Cancel();
        if (opening is null)
        {
            if (EdgePlace(screenPx, worldMm, Ini, Fin, null) is not { } edge) return;
            opening = (edge.PieceId, edge.Place.At);
            Inputs.Values[Ini] = Inputs.Values[Fin] = "";
            Editor.SelectPiece(edge.PieceId);
            return;
        }
        var o = opening.Value;
        if (apex is null)
        {
            if (Doc.PieceAt(Cursor)?.Id != o.PieceId) Say("Haz clic dentro de la misma pieza.");
            else apex = Cursor;
            return;
        }
        var fresh = slash is null;
        if (fresh)
        {
            if (EdgePlace(screenPx, worldMm, Ini, Fin, o.PieceId) is not { } edge) return;
            slash = edge.Place.At;
            Inputs.Values[Ini] = Inputs.Values[Fin] = "";
            if (Inputs.IsEmpty(Width) && Inputs.IsEmpty(Angle)) return;
        }
        var at = Mouse;
        if (Run(() => Make(Doc, slash!.Value, at)))
        {
            Editor.SelectPiece(o.PieceId);
            Cancel();
        }
        else if (fresh) slash = null;
    }

    private ICommand Make(PatternDocument doc, Vec2 to, Vec2 mouse)
    {
        var o = opening!.Value;
        double? width = EditRun.OptionalMm(Inputs, Width);
        double? angle = Inputs.IsEmpty(Angle) || width is not null ? null : EditRun.Number(Inputs, Angle);
        if (width is null && angle is null) width = o.At.DistanceTo(mouse);
        return Darts.WithFullness(doc, o.PieceId, o.At, apex!.Value, to, width, angle, Inputs.Options[Other],
            Inputs.Options[PressB] ? DartPress.TowardB : DartPress.TowardA, Inputs.Options[Marks]);
    }

    public override void Cancel()
    {
        base.Cancel();
        (opening, apex, slash) = (null, null, null);
    }

    public override double? Live(DataField field) =>
        opening is { } o && slash is not null ? field == DataField.Dist ? o.At.DistanceTo(Mouse) : null
        : opening is null || apex is not null ? LivePlace(field) : null;

    public override Vec2? Anchor => slash is null ? null : opening?.At;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (opening is not { } o)
        {
            if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not null) MarkPlace(dc, v, Ini, Fin);
            return;
        }
        Preview.Marker(dc, v, o.At);
        Preview.Polyline(dc, v, apex is { } a ? [o.At, a, slash ?? Cursor] : [o.At, Cursor], Preview.Pen);
        if (apex is null)
        {
            Preview.LabelAt(dc, v, Cursor, $"Largo {Cm(o.At.DistanceTo(Cursor))}");
            return;
        }
        var typed = !Inputs.IsEmpty(Width) || !Inputs.IsEmpty(Angle);
        if (slash is null) MarkPlace(dc, v, Ini, Fin);
        if (slash is null && !typed) return;
        try
        {
            var to = slash;
            if (to is null && Editor.HitPieceEdge(MouseScreen, Mouse, v) is { } edge) to = PlaceOn(edge.Line, MouseScreen, Mouse, Ini, Fin).At;
            if (to is not { } end) return;
            var mouse = Mouse;
            Ghost(dc, v, $"{o}|{apex}|{end}|{(typed ? default : mouse)}", d => Make(d, end, mouse));
            if (!typed) Preview.LabelAt(dc, v, Mouse, $"Ancho {Cm(o.At.DistanceTo(Mouse))}");
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Igualar patas («Equal Dart Legs»): clic en la punta, el largo medio; clic en una pata, la otra se iguala a ella.</summary>
internal sealed class EqualDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private static readonly ToolInputs None = new("Igualar patas");

    public override ToolInputs Inputs => None;

    protected override bool HasInputs => false;

    public override string Hint => "Igualar patas: haz clic en la punta de la pinza (las dos, al largo medio) o en la pata que debe quedarse como está";

    private (int PieceId, int Index, DartEqualize Mode)? Under(Vec2 screenPx)
    {
        if (DartPick.Hit(Editor, screenPx, View) is not { } hit) return null;
        var dart = Doc.FindPiece(hit.PieceId)!.Darts[hit.Index];
        double To(int leg) => Polyline.Closest(Doc.LinePolyline(Doc.FindLine(leg)!).Select(View.WorldToScreen).ToArray(), screenPx).Distance;
        var mode = View.WorldToScreen(Doc.FindPoint(dart.ApexPointId)!.Position).DistanceTo(screenPx) <= 12 ? DartEqualize.Average
            : To(dart.LegALineId) <= To(dart.LegBLineId) ? DartEqualize.KeepA : DartEqualize.KeepB;
        return (hit.PieceId, hit.Index, mode);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx) is not { } u)
        {
            Say("Haz clic en la punta o en una pata de una pinza.");
            return;
        }
        if (!Run(() => Darts.Equalize(Doc, u.PieceId, u.Index, u.Mode))) return;
        Editor.SelectPiece(u.PieceId);
        var piece = Doc.FindPiece(u.PieceId)!;
        var s = DartGeometry.Shape(Doc, piece, piece.Darts[u.Index]);
        Tell($"Las dos patas miden {Cm(s.Apex.DistanceTo(s.MouthA))}.");
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Under(MouseScreen) is not { } u) return;
        var piece = Doc.FindPiece(u.PieceId)!;
        var dart = piece.Darts[u.Index];
        if (u.Mode == DartEqualize.Average) DartPick.HighlightLegs(dc, v, Doc, dart);
        else Glow(dc, v, u.Mode == DartEqualize.KeepA ? dart.LegALineId : dart.LegBLineId);
        Ghost(dc, v, $"{u}", d => Darts.Equalize(d, u.PieceId, u.Index, u.Mode));
        var s = DartGeometry.Shape(Doc, piece, dart);
        Preview.LabelAt(dc, v, Mouse, $"Patas {Cm(s.Apex.DistanceTo(s.MouthA))} y {Cm(s.Apex.DistanceTo(s.MouthB))}");
    }
}

/// <summary>
/// Cerrar o abrir pinza («Fold/Close Dart End» y «Open Dart»): clic en la pata hacia la que se dobla y se cierra; clic en una cerrada y se
/// abre.
/// </summary>
internal sealed class FoldDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int Number = 0;
    private const int FoldLine = 0, DrillHole = 1, WithNotches = 2, DropDrill = 3;

    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Cerrar o abrir pinza", ("Número de piquete", "0"))
        {
            Choices = [(Number, () => NotchHelp.Names(Editor))],
            OptionTexts = ["Con la línea de doblez", "Con el taladro en la punta", "Con dos piquetes en el borde", "Al abrirla, quitar el taladro"],
            ShowIf = [(Number, x => x.Options[WithNotches])],
        };
        made.Options[FoldLine] = made.Options[DrillHole] = made.Options[WithNotches] = true;
        return made;
    }

    public override bool HasPopup => false;

    public override string Hint => "Cerrar o abrir pinza: haz clic en la pata hacia la que se dobla y se cierra · clic en una pinza cerrada la abre";

    /// <summary>Lo que hace el clic ahí: cerrar esa pinza hacia esa pata o abrir la cerrada.</summary>
    private (int PieceId, int LegLineId, Func<PatternDocument, ICommand> Make)? Under(Vec2 screenPx, Vec2 worldMm)
    {
        if (DartPick.Hit(Editor, screenPx, View) is { } hit)
        {
            var dart = Doc.FindPiece(hit.PieceId)!.Darts[hit.Index];
            double To(int leg) => Polyline.Closest(Doc.LinePolyline(Doc.FindLine(leg)!), worldMm).Distance;
            var towardA = To(dart.LegALineId) <= To(dart.LegBLineId);
            return (hit.PieceId, towardA ? dart.LegALineId : dart.LegBLineId, d => Darts.Fold(d, hit.PieceId, hit.Index,
                towardA ? DartPress.TowardA : DartPress.TowardB, Inputs.Options[FoldLine], Inputs.Options[DrillHole], Inputs.Options[WithNotches], Inputs.Choice(Number) + 1));
        }
        foreach (var piece in Doc.PiecesInUse)
            if (Darts.FoldedNear(Doc, piece, worldMm) is { } near && near.Distance * View.PixelsPerMm <= 8)
                return (piece.Id, near.Dart.LegALineId, d => Darts.Unfold(d, piece.Id, worldMm, Inputs.Options[DropDrill]));
        return null;
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx, worldMm) is not { } u) Say("Haz clic en una pata de una pinza, abierta o cerrada.");
        else if (Run(() => u.Make(Doc))) Editor.SelectPiece(u.PieceId);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Under(MouseScreen, Mouse) is not { } u) return;
        Glow(dc, v, u.LegLineId);
        Ghost(dc, v, $"{u.PieceId}|{u.LegLineId}", u.Make);
    }
}
