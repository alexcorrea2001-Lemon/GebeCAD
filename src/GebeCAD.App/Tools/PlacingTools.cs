using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Base de las herramientas que colocan piezas (0.35): una pieza con un clic, o varias y luego Intro.</summary>
internal abstract class PlacingTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    protected const string SeveralOption = "Varias piezas a la vez (clic en cada una e Intro)";

    private readonly List<int> pieces = [];

    /// <summary>Ya están elegidas las piezas: los clics siguientes son para colocarlas.</summary>
    protected bool Ready { get; private set; }

    protected abstract bool Several { get; }

    public override bool UsesFinish => Several;

    protected IReadOnlyList<int> Pieces
    {
        get
        {
            pieces.RemoveAll(id => Doc.FindPiece(id) is null);
            return pieces;
        }
    }

    protected PieceEntity? Under(Vec2 screenPx, Vec2 worldMm) => Doc.PieceAt(worldMm) ?? Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece;

    /// <summary>Elige la pieza del clic. True si ya se puede seguir (con una sola pieza, enseguida).</summary>
    protected bool Pick(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx, worldMm) is not { } hit)
        {
            Say("Haz clic dentro de una pieza.");
            return false;
        }
        // Las de un grupo (0.48) van juntas.
        var together = PieceGroups.WithMates(Doc, [hit.Id]);
        if (Several && pieces.Contains(hit.Id))
        {
            pieces.RemoveAll(together.Contains);
            return false;
        }
        pieces.AddRange(together.Prepend(hit.Id).Except(pieces).ToArray());
        Editor.SelectPiece(hit.Id);
        if (!Several) Ready = true;
        return Ready;
    }

    /// <summary>Piezas a las que se aplica lo escrito: las elegidas o, si no hay, la seleccionada.</summary>
    protected IReadOnlyList<int> Targets() => Pieces.Count > 0 ? Pieces : Editor.SelectedPiece is { } one ? PieceGroups.WithMates(Doc, [one.Id]) : [];

    protected void Use(int pieceId)
    {
        pieces.AddRange(PieceGroups.WithMates(Doc, [pieceId]).Prepend(pieceId).Except(pieces).ToArray());
        Ready = true;
    }

    public override void Finish()
    {
        if (!Several || Ready) return;
        if (Pieces.Count == 0) Say("Haz clic en las piezas.");
        else Ready = true;
    }

    public override void Cancel()
    {
        pieces.Clear();
        Ready = false;
        Previews.Clear();
    }

    protected void GlowPieces(DrawingContext dc, ViewTransform v)
    {
        foreach (var id in Pieces)
            if (Doc.PieceSewLine(Doc.FindPiece(id)!) is { Count: > 0 } sew) Preview.Polyline(dc, v, [.. sew, sew[0]], Preview.Highlight);
    }

    /// <summary>Centro del rectángulo que ocupan las piezas elegidas.</summary>
    protected Vec2 Center(IReadOnlyList<int> ids)
    {
        var all = ids.SelectMany(id => Doc.PieceSewLine(Doc.FindPiece(id)!)).ToArray();
        return new Vec2((all.Min(p => p.X) + all.Max(p => p.X)) / 2, (all.Min(p => p.Y) + all.Max(p => p.Y)) / 2);
    }

    protected static double AngleOf(Vec2 from, Vec2 to) => Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI;

    protected static double Rounded(double degrees)
    {
        var a = Math.IEEERemainder(degrees, 360);
        return Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Math.Round(a / 15) * 15 : a;
    }
}

/// <summary>
/// Mover pieza (0.35: «Move Piece» y «Lock to Grid»): libre o con Δx y Δy, un punto suyo contra otro, o un punto suyo a la rejilla (o a unas
/// coordenadas). Varias a la vez y, si se quiere, girándolas después alrededor de ese punto.
/// </summary>
internal sealed class MovePieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : PlacingTool(editor, view, report, note)
{
    private const int X = 0, Y = 1, Way = 2, Angle = 3;
    private const int Many = 0, Turn = 1;
    private const int Free = 0, ToPoint = 1, ToGrid = 2;

    private Vec2? grab;
    private Vec2? pivot;
    private double? reference;

    public override ToolInputs Inputs { get; } = new("Mover pieza", ("Δx (cm)", ""), ("Δy (cm)", ""), ("Cómo", "0"), ("Giro después (°, vacío = con el ratón)", ""))
    {
        Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), null, (DataField.Ang, "giro después")],
        Choices = [(Way, () => ["Libre, o Δx y Δy", "Un punto suyo contra otro punto", "Un punto suyo a la rejilla"])],
        OptionTexts = [SeveralOption, "Girarla después alrededor de ese punto"],
        ShowIf = [(X, x => x.Choice(Way) != ToPoint), (Y, x => x.Choice(Way) != ToPoint), (Angle, x => x.Options[Turn])],
        ButtonText = "Aplicar",
    };

    protected override bool Several => Inputs.Options[Many];

    private int Mode => Inputs.Choice(Way);

    protected override bool AtStart => Mode == Free && !Several && !Ready && pivot is null;

    public override Vec2? Anchor => pivot ?? grab;

    public override string Hint => pivot is not null ? "Mover pieza: mueve el ratón alrededor del punto y haz clic para girarla (Mayús: de 15 en 15°), o escribe el giro · Esc la deja así"
        : Several && !Ready ? "Mover pieza: haz clic en cada pieza (otra vez la quita) y pulsa Intro"
        : grab is null ? Mode == Free ? "Mover pieza: haz clic dentro de la pieza (o arrástrala)" : "Mover pieza: haz clic en el punto de la pieza que se lleva a su sitio"
        : Mode switch
        {
            ToPoint => "Mover pieza: haz clic en el punto donde tiene que quedar (Esc cancela)",
            ToGrid => "Mover pieza: haz clic cerca del cruce de la rejilla donde va, o escribe X e Y y pulsa Intro · Esc cancela",
            _ => "Mover pieza: haz clic donde va (Mayús: horizontal o vertical), o escribe Δx y Δy y pulsa Intro · Esc cancela",
        };

    public override double? Live(DataField field)
    {
        if (pivot is { } p) return field == DataField.Ang && reference is double r ? Rounded(AngleOf(p, Mouse) - r) : null;
        if (grab is not { } g) return null;
        if (Mode == ToGrid) return field switch { DataField.X => Target(Mouse).X, DataField.Y => Target(Mouse).Y, _ => null };
        var d = Target(Mouse) - g;
        return field switch { DataField.X => d.X, DataField.Y => d.Y, _ => null };
    }

    private Vec2 Target(Vec2 at)
    {
        if (Mode == ToPoint) return Cursor;
        var mouse = Mode == ToGrid ? PiecePlacing.GridPoint(at, Editor.GridStepMm)
            : Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && grab is { } g ? Editor.ConstrainAngle(g, at) : at;
        try
        {
            var (x, y) = (EditRun.OptionalMm(Inputs, X), EditRun.OptionalMm(Inputs, Y));
            if (grab is not { } from || (x is null && y is null)) return mouse;
            // Lo escrito manda también en el dibujo y en el clic (0.53). A la rejilla son coordenadas; si no, lo que se mueve.
            return Mode == ToGrid ? new Vec2(x ?? from.X, y ?? from.Y) : from + DataEntry.Offset(x, y, default);
        }
        catch (ArgumentException)
        {
            return mouse;
        }
    }

    /// <summary>Lo que gira después: lo escrito o lo que marca el ratón (null si todavía no se ha separado del punto).</summary>
    private double? TurnAt(Vec2 center, Vec2 at) =>
        !Inputs.IsEmpty(Angle) ? EditRun.Number(Inputs, Angle) : reference is double r ? Rounded(AngleOf(center, at) - r) : null;

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (pivot is { } center)
        {
            Try(() => TurnTo(center, TurnAt(center, worldMm) ?? 0));
            return;
        }
        if (Ready && Pieces.Count == 0) Cancel();
        if (!Ready && !Pick(screenPx, worldMm)) return;
        if (grab is not { } g)
        {
            grab = Mode == Free ? worldMm : Cursor;
            return;
        }
        Apply(Pieces, Target(worldMm) - g, Target(worldMm));
    }

    public override void Submit()
    {
        if (pivot is { } center)
        {
            if (Inputs.IsEmpty(Angle)) Say("Escribe el giro, o haz clic para girarla con el ratón.");
            else Try(() => TurnTo(center, EditRun.Number(Inputs, Angle)));
            return;
        }
        if (Several && !Ready)
        {
            Finish();
            return;
        }
        var ids = Targets();
        if (ids.Count == 0) Say("Primero haz clic dentro de la pieza.");
        else if (Inputs.IsEmpty(X) && Inputs.IsEmpty(Y)) Say(Mode == ToGrid ? "Escribe X e Y, o haz clic en el lienzo." : "Escribe Δx y Δy, o haz clic en el lienzo donde va la pieza.");
        else if (Mode == ToPoint) Say("Haz clic en el punto donde tiene que quedar.");
        else if (Mode == ToGrid)
        {
            if (grab is not { } g) Say("Primero haz clic en el punto de la pieza que va a esas coordenadas.");
            else Try(() =>
            {
                var to = new Vec2(EditRun.OptionalMm(Inputs, X) ?? g.X, EditRun.OptionalMm(Inputs, Y) ?? g.Y);
                Apply(ids, to - g, to);
            });
        }
        else Try(() =>
        {
            var delta = new Vec2(EditRun.OptionalMm(Inputs, X) ?? 0, EditRun.OptionalMm(Inputs, Y) ?? 0);
            Apply(ids, delta, (grab ?? Center(ids)) + delta);
        });
    }

    public override void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (!Several && Pieces.Count == 0 && Doc.PieceAt(worldMm) is { } hit) Use(hit.Id);
        Submit();
    }

    private void Apply(IReadOnlyList<int> ids, Vec2 delta, Vec2 end)
    {
        var moved = ids.ToArray();
        // El punto ya está donde tiene que estar: con «Girarla después», se pasa a girar.
        var stays = delta.Length <= LineEdits.SameSpotMm && Inputs.Options[Turn];
        if (!stays && !Run(() => PiecePlacing.Move(Doc, moved, delta))) return;
        Cancel();
        if (!Inputs.Options[Turn]) return;
        foreach (var id in moved) Use(id);
        pivot = end;
        if (!Inputs.IsEmpty(Angle)) Try(() => TurnTo(end, EditRun.Number(Inputs, Angle)));
    }

    private void TurnTo(Vec2 center, double degrees)
    {
        var ids = Pieces.ToArray();
        if (Math.Abs(degrees) < 0.01 || Run(() => PiecePlacing.Rotate(Doc, ids, degrees, center))) Cancel();
    }

    public override void Cancel()
    {
        base.Cancel();
        (grab, pivot, reference) = (null, null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowPieces(dc, v);
        var ids = Pieces.ToArray();
        if (ids.Length == 0) return;
        if (pivot is { } center)
        {
            // El giro cuenta desde donde está el ratón cuando se separa un poco del punto.
            if (reference is null && v.WorldToScreen(center).DistanceTo(MouseScreen) > 12) reference = AngleOf(center, Mouse);
            Preview.Marker(dc, v, center);
            Preview.Polyline(dc, v, [center, Mouse], Preview.Pen);
            var turn = 0.0;
            try
            {
                turn = TurnAt(center, Mouse) ?? 0;
            }
            catch (ArgumentException)
            {
            }
            if (Math.Abs(turn) < 0.05) return;
            Ghost(dc, v, $"g{center}|{turn:0.##}", d => PiecePlacing.Rotate(d, ids, turn, center));
            Preview.LabelAt(dc, v, Mouse, $"Giro {PieceMoves.DescribeTurn(turn)}");
            return;
        }
        if (grab is not { } g) return;
        if (Mode != Free) Preview.Marker(dc, v, g);
        var to = Target(Mouse);
        if (Mode != Free) Preview.Marker(dc, v, to);
        var delta = to - g;
        if (delta.Length <= LineEdits.SameSpotMm) return;
        Ghost(dc, v, $"{delta.X:0.##}|{delta.Y:0.##}", d => PiecePlacing.Move(d, ids, delta));
        Preview.LabelAt(dc, v, Mouse, Mode == ToGrid ? $"X {Units.Format(to.X)}  Y {Units.Format(to.Y)} {Units.Symbol}" : $"Δx {Units.Format(delta.X)}  Δy {Units.Format(delta.Y)} {Units.Symbol}");
    }
}

/// <summary>
/// Girar pieza (0.35: «Rotate Piece»): con el ratón, por ángulo, por distancia, a pasos fijos o hasta alinear un punto en horizontal o en
/// vertical; alrededor de su centro o de un punto. Una o varias.
/// </summary>
internal sealed class RotatePieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : PlacingTool(editor, view, report, note)
{
    private const int Angle = 0, Dist = 1, Step = 2, Align = 3;
    private const int ToGrain = 0, Many = 1, AskPivot = 2, Clockwise = 3;

    private static readonly double[] Steps = [0, 15, 30, 45, 90, 180];

    private Vec2? pivot;
    private double? reference;

    public override ToolInputs Inputs { get; } = new("Girar pieza",
        ("Ángulo (°, + antihorario, − horario; vacío = con el ratón)", ""),
        ("Distancia que recorre el punto de referencia (cm)", ""),
        ("Paso fijo", "0"),
        ("Alinear el punto de referencia", "0"))
    {
        Map = [(DataField.Ang, "giro"), (DataField.Dist, "lo que recorre el punto de referencia"), null, null],
        Choices = [(Step, () => ["No", "15°", "30°", "45°", "90°", "180°"]), (Align, () => ["No", "En horizontal con el de giro", "En vertical con el de giro"])],
        OptionTexts = ["El ángulo es dónde queda el hilo (desde la horizontal), no cuánto gira", SeveralOption, "Elegir el punto de giro (si no, el centro)", "Paso fijo en el sentido del reloj"],
        // Con un paso fijo ya se sabe cuánto gira; al alinear, lo dice el punto de referencia (0.53).
        ShowIf = [(Angle, x => x.Choice(Step) == 0 && x.Choice(Align) == 0), (Dist, x => x.Choice(Step) == 0 && x.Choice(Align) == 0), (Align, x => x.Choice(Step) == 0)],
        ShowOptionIf = [(Clockwise, x => x.Choice(Step) > 0), (ToGrain, x => x.Choice(Step) == 0 && x.Choice(Align) == 0)],
        More = [Dist, Align],
        MoreOptions = [ToGrain],
        ButtonText = "Aplicar",
    };

    protected override bool Several => Inputs.Options[Many];

    private double FixedStep => Steps[Math.Min(Inputs.Choice(Step), Steps.Length - 1)] * (Inputs.Options[Clockwise] ? -1 : 1);

    /// <summary>Hace falta señalar un punto de referencia: para alinearlo o para medir lo que recorre.</summary>
    private bool NeedsReference => Inputs.IsEmpty(Angle) && (Inputs.Choice(Align) > 0 || !Inputs.IsEmpty(Dist));

    protected override bool AtStart => !Several && !Ready;

    public override Vec2? Anchor => pivot;

    public override double? Live(DataField field) => field == DataField.Ang && pivot is { } p && reference is double r && !NeedsReference ? Rounded(AngleOf(p, Mouse) - r) : null;

    public override string Hint => Several && !Ready ? "Girar pieza: haz clic en cada pieza (otra vez la quita) y pulsa Intro"
        : !Ready ? "Girar pieza: haz clic dentro de la pieza"
        : pivot is null ? "Girar pieza: haz clic en el punto alrededor del que gira"
        : NeedsReference ? "Girar pieza: haz clic en el punto de referencia de la pieza (Esc cancela)"
        : "Girar pieza: mueve el ratón alrededor del punto marcado y haz clic (Mayús: de 15 en 15°), o escribe el ángulo y pulsa Intro · Esc cancela";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Ready && Pieces.Count == 0) Cancel();
        if (!Ready)
        {
            if (Pick(screenPx, worldMm)) PiecesReady(worldMm);
            return;
        }
        if (pivot is not { } center)
        {
            pivot = Cursor;
            if (FixedStep != 0) Apply(Pieces, FixedStep, Cursor);
            return;
        }
        if (NeedsReference)
        {
            Try(() => Apply(Pieces, Reference(Cursor, center), center));
            return;
        }
        if (!Inputs.IsEmpty(Angle)) ApplyWritten(Pieces, center);
        else if (reference is double r) Apply(Pieces, Rounded(AngleOf(center, worldMm) - r), center);
    }

    /// <summary>Lo que gira con el ángulo escrito: eso mismo o lo que falta para que el hilo quede así.</summary>
    private double Written(int pieceId)
    {
        var value = EditRun.Number(Inputs, Angle);
        return Inputs.Options[ToGrain] ? PieceMoves.TurnToGrain(GrainAngle(Doc.FindPiece(pieceId)!), value) : value;
    }

    private void ApplyWritten(IReadOnlyList<int> ids, Vec2 center) => Try(() =>
    {
        var turn = Written(ids[0]);
        if (Inputs.Options[ToGrain] && Math.Abs(turn) < 1e-9) Say($"El hilo ya está a {Normalize(GrainAngle(Doc.FindPiece(ids[0])!)):0.#}° de la horizontal.");
        else Apply(ids, turn, center);
    });

    private double Reference(Vec2 at, Vec2 center) => Inputs.Choice(Align) > 0
        ? PiecePlacing.AngleToAxis(center, at, Inputs.Choice(Align) == 1)
        : LineEdits.AngleForDistance(center, at, EditRun.Mm(Inputs, Dist));

    private void PiecesReady(Vec2 mouse)
    {
        if (Inputs.Options[AskPivot]) return;
        pivot = Center(Pieces);
        reference = Several ? null : AngleOf(pivot.Value, mouse);
        if (FixedStep != 0) Apply(Pieces, FixedStep, pivot.Value);
    }

    public override void Finish()
    {
        var before = Ready;
        base.Finish();
        if (!before && Ready) PiecesReady(Mouse);
    }

    public override void Submit()
    {
        if (Several && !Ready)
        {
            Finish();
            return;
        }
        var ids = Targets();
        if (ids.Count == 0) Say("Primero haz clic dentro de la pieza.");
        else if (Inputs.Options[AskPivot] && pivot is null) Say("Haz clic en el punto alrededor del que gira.");
        else if (FixedStep != 0) Apply(ids, FixedStep, pivot ?? Center(ids));
        else if (Inputs.IsEmpty(Angle)) Say(NeedsReference ? "Haz clic en el punto de referencia de la pieza." : "Escribe el ángulo, o gira la pieza con el ratón y haz clic.");
        else ApplyWritten(ids, pivot ?? Center(ids));
    }

    public override void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (!Several && Pieces.Count == 0 && Doc.PieceAt(worldMm) is { } hit) Use(hit.Id);
        Submit();
    }

    private void Apply(IReadOnlyList<int> pieces, double degrees, Vec2 center)
    {
        var ids = pieces.ToArray();
        if (!Run(() => PiecePlacing.Rotate(Doc, ids, degrees, center)))
        {
            if (FixedStep != 0) Cancel();
            return;
        }
        // #56: dice cuánto se ha girado, en qué sentido, sobre qué punto y cómo queda el hilo.
        var turned = Doc.FindPiece(ids[0])!;
        Tell($"Girada {PieceMoves.DescribeTurn(degrees)} sobre {(Inputs.Options[AskPivot] ? "el punto" : "su centro")} (X {Units.Format(center.X)} · Y {Units.Format(center.Y)} {Units.Symbol}). Hilo a {Normalize(GrainAngle(turned)):0.#}° de la horizontal.");
        Cancel();
    }

    /// <summary>Ángulo del hilo respecto a la horizontal (grados, antihorario).</summary>
    internal static double GrainAngle(PieceEntity piece) => AngleOf(piece.GrainStart, piece.GrainEnd);

    /// <summary>Ángulo entre -180° y 180°.</summary>
    internal static double Normalize(double degrees) => Math.IEEERemainder(degrees, 360);

    public override void Cancel()
    {
        base.Cancel();
        (pivot, reference) = (null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (!Ready)
        {
            GlowPieces(dc, v);
            // Antes de girar: cómo está ahora (hilo respecto a la horizontal).
            if (Doc.PieceAt(Mouse) is not { } under) return;
            Preview.LabelAt(dc, v, Mouse, $"Hilo a {Normalize(GrainAngle(under)):0.#}° de la horizontal");
            // Con un paso fijo, el clic ya la gira: se ve antes (0.53).
            if (FixedStep == 0 || Several || Inputs.Options[AskPivot]) return;
            var all = PieceGroups.WithMates(Doc, [under.Id]).Prepend(under.Id).Distinct().ToArray();
            var middle = Center(all);
            Ghost(dc, v, $"{under.Id}|{FixedStep}", d => PiecePlacing.Rotate(d, all, FixedStep, middle));
            return;
        }
        var ids = Pieces.ToArray();
        if (ids.Length == 0) return;
        GlowPieces(dc, v);
        if (pivot is not { } center)
        {
            Preview.Marker(dc, v, Cursor);
            var around = Cursor;
            if (FixedStep != 0) Ghost(dc, v, $"{around}|{FixedStep}", d => PiecePlacing.Rotate(d, ids, FixedStep, around));
            return;
        }
        // #56: el centro de giro, marcado y con su nombre, y una línea hasta el ratón.
        Preview.Marker(dc, v, center);
        Preview.LabelAt(dc, v, center, Inputs.Options[AskPivot] ? "Punto de giro" : "Centro de giro");
        Preview.Polyline(dc, v, [center, NeedsReference ? Cursor : Mouse], Preview.Pen);
        double turn;
        if (NeedsReference)
        {
            try
            {
                turn = Reference(Cursor, center);
            }
            catch (ArgumentException)
            {
                return;
            }
        }
        else
        {
            if (reference is null && v.WorldToScreen(center).DistanceTo(MouseScreen) > 12) reference = AngleOf(center, Mouse);
            try
            {
                if (!Inputs.IsEmpty(Angle)) turn = Written(ids[0]);
                else if (reference is double r) turn = Rounded(AngleOf(center, Mouse) - r);
                else return;
            }
            catch (ArgumentException)
            {
                return;
            }
        }
        if (Math.Abs(turn) < 0.05) return;
        Ghost(dc, v, $"{center}|{turn:0.##}", d => PiecePlacing.Rotate(d, ids, turn, center));
        Preview.LabelAt(dc, v, Mouse, $"Giro {PieceMoves.DescribeTurn(turn)} · hilo a {Normalize(GrainAngle(Doc.FindPiece(ids[0])!) + turn):0.#}° de la horizontal");
    }
}

/// <summary>Invertir pieza (0.35: «Flip Piece»): izquierda ↔ derecha, arriba ↔ abajo, o sobre una de sus líneas.</summary>
internal sealed class FlipPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Horizontal = 0, Vertical = 1, AboutLine = 2;

    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= Make();

    private static ToolInputs Make()
    {
        var made = new ToolInputs("Invertir pieza") { OptionTexts = ["Izquierda ↔ derecha", "Arriba ↔ abajo", "Sobre una de sus líneas (en vez de lo anterior)"] };
        made.Options[Horizontal] = true;
        return made;
    }

    public override bool HasPopup => false;

    public override string Hint => Inputs.Options[AboutLine]
        ? "Invertir pieza: haz clic en la línea de la pieza sobre la que se da la vuelta (del borde o de dentro)"
        : "Invertir pieza: elige a la derecha cómo darle la vuelta y haz clic dentro de la pieza";

    private (int Piece, Func<PatternDocument, ICommand> Make)? Under(Vec2 screenPx, Vec2 worldMm)
    {
        if (Inputs.Options[AboutLine])
        {
            if (Editor.HitLine(screenPx, View) is not { } line) return null;
            var owner = Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece ?? Doc.PiecesInUse.FirstOrDefault(p => p.UsesInternal(line.Id));
            return owner is null ? null : (owner.Id, d => PieceGroups.Together(d, owner.Id, PiecePlacing.FlipAbout(d, owner.Id, line.Id)));
        }
        var (h, v) = (Inputs.Options[Horizontal], Inputs.Options[Vertical]);
        return Doc.PieceAt(worldMm) is { } piece ? (piece.Id, d => PieceGroups.Together(d, piece.Id, PieceMoves.Flip(d, piece.Id, h, v))) : null;
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx, worldMm) is not { } u) Say(Inputs.Options[AboutLine] ? "Haz clic en una línea de una pieza." : "Haz clic dentro de una pieza.");
        else if (Run(() => u.Make(Doc))) Editor.SelectPiece(u.Piece);
    }

    public override void Cancel() => Previews.Clear();

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Under(MouseScreen, Mouse) is not { } u || (!Inputs.Options[AboutLine] && !Inputs.Options[Horizontal] && !Inputs.Options[Vertical])) return;
        var line = Inputs.Options[AboutLine] ? Editor.HitLine(MouseScreen, v)?.Id : null;
        Glow(dc, v, line);
        Ghost(dc, v, $"{u.Piece}|{line}", u.Make);
    }
}

/// <summary>Realinear hilo: gira lo mínimo para dejar el hilo horizontal o vertical, o (0.35) devuelve la pieza a como estaba al crearla.</summary>
internal sealed class AlignGrainTool(Editor editor, Action<string> report) : ITool
{
    public ToolInputs Inputs { get; } = new("Realinear hilo") { OptionTexts = ["Hilo vertical (si no, horizontal)", "Volver a como estaba al crearla: deshace sus giros y volteos"] };

    public bool HasPopup => false;

    public string Hint => Inputs.Options[1]
        ? "Realinear hilo: haz clic dentro de la pieza para dejarla como estaba al crearla, sin moverla de sitio"
        : "Realinear hilo: haz clic dentro de la pieza para dejar su hilo recto";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.Document.PieceAt(worldMm) is not { } piece)
        {
            report("Haz clic dentro de una pieza.");
            return;
        }
        if (EditRun.Run(editor, () => PieceGroups.Together(editor.Document, piece.Id, Inputs.Options[1] ? PiecePlacing.BackToStart(editor.Document, piece.Id) : PieceMoves.AlignGrain(editor.Document, piece.Id, !Inputs.Option)), report, _ => { }))
            editor.SelectPiece(piece.Id);
    }
}

/// <summary>
/// Colocar y girar (como «Set and Rotate/Lock»): el sitio y la línea de la pieza que se queda, y el sitio que casa y otro punto de la que se
/// mueve. La pieza va con un sitio sobre el otro y se gira: el punto sobre la línea, con un ángulo o a una distancia de ella, con el ratón
/// o alineada.
/// </summary>
internal sealed class PlacePieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Angle = 0, Dist = 1, Ini = 2, Fin = 3, How = 4;
    private const int ByMouse = 1, Horizontal = 2, Vertical = 3;

    private Vec2? to;
    private Vec2? toDirection;
    private int? toLine;
    private int? pieceId;
    private Vec2? from;
    private Vec2? fromSet;

    public override ToolInputs Inputs { get; } = new("Colocar y girar",
        ("Ángulo con la línea (°, vacío = encima de ella)", ""), ("Distancia del punto a la línea (cm)", ""),
        ("Ini: sitio en la línea (cm, vacío = con el ratón)", ""), ("Fin: sitio en la línea (cm, vacío = con el ratón)", ""), ("Cómo queda girada", "0"))
    {
        Map = [(DataField.Ang, "ángulo con la línea"), (DataField.Dist, "del punto a la línea"), (DataField.Ini, "el sitio que casa"), (DataField.Fin, ""), null],
        Choices = [(How, () => ["Sobre la línea (o lo escrito)", "Girándola con el ratón", "Alineada en horizontal", "Alineada en vertical"])],
        ShowIf = [(Angle, x => x.Choice(How) == 0), (Dist, x => x.Choice(How) == 0)],
    };

    private int Mode => Inputs.Choice(How);

    private bool Aligns => Mode is Horizontal or Vertical;

    public override string Hint => to is null ? "Colocar y girar, paso 1: en la pieza que se queda quieta, haz clic en el sitio donde se juntan"
        : toDirection is null ? "Colocar y girar, paso 2: haz clic en la línea de esa pieza que pasa por ese sitio (con ella se miden el ángulo y la distancia)"
        : from is null ? "Colocar y girar, paso 3: en la pieza que se mueve, haz clic en el sitio que va encima"
        : fromSet is null ? "Colocar y girar, paso 4: haz clic en otro punto de esa pieza, el que va sobre la línea (Esc cancela)"
        : "Colocar y girar: mueve el ratón alrededor del sitio y haz clic (Mayús: de 15 en 15°) · Esc cancela";

    private static IEnumerable<int> LinesOf(PieceEntity piece) => piece.Edges.Select(e => e.LineId).Concat(piece.Internals.Select(i => i.LineId));

    private PieceEntity? OwnerOf(int lineId) => Doc.PiecesInUse.LastOrDefault(p => LinesOf(p).Contains(lineId));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (pieceId is int id && Doc.FindPiece(id) is null) Cancel();
        if (to is null)
        {
            to = Editor.HitLine(screenPx, View) is null ? Cursor : Site(screenPx, worldMm);
            // Alineada con X o Y no hace falta línea de referencia.
            if (to is not null && Aligns) toDirection = new Vec2(1, 0);
        }
        else if (toDirection is null)
        {
            if (Editor.HitLine(screenPx, View) is not { } line || Polyline.Closest(Doc.LinePolyline(line), to.Value).Distance >= 0.5)
            {
                Say("Haz clic en una línea que pase por el sitio donde se juntan.");
                return;
            }
            toLine = line.Id;
            toDirection = PiecePlacing.DirectionAt(Doc, line.Id, to.Value, worldMm);
        }
        else if (from is null)
        {
            var piece = Editor.HitLine(screenPx, View) is { } l ? OwnerOf(l.Id) : null;
            if (piece is null || (toLine is int still && LinesOf(piece).Contains(still)))
            {
                Say(piece is null ? "Haz clic en el borde (o en una línea de dentro) de la pieza que se mueve." : "Esa es la pieza que se queda quieta: haz clic en la otra.");
                return;
            }
            if (Site(screenPx, worldMm) is not { } at) return;
            (pieceId, from) = (piece.Id, at);
            Editor.SelectPiece(piece.Id);
        }
        else if (fromSet is null)
        {
            if (SetPoint(screenPx, worldMm) is not { } at)
            {
                Say("Haz clic en otro punto (o en una línea) de la pieza que se mueve.");
                return;
            }
            fromSet = at;
            if (Mode != ByMouse && !Try(() => Apply(Written()))) fromSet = null;
        }
        else Apply(ByMouseAngle());
    }

    private Vec2? SetPoint(Vec2 screenPx, Vec2 worldMm)
    {
        if (Doc.FindPiece(pieceId!.Value) is not { } piece) return null;
        var lines = LinesOf(piece).Select(id => Doc.FindLine(id)!).ToArray();
        var at = Editor.HitPoint(screenPx, View) is { } p && lines.Any(l => l.Uses(p.Id)) ? p.Position
            : Editor.HitLine(screenPx, View) is { } line && lines.Any(l => l.Id == line.Id) ? Polyline.Closest(Doc.LinePolyline(line), worldMm).Point : (Vec2?)null;
        return at is { } q && q.DistanceTo(from!.Value) > 1 ? q : null;
    }

    private Vec2? Site(Vec2 screenPx, Vec2 worldMm)
    {
        LinePlace? place = PlaceUnder(screenPx, worldMm, Ini, Fin);
        if (place is null) return null;
        Inputs.Values[Ini] = Inputs.Values[Fin] = "";
        return place.Value.At;
    }

    private double Reach => from!.Value.DistanceTo(fromSet!.Value);

    private double Written() => !Inputs.IsEmpty(Angle) ? EditRun.Number(Inputs, Angle) : Inputs.IsEmpty(Dist) ? 0
        : PiecePlacing.AngleForGap(from!.Value.DistanceTo((fromSet ?? SetPoint(MouseScreen, Mouse))!.Value), EditRun.Mm(Inputs, Dist));

    private double ByMouseAngle()
    {
        var a = Math.IEEERemainder(AngleOf(Mouse - to!.Value) - AngleOf(toDirection!.Value), 360);
        return Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Math.Round(a / 15) * 15 : a;
    }

    private static double AngleOf(Vec2 v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;

    private ICommand Make(PatternDocument doc, Vec2 setPoint, double degrees)
    {
        var direction = setPoint - from!.Value;
        return PieceGroups.Together(doc, pieceId!.Value, Aligns
            ? PiecePlacing.Place(doc, pieceId!.Value, from.Value, direction, to!.Value, direction, PiecePlacing.AngleToAxis(Vec2.Zero, direction, Mode == Horizontal))
            : PiecePlacing.Place(doc, pieceId!.Value, from.Value, direction, to!.Value, toDirection!.Value, degrees));
    }

    private void Apply(double degrees)
    {
        var point = fromSet!.Value;
        if (Run(() => Make(Doc, point, degrees))) Cancel();
        else fromSet = null;
    }

    public override void Cancel()
    {
        (to, toDirection, toLine, pieceId, from, fromSet) = (null, null, null, null, null, null);
        Previews.Clear();
    }

    public override double? Live(DataField field) => fromSet is null ? null : field switch
    {
        DataField.Ang => ByMouseAngle(),
        DataField.Dist => PiecePlacing.GapForAngle(Reach, ByMouseAngle()),
        _ => null,
    };

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (pieceId is int id && Doc.FindPiece(id) is { } piece && Doc.PieceCutLine(piece) is { Count: > 0 } cut) Preview.Polyline(dc, v, [.. cut, cut[0]], Preview.Highlight);
        Glow(dc, v, toLine);
        if (to is { } b) Preview.Marker(dc, v, b);
        if (from is { } a) Preview.Marker(dc, v, a);
        if (to is null || (toDirection is not null && from is null)) MarkPlace(dc, v, Ini, Fin);
        if (to is not { } at || from is null) return;
        try
        {
            if (fromSet is { } ready)
            {
                var turn = ByMouseAngle();
                Preview.Marker(dc, v, ready);
                Preview.Polyline(dc, v, [at, Mouse], Preview.Pen);
                Ghost(dc, v, $"{at}|{turn:0.##}", d => Make(d, ready, turn));
                Preview.LabelAt(dc, v, Mouse, $"{turn:0.#}° · {Cm(PiecePlacing.GapForAngle(Reach, turn))}");
            }
            else if (SetPoint(MouseScreen, Mouse) is { } point)
            {
                Preview.Marker(dc, v, point);
                var degrees = Mode == ByMouse ? 0 : Written();
                Ghost(dc, v, $"{point}|{degrees}", d => Make(d, point, degrees));
            }
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Posiciones guardadas (0.35: «Define», «Use» y «Remove Position»): guardar con un nombre cómo están las piezas, volver a ponerlas así o quitarla.</summary>
internal sealed class PositionsTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : PlacingTool(editor, view, report, note)
{
    private const int What = 0, Saved = 1, Name = 2;
    private const int UseIt = 0, Save = 1, Remove = 2;

    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= new("Posiciones guardadas", ("Qué se hace", "1"), ("Posición", "0"), ("Nombre de la nueva (vacío = 1, 2…)", ""))
    {
        TextFields = [Name],
        Choices = [(What, () => ["Usar una guardada", "Guardar cómo están ahora", "Quitar una guardada"]), (Saved, () => Editor.Document.Positions.Count == 0 ? ["(todavía no hay ninguna)"] : [.. Editor.Document.Positions.Select(p => p.Name)])],
        OptionTexts = ["Solo las piezas en las que haga clic (si no, todas)"],
        ButtonText = "Aplicar",
        ShowIf = [(Saved, x => x.Choice(What) != Save), (Name, x => x.Choice(What) == Save)],
    };

    protected override bool Several => Inputs.Option;

    public override bool HasPopup => false;

    private int Mode => Inputs.Choice(What);

    private SavedPosition? Chosen => Inputs.Choice(Saved) is var i && i < Doc.Positions.Count ? Doc.Positions[i] : null;

    public override string Hint => (Mode switch
    {
        UseIt => "Posiciones: elige una a la derecha y pulsa «Aplicar»; las piezas vuelven a como estaban al guardarla",
        Save => "Posiciones: escribe un nombre y pulsa «Aplicar» para guardar cómo están colocadas las piezas",
        _ => "Posiciones: elige la que sobra y pulsa «Aplicar» (las piezas no se mueven)",
    }) + (Inputs.Option ? " · haz clic en las piezas que entran" : "");

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Inputs.Option) Pick(screenPx, worldMm);
        else Say("Pulsa «Aplicar», o marca «Solo las piezas en las que haga clic».");
    }

    public override void Finish() => Submit();

    private IReadOnlyList<int>? Only => Inputs.Option ? Pieces.ToArray() : null;

    public override void Submit()
    {
        if (Inputs.Option && Pieces.Count == 0)
        {
            Say("Haz clic en las piezas que entran.");
            return;
        }
        if (Mode == Save)
        {
            var name = Inputs.IsEmpty(Name) ? null : Inputs.Values[Name];
            if (!Run(() => PiecePlacing.SavePosition(Doc, name, Only ?? [.. Doc.PiecesOnTable.Select(p => p.Id)]))) return;
            var saved = name is null ? Doc.Positions[^1] : Doc.Positions.First(p => p.Name == name.Trim());
            Inputs.Values[Saved] = Doc.Positions.ToList().IndexOf(saved).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Inputs.Values[Name] = "";
            Tell($"Guardada la posición «{saved.Name}» con {saved.Poses.Count} pieza{(saved.Poses.Count == 1 ? "" : "s")}.");
        }
        else if (Chosen is not { } chosen)
        {
            Say("Todavía no hay ninguna posición guardada.");
            return;
        }
        else if (!Run(() => Mode == UseIt ? PiecePlacing.UsePosition(Doc, chosen.Name, Only) : PiecePlacing.RemovePosition(Doc, chosen.Name, Only))) return;
        else
        {
            if (Mode == Remove) Inputs.Values[Saved] = "0";
            Tell(Mode == UseIt ? $"Piezas en la posición «{chosen.Name}»." : $"Quitada la posición «{chosen.Name}».");
        }
        Cancel();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowPieces(dc, v);
        if (Mode == UseIt && Chosen is { } chosen && (!Inputs.Option || Pieces.Count > 0))
        {
            var only = Only;
            Ghost(dc, v, $"{chosen.Name}|{string.Join(",", only ?? [])}", d => PiecePlacing.UsePosition(d, chosen.Name, only));
        }
    }
}

/// <summary>Anclar pieza (0.35: «Anchor/Unanchor»): clic en una pieza la ancla o la suelta.</summary>
internal sealed class AnchorPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private static readonly ToolInputs None = new("Anclar pieza");

    public override ToolInputs Inputs => None;

    protected override bool HasInputs => false;

    public override string Hint => "Anclar pieza: haz clic en una pieza para que no se pueda mover, o en una anclada para soltarla";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if ((Doc.PieceAt(worldMm) ?? Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece) is not { } piece)
        {
            Say("Haz clic dentro de una pieza.");
            return;
        }
        if (Run(() => new AnchorPiecesCommand([piece.Id]))) Tell(Doc.IsAnchored(piece.Id) ? $"«{piece.Name}» está anclada: no se moverá." : $"«{piece.Name}» está suelta.");
    }

    public override void Cancel() { }
}
