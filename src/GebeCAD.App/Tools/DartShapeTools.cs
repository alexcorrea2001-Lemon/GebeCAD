using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Salida de pinza: clic en una pata de la pinza. Primero se igualan las patas al lado corto y
/// luego se dibuja el pico 4' cargando la pinza hacia su lado de planchado.
/// </summary>
internal sealed class DartCapTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private readonly PreviewCache previews = new();
    private Vec2 hoverScreen;

    public ToolInputs Inputs { get; } = MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var inputs = new ToolInputs("Salida de pinza") { OptionTexts = ["Igualar antes las patas a la más corta"] };
        inputs.Options[0] = true;
        return inputs;
    }

    public bool HasPopup => false;

    public string Hint => "Salida de pinza: haz clic en una pata de la pinza para dibujar su pico (el lado hacia el que se plancha se cambia en «Ajustar pinza»)";

    private ICommand Make(PatternDocument doc, (int PieceId, int Index) d) => Inputs.Options[0]
        ? new SequenceCommand("Salida de pinza",
            x => Darts.Equalize(x, d.PieceId, d.Index, DartEqualize.Shorter),
            x => Darts.Cap(x, d.PieceId, d.Index))
        : Darts.Cap(doc, d.PieceId, d.Index);

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (DartPick.Hit(editor, screenPx, view()) is not { } d)
        {
            report("Haz clic en una pata de una pinza.");
            return;
        }
        if (EditRun.Run(editor, () => Make(editor.Document, d), report, _ => { })) editor.SelectPiece(d.PieceId);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hoverScreen = screenPx;

    public void Cancel() => previews.Clear();

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (DartPick.Hit(editor, hoverScreen, v) is not { } d) return;
        DartPick.HighlightLegs(dc, v, editor.Document, editor.Document.FindPiece(d.PieceId)!.Darts[d.Index]);
        previews.Draw(dc, v, editor.Document, $"{d}|{Inputs.Options[0]}", x => Make(x, d));
    }
}

/// <summary>
/// Quitar pinza (0.37.1): sin más (el borde pasa recto y la pieza gana esa tela), o quitando su ancho en la esquina del costado, con lo que la
/// medida del borde no cambia.
/// </summary>
internal sealed class RemoveDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : DartStepTool(editor, view, report, note)
{
    private const int What = 0;

    public override ToolInputs Inputs { get; } = new("Quitar pinza", ("Qué se hace con su ancho", "0"))
    {
        Choices = [(What, () => ["Quitarlo en una esquina", "Nada: el borde pasa recto"])],
    };

    public override bool HasPopup => false;

    private bool Corner => Inputs.Choice(What) == 0;

    public override string Hint => PickedPiece is null || !Corner
        ? "Quitar pinza: haz clic en una pata de la pinza"
        : "Quitar pinza: haz clic en la esquina donde se quita su ancho, por ejemplo la del costado con la cintura (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (PickedPiece is not { } piece)
        {
            Cancel();
            if (!PickDart(screenPx) || Corner) return;
            var (id, index) = Picked!.Value;
            Run(() => Darts.Delete(Doc, id, index));
            Cancel();
            return;
        }
        if (Editor.HitPoint(screenPx, View) is not { } corner) Say("Haz clic en el punto de la esquina.");
        else if (Run(() => Darts.Remove(Doc, piece.Id, Picked!.Value.Index, corner.Id))) Cancel();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowDart(dc, v);
        if (!Corner)
        {
            if (DartPick.Hit(Editor, MouseScreen, v) is { } hit) Ghost(dc, v, $"{hit}", d => Darts.Delete(d, hit.PieceId, hit.Index));
            return;
        }
        if (PickedPiece is null || Editor.HitPoint(MouseScreen, v) is not { } corner) return;
        var (piece, index) = Picked!.Value;
        Preview.Marker(dc, v, corner.Position);
        Ghost(dc, v, $"{Picked}|{corner.Id}", d => Darts.Remove(d, piece, index, corner.Id));
    }
}

/// <summary>Pinza de doble punta: clic en el centro, dentro de la pieza, y sus dos largos, escritos o con el ratón.</summary>
internal sealed class DiamondDartTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Width = 0, First = 1, Second = 2, Way = 3, Inside = 4;

    private (int PieceId, Vec2 At)? center;
    private double? one;
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Pinza de doble punta",
            ("Ancho en el centro (cm)", "3"),
            ("Largo hacia un lado (cm, vacío = con el ratón)", ""),
            ("Largo hacia el otro (cm, vacío = con el ratón)", ""),
            ("Cómo va", "0"), ("Taladros metidos hacia dentro (cm, vacío = en las puntas)", ""))
        {
            Map = [(DataField.Dist, "ancho"), null, null, null, null],
            Choices = [(Way, () => ["Siguiendo el hilo", "En vertical", "En horizontal"])],
            OptionTexts = ["Con marcas (un taladro en cada punta y a los lados)"],
            ButtonText = "Aplicar",
            ShowIf = [(Inside, x => x.Options[0])],
            More = [Inside],
        };
        made.Options[0] = true;
        return made;
    }

    public override string Hint => center is null ? "Pinza de doble punta: haz clic dentro de la pieza, en el centro de la pinza (en la cintura)"
        : one is null && Inputs.IsEmpty(First) ? "Pinza de doble punta: haz clic hasta donde llega una punta (Esc cancela)"
        : "Pinza de doble punta: haz clic hasta donde llega la otra punta (Esc cancela)";

    protected override bool AtStart => false;

    private Vec2 Axis(PieceEntity piece)
    {
        var u = Inputs.Choice(Way) switch { 1 => new Vec2(0, 1), 2 => new Vec2(1, 0), _ => (piece.GrainEnd - piece.GrainStart).Normalized() };
        if (u.Length < 0.5) u = new Vec2(0, 1);
        return u.Y < 0 || (Math.Abs(u.Y) < 1e-12 && u.X < 0) ? u * -1 : u;
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (center is { } c && Doc.FindPiece(c.PieceId) is null) Cancel();
        if (center is null)
        {
            if (Doc.PieceAt(worldMm) is not { } piece)
            {
                Say("Haz clic dentro de una pieza.");
                return;
            }
            center = (piece.Id, worldMm);
            Editor.SelectPiece(piece.Id);
            if (!Inputs.IsEmpty(First) && !Inputs.IsEmpty(Second)) Create(worldMm);
            return;
        }
        // El primer clic da un lado; el segundo, el otro (o el que falte por escribir).
        if (one is null && Inputs.IsEmpty(First) && Inputs.IsEmpty(Second)) one = Along(worldMm);
        else Create(worldMm);
    }

    /// <summary>¿Se sabe ya lo que mide a cada lado, sin mirar el ratón?</summary>
    private bool Complete => (one is null ? 0 : 1) + (Inputs.IsEmpty(First) ? 0 : 1) + (Inputs.IsEmpty(Second) ? 0 : 1) >= 2;

    public override void Submit()
    {
        if (center is not { } c || Doc.FindPiece(c.PieceId) is null) Say("Primero haz clic dentro de la pieza, en el centro de la pinza.");
        else if (!Complete) Say("Escribe los dos largos, o haz clic hasta donde llega cada punta.");
        else Create(Mouse);
    }

    private double Along(Vec2 at) => (at - center!.Value.At).Dot(Axis(Doc.FindPiece(center.Value.PieceId)!));

    private void Create(Vec2 mouse)
    {
        var id = center!.Value.PieceId;
        if (Run(() => Make(Doc, mouse))) Editor.SelectPiece(id);
        else if (one is not null || (!Inputs.IsEmpty(First) && !Inputs.IsEmpty(Second)))
        {
            one = null;
            if (!Inputs.IsEmpty(First)) center = null;
            return;
        }
        else return;
        Cancel();
    }

    /// <summary>Los dos largos: hacia donde sube el eje y hacia el otro lado.</summary>
    private (double Up, double Down) Lengths(Vec2 mouse)
    {
        var (a, b) = (EditRun.OptionalMm(Inputs, First), EditRun.OptionalMm(Inputs, Second));
        if (a is double up && b is double down) return (up, down);
        var now = Along(mouse);
        if ((a ?? b) is double typed)
        {
            // Uno escrito: el otro es la punta que ya se ha marcado (0.53) o, si no, la del ratón, que dice de qué lado va.
            var other = one ?? now;
            return other >= 0 ? (other, typed) : (typed, -other);
        }
        if (one is not double before) return now >= 0 ? (now, now) : (-now, -now);
        return before >= 0 ? (before, Math.Abs(now)) : (Math.Abs(now), -before);
    }

    private ICommand Make(PatternDocument doc, Vec2 mouse)
    {
        var (up, down) = Lengths(mouse);
        var c = center!.Value;
        return Darts.Diamond(doc, c.PieceId, c.At, EditRun.Mm(Inputs, Width), up, down, Inputs.Options[0], Axis(Doc.FindPiece(c.PieceId)!), EditRun.OptionalMm(Inputs, Inside) ?? 0);
    }

    public override void Cancel()
    {
        (center, one) = (null, null);
        Previews.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (center is null)
        {
            // Con los dos largos escritos se ve cómo quedaría en cada sitio.
            if (Inputs.IsEmpty(First) || Inputs.IsEmpty(Second) || Doc.PieceAt(Mouse) is not { } under) return;
            center = (under.Id, Mouse);
            Shape();
            center = null;
            return;
        }
        Preview.Marker(dc, v, center.Value.At);
        if (Shape() is { } l) Preview.LabelAt(dc, v, Mouse, $"Largos {Cm(l.Up)} y {Cm(l.Down)}");

        (double Up, double Down)? Shape()
        {
            try
            {
                var c = center!.Value;
                var piece = Doc.FindPiece(c.PieceId)!;
                var (up, down) = Lengths(Mouse);
                var rhomb = Darts.DiamondCorners(piece, c.At, EditRun.Mm(Inputs, Width), up, down, Axis(piece));
                Preview.Polyline(dc, v, [.. rhomb, rhomb[0]], Preview.Pen);
                return (up, down);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}

/// <summary>Varias pinzas iguales repartidas por un borde. Sin largo escrito, un segundo clic hacia dentro lo da.</summary>
internal sealed class DartSeriesTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Count = 0, Width = 1, Length = 2, Way = 3;

    private (int PieceId, int LineId, Vec2 At)? first;
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Varias pinzas iguales",
            ("Cuántas", "3"),
            ("Ancho de cada una (cm)", "0,5"),
            ("Largo (cm, vacío = con el ratón)", ""),
            ("Hacia dónde apuntan", "0"))
        {
            Choices = [(Way, () => ["A escuadra con el borde", "Siguiendo el hilo"])],
            OptionTexts = ["Con marcas (dos piquetes en el borde y un taladro en la punta)"],
            Map = [null, null, (DataField.Dist, "largo"), null],
        };
        made.Options[0] = true;
        return made;
    }

    protected override bool AtStart => first is null && Inputs.IsEmpty(Length);

    protected override bool IsDrawn => first is not null;

    public override string Hint => first is null
        ? "Varias pinzas iguales: haz clic en el borde (por ejemplo el escote); se reparten a la misma distancia"
        : "Varias pinzas iguales: haz clic hacia dentro para dar el largo (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (first is { } old && Doc.FindLine(old.LineId) is null) first = null;
        var fresh = first is null;
        if (first is null)
        {
            if (Edge(screenPx, worldMm) is not { } edge)
            {
                Say("Haz clic sobre el borde de una pieza.");
                return;
            }
            first = edge;
            if (Inputs.IsEmpty(Length)) return;
        }
        var a = first.Value;
        var ok = Run(() => Make(Doc, a, worldMm));
        if (ok) Editor.SelectPiece(a.PieceId);
        // Si no sale, lo que ya estaba marcado se queda; el borde de este mismo clic, no.
        if (ok || fresh) Cancel();
    }

    private (int, int, Vec2)? Edge(Vec2 screenPx, Vec2 worldMm) => Editor.HitPieceEdge(screenPx, worldMm, View) is { } hit
        ? (hit.Piece.Id, hit.Line.Id, Polyline.Closest(Doc.LinePolyline(hit.Line), worldMm).Point) : null;

    private ICommand Make(PatternDocument doc, (int PieceId, int LineId, Vec2 At) a, Vec2 mouse)
    {
        var count = EditRun.Number(Inputs, Count);
        if (Math.Abs(count - Math.Round(count)) > 1e-9) throw new ArgumentException("Escribe cuántas pinzas con un número entero.");
        return Darts.Series(doc, a.PieceId, a.LineId, (int)Math.Round(count), EditRun.Mm(Inputs, Width),
            EditRun.OptionalMm(Inputs, Length) ?? a.At.DistanceTo(mouse), Inputs.Choice(Way) == 1 ? DartAxis.Grain : DartAxis.Square, Inputs.Options[0]);
    }

    public override double? Live(DataField field) => field == DataField.Dist && first is { } a ? a.At.DistanceTo(Mouse) : null;

    public override void Cancel()
    {
        first = null;
        Previews.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        var mouse = Mouse;
        if (first is { } a)
        {
            Preview.Marker(dc, v, a.At);
            Preview.LabelAt(dc, v, mouse, $"Largo {Cm(a.At.DistanceTo(mouse))}");
            Ghost(dc, v, $"{a}|{mouse}", d => Make(d, a, mouse));
        }
        else if (!Inputs.IsEmpty(Length) && Edge(MouseScreen, mouse) is { } edge) Ghost(dc, v, $"{edge.Item2}", d => Make(d, edge, mouse));
    }
}
