using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Nombres de las esquinas del margen y qué pide cada una.</summary>
internal static class CornerNames
{
    /// <summary>En el orden de la lista. La Vuelta no es un tipo guardado: es Espejo en los dos extremos.</summary>
    public static readonly (string Name, CornerKind? Kind)[] List =
    [
        ("Normal", CornerKind.Regular), ("Biselada", CornerKind.Slant), ("Inglete", CornerKind.Miter), ("Doble inglete", CornerKind.DoubleMiter),
        ("Pestaña", CornerKind.Tab), ("Prolongación en punta", CornerKind.Extension), ("Espejo", CornerKind.Mirrored), ("Espejo recortado", CornerKind.TrimmedMirror), ("Vuelta (espejo en las dos puntas)", null),
        ("Marco", CornerKind.Frame), ("Sobre", CornerKind.Envelope), ("Escalón a escuadra", CornerKind.PerpendicularStep), ("Escalón por la mitad", CornerKind.BisectStep),
        ("Escalón inclinado", CornerKind.SlantStep),
        ("Cuadrada", CornerKind.Squared), ("Casar con otra pieza", CornerKind.MatchSeam), ("Casar cuadrada con otra pieza", CornerKind.MatchSquared),
    ];

    public static string Of(CornerKind kind) => List.First(x => x.Kind == kind).Name;

    /// <summary>«Biselada × 2 · Espejo»: las esquinas especiales que tiene la pieza.</summary>
    public static string? Summary(PatternDocument doc, PieceEntity piece)
    {
        var corners = piece.Style.Corners.Where(c => c.Kind != CornerKind.Regular && doc.CornerIndex(piece, c.PointId) >= 0).ToArray();
        return corners.Length == 0 ? null
            : string.Join(" · ", corners.GroupBy(c => c.Kind).Select(g => Of(g.Key) + (g.Count() > 1 ? $" × {g.Count()}" : ""))) + (piece.Style.CornersOff ? " (quitadas)" : "");
    }
}

/// <summary>Vista previa del corte de una pieza tras una operación: la hace en una copia y dibuja su línea de corte.</summary>
internal sealed class CutPreview
{
    private PatternDocument? source;
    private int version;
    private string? key;
    private IReadOnlyList<Vec2>? cut;

    public void Draw(DrawingContext dc, ViewTransform v, PatternDocument doc, string key, int pieceId, Func<PatternDocument, ICommand> make)
    {
        if (!ReferenceEquals(doc, source) || doc.Version != version || key != this.key)
        {
            (source, version, this.key, cut) = (doc, doc.Version, key, null);
            try
            {
                var copy = doc.CloneForPreview();
                make(copy).Do(copy);
                if (copy.FindPiece(pieceId) is { } piece && copy.PieceCutLine(piece) is { Count: > 0 } line) cut = [.. line, line[0]];
            }
            catch (ArgumentException)
            {
            }
        }
        if (cut is not null) Preview.Polyline(dc, v, cut, Preview.Pen);
    }
}

/// <summary>Esquina del margen (0.31): se elige la forma y se hace clic en la esquina; algunas piden también una línea.</summary>
internal sealed class SeamCornerTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Shape = 0, Size = 1, Second = 2, Notch = 3, Number = 4, Slope = 5;
    private const int Whole = 0, OtherLine = 1;

    private readonly CutPreview preview = new();
    private (int Piece, int Point)? corner;
    private int? lineId;

    /// <summary>Al casar: la esquina y la línea de la primera pieza.</summary>
    private (int Piece, int Point, int Line)? model;
    private int lastShape;

    public override ToolInputs Inputs { get; } = new("Esquina del margen",
        ("Forma", "0"),
        ("Medida (cm, vacío = con el ratón)", ""),
        ("Segunda medida (cm): doble inglete, el otro lado; pestaña, el ancho", ""),
        ("Piquetes en la esquina", "0"),
        ("Número de piquete", "0"),
        ("En cuánto sube (cm, vacío = a 45°)", ""))
    {
        Map = [null, (DataField.Dist, "medida de la esquina"), null, null, null, null],
        Choices =
        [
            (Shape, () => [.. CornerNames.List.Select(x => x.Name)]),
            (Notch, () => ["No", "A escuadra desde la esquina", "En la prolongación de la costura"]),
            (Number, () => NotchHelp.Names(editor)),
        ],
        OptionTexts = ["En todas las esquinas de la pieza", "Escalón: a escuadra con la otra línea"],
        ShowIf =
        [
            (Size, x => KindOf(x) is CornerKind.Miter or CornerKind.DoubleMiter or CornerKind.Tab or CornerKind.Extension or CornerKind.Frame or CornerKind.Envelope or CornerKind.Squared
                or CornerKind.TrimmedMirror or CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.SlantStep),
            (Second, x => KindOf(x) is CornerKind.DoubleMiter or CornerKind.Tab or CornerKind.Extension),
            (Slope, x => KindOf(x) == CornerKind.SlantStep),
            (Number, x => x.Choice(Notch) > 0),
        ],
        ShowOptionIf =
        [
            (Whole, x => KindOf(x) is CornerKind.Regular or CornerKind.Slant or CornerKind.Miter or CornerKind.DoubleMiter or CornerKind.Tab or CornerKind.Extension or CornerKind.Frame or CornerKind.Envelope),
            (OtherLine, x => KindOf(x) is CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.SlantStep),
        ],
    };

    public override bool HasPopup => false;

    private static CornerKind? KindOf(ToolInputs x) => CornerNames.List[Math.Min(x.Choice(Shape), CornerNames.List.Length - 1)].Kind;

    private CornerKind? Kind => KindOf(Inputs);
    private string Name => CornerNames.List[Math.Min(Inputs.Choice(Shape), CornerNames.List.Length - 1)].Name.Split(" (")[0];
    private bool All => Kind is CornerKind.Regular or CornerKind.Slant or CornerKind.Miter or CornerKind.DoubleMiter or CornerKind.Tab or CornerKind.Extension or CornerKind.Frame or CornerKind.Envelope && Inputs.Options[Whole];
    private bool IsMatch => Kind is CornerKind.MatchSeam or CornerKind.MatchSquared;
    private bool IsStep => Kind is CornerKind.PerpendicularStep or CornerKind.BisectStep or CornerKind.SlantStep;
    private bool NeedsLine => Kind is { } k && SeamCorner.UsesLine(k);

    protected override bool IsDrawn => corner is not null && !IsMatch && (!NeedsLine || lineId is not null);

    /// <summary>Le falta una medida que puede dar el ratón.</summary>
    private bool NeedsSize => Kind is CornerKind.Miter or CornerKind.Tab or CornerKind.Extension && Inputs.IsEmpty(Size);

    public override string Hint => $"Esquina del margen: {Name.ToLowerInvariant()}, " + (Kind, corner is not null, lineId is not null) switch
    {
        (null, _, _) => "haz clic en la línea por la que se dobla el margen (un bajo, por ejemplo)",
        _ when All => "haz clic en el contorno de la pieza",
        (CornerKind.DoubleMiter, _, _) => "escribe lo que se recorta de cada lado y haz clic en la esquina",
        (CornerKind.Envelope, _, _) => "haz clic en la esquina (en Dist, el margen que queda para coser la unión)",
        (CornerKind.Frame, _, _) => "haz clic en la esquina (en Dist, lo que se deja para coser la unión)",
        (_, false, _) when IsMatch => model is null ? "haz clic en la esquina de la pieza que manda" : "haz clic en la esquina de la otra pieza",
        (_, true, _) when IsMatch => "haz clic en la línea que se cose con la otra pieza (Esc cancela)",
        (_, true, false) when IsStep => "haz clic en la línea que cambia de margen (en Dist, su margen nuevo)",
        (_, true, false) when NeedsLine => Kind is CornerKind.Mirrored or CornerKind.TrimmedMirror ? "haz clic en la línea por la que se dobla (Esc cancela)" : "haz clic en la línea a la que sigue (Esc cancela)",
        (_, true, _) => "haz clic para darle el tamaño, o escríbelo (Esc cancela)",
        _ => "haz clic en la esquina",
    };

    private void CheckShape()
    {
        if (lastShape != Inputs.Choice(Shape)) Cancel();
        lastShape = Inputs.Choice(Shape);
        if (corner is { } c && (Doc.FindPiece(c.Piece) is null || Doc.FindPoint(c.Point) is null)) Cancel();
    }

    private (int Piece, int Point)? CornerUnder(Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitPoint(screenPx, View, 12) is not { } p) return null;
        var pieces = Doc.PiecesInUse.Where(x => Doc.CornerIndex(x, p.Id) >= 0).ToArray();
        return pieces.Length == 0 ? null : ((pieces.FirstOrDefault(x => x.Id == Editor.SelectedPieceId) ?? pieces[0]).Id, p.Id);
    }

    /// <summary>De las dos líneas de la esquina, la más cercana al ratón.</summary>
    private int? SideNear(Vec2 worldMm)
    {
        if (corner is not { } c || Doc.FindPiece(c.Piece) is not { } piece) return null;
        var i = Doc.CornerIndex(piece, c.Point);
        if (i < 0) return null;
        return new[] { piece.Edges[i].LineId, piece.Edges[(i + 1) % piece.Edges.Count].LineId }
            .MinBy(id => Polyline.Closest(Doc.LinePolyline(Doc.FindLine(id)!), worldMm).Distance);
    }

    private CornerNotch NotchKind => (CornerNotch)Inputs.Choice(Notch);
    private int NotchType => Inputs.Choice(Number) + 1;
    private double Measure(Vec2 mouse) => EditRun.OptionalMm(Inputs, Size) ?? (NeedsSize ? Anchor!.Value.DistanceTo(mouse) - Spare : 0);

    /// <summary>En la pestaña y la prolongación, el largo se cuenta desde el corte normal: hay que quitar el margen del otro lado.</summary>
    private double Spare
    {
        get
        {
            if (Kind is not (CornerKind.Tab or CornerKind.Extension) || corner is not { } c || Doc.FindPiece(c.Piece) is not { } piece) return 0;
            var i = Doc.CornerIndex(piece, c.Point);
            var j = (i + 1) % piece.Edges.Count;
            return piece.SeamMm[piece.Edges[i].LineId == lineId ? j : i];
        }
    }

    public override Vec2? Anchor => corner is { } c ? Doc.FindPoint(c.Point)?.Position : null;

    /// <summary>La orden con lo elegido hasta ahora y el ratón ahí; null si todavía falta algo.</summary>
    private ICommand? Make(PatternDocument doc, (int Piece, int Point) at, int? line, Vec2 mouse)
    {
        var second = EditRun.OptionalMm(Inputs, Second) ?? 0;
        if (IsMatch)
            return model is { } m && line is int own
                ? SeamEdits.Match(doc, m.Piece, m.Point, m.Line, at.Piece, at.Point, own, Kind == CornerKind.MatchSquared, NotchKind, NotchType) : null;
        if (NeedsLine && line is null) return null;
        if (IsStep)
        {
            var piece = doc.FindPiece(at.Piece)!;
            var i = doc.CornerIndex(piece, at.Point);
            var other = piece.Edges[i].LineId == line ? piece.Edges[(i + 1) % piece.Edges.Count].LineId : piece.Edges[i].LineId;
            return SeamEdits.Step(doc, at.Piece, at.Point, Kind!.Value, line!.Value, EditRun.OptionalMm(Inputs, Size),
                // El inclinado sube por la línea que cambia: la escuadra es con la otra.
                Inputs.Options[OtherLine] != (Kind == CornerKind.SlantStep) ? other : line.Value, NotchKind, NotchType, EditRun.OptionalMm(Inputs, Slope) ?? 0);
        }
        return SeamEdits.Corner(doc, at.Piece, at.Point, Kind!.Value, Measure(mouse), second, line ?? 0, NotchKind, NotchType);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        CheckShape();
        if (Kind is null || All)
        {
            if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } edge)
            {
                Say("Haz clic sobre el contorno de una pieza.");
                return;
            }
            if (Run(() => OnEdge(Doc, edge.Piece.Id, edge.Line.Id))) Editor.SelectPiece(edge.Piece.Id);
            return;
        }
        if (corner is not { } at)
        {
            if (CornerUnder(screenPx, worldMm) is not { } hit)
            {
                Say("Haz clic en una esquina del contorno de una pieza.");
                return;
            }
            corner = hit;
            Editor.SelectPiece(hit.Piece);
            if (NeedsLine || NeedsSize) return;
            Finish(hit, null, worldMm);
            return;
        }
        if (NeedsLine && lineId is null)
        {
            lineId = SideNear(worldMm);
            if (lineId is not int line) return;
            if (IsMatch && model is null)
            {
                model = (at.Piece, at.Point, line);
                (corner, lineId) = (null, null);
                return;
            }
            if (NeedsSize) return;
        }
        Finish(at, lineId, worldMm);
    }

    private ICommand OnEdge(PatternDocument doc, int pieceId, int line) => Kind is { } kind
        ? SeamEdits.AllCorners(doc, pieceId, kind, EditRun.OptionalMm(Inputs, Size) ?? 0, EditRun.OptionalMm(Inputs, Second) ?? 0, NotchKind, NotchType)
        : SeamEdits.Turnback(doc, pieceId, line, NotchKind, NotchType);

    private void Finish((int Piece, int Point) at, int? line, Vec2 mouse)
    {
        if (Run(() => Make(Doc, at, line, mouse) ?? throw new ArgumentException("Falta elegir la línea."))) Cancel();
        // Si la medida la da el ratón se puede volver a probar; si no, se empieza otra vez.
        else if (!NeedsSize) Cancel();
    }

    public override void Cancel() => (corner, lineId, model) = (null, null, null);

    public override double? Live(DataField field) => field == DataField.Dist && corner is not null && NeedsSize && (!NeedsLine || lineId is not null) ? Math.Max(Measure(Mouse), 0) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        CheckShape();
        if (model is { } m)
        {
            Glow(dc, v, m.Line);
            if (Doc.FindPoint(m.Point) is { } p) Preview.Marker(dc, v, p.Position);
        }
        if (Kind is null || All)
        {
            if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not { } edge) return;
            if (Kind is null) Glow(dc, v, edge.Line.Id);
            preview.Draw(dc, v, Doc, $"{edge.Piece.Id}|{edge.Line.Id}|{Typed}", edge.Piece.Id, d => OnEdge(d, edge.Piece.Id, edge.Line.Id));
            return;
        }
        if ((corner ?? CornerUnder(MouseScreen, Mouse)) is not { } at) return;
        if (Doc.FindPoint(at.Point) is { } point) Preview.Marker(dc, v, point.Position);
        var line = lineId ?? (corner is not null && NeedsLine ? SideNear(Mouse) : null);
        Glow(dc, v, line);
        if (corner is null && (NeedsLine || NeedsSize)) return;
        try
        {
            var mouse = Mouse;
            preview.Draw(dc, v, Doc, $"{at}|{line}|{model}|{(NeedsSize ? mouse : Vec2.Zero)}|{Typed}", at.Piece, d => Make(d, at, line, mouse) ?? throw new ArgumentException(""));
            if (NeedsSize && (!NeedsLine || lineId is not null)) Preview.LabelAt(dc, v, mouse, Cm(Math.Max(Measure(mouse), 0)));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Base de las que actúan sobre una pieza entera con un clic.</summary>
internal abstract class OnePieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private readonly CutPreview preview = new();

    protected abstract ICommand Make(PatternDocument doc, PieceEntity piece);

    /// <summary>¿Merece la pena enseñar antes cómo queda el corte?</summary>
    protected virtual bool ShowsCut => true;

    public override bool HasPopup => false;

    private PieceEntity? Under(Vec2 screenPx, Vec2 worldMm) => Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece ?? Doc.PieceAt(worldMm);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(screenPx, worldMm) is not { } piece) Say("Haz clic en una pieza.");
        else if (Run(() => Make(Doc, piece))) Editor.SelectPiece(piece.Id);
    }

    public override void Cancel() { }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Under(MouseScreen, Mouse) is not { } piece) return;
        if (ShowsCut) preview.Draw(dc, v, Doc, $"{piece.Id}|{Typed}", piece.Id, d => Make(d, d.FindPiece(piece.Id)!));
        Ghost(dc, v, $"{piece.Id}", d => Make(d, d.FindPiece(piece.Id)!));
    }
}

/// <summary>Costura por corte (0.31): lo dibujado era el corte, o se quiere dibujar el corte.</summary>
internal sealed class SeamSwapTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : OnePieceTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Cambiar costura y corte", ("Qué se hace", "0"), ("Margen (cm, vacío = el que ya tiene cada línea)", ""))
    {
        Map = [null, (DataField.Dist, "margen (vacío = el que ya tiene)")],
        Choices = [(0, () => ["Lo dibujado es el corte", "Dibujar el corte", "Copia sin costura"])],
        ShowIf = [(1, x => x.Choice(0) == 0)],
    };

    private bool ToCut => Inputs.Choice(0) == 1;

    private bool Copy => Inputs.Choice(0) == 2;

    protected override bool ShowsCut => !Copy;

    public override string Hint => Copy ? "Cambiar costura y corte: haz clic en la pieza; sale al lado una copia sin margen, con el corte como contorno, y la pieza no cambia"
        : ToCut
        ? "Cambiar costura y corte: haz clic en la pieza; el contorno pasa a ser el corte, sin margen, y la costura queda como línea de dentro"
        : "Cambiar costura y corte: haz clic en la pieza; el corte queda donde está ahora el dibujo y la costura va por dentro";

    protected override ICommand Make(PatternDocument doc, PieceEntity piece) =>
        Copy ? PieceMaking.CopyWithoutSeam(doc, piece.Id) : ToCut ? SeamEdits.DrawTheCut(doc, piece.Id) : SeamEdits.DrawnIsCut(doc, piece.Id, EditRun.OptionalMm(Inputs, 1));
}

/// <summary>Ver margen (0.31): ocultarlo, dejar las esquinas normales sin perder las especiales, o quitarlo.</summary>
internal sealed class SeamViewTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : OnePieceTool(editor, view, report, note)
{
    public override ToolInputs Inputs { get; } = new("Ver margen", ("Qué se hace", "0"))
    {
        Choices = [(0, () => ["Ocultar o enseñar el margen", "Quitar o poner las esquinas", "Quitar el margen de la pieza"])],
    };

    protected override bool ShowsCut => Inputs.Choice(0) == 1;

    public override string Hint => Inputs.Choice(0) switch
    {
        0 => "Ver margen: haz clic en la pieza para ocultar su margen o volver a verlo (al cortar e imprimir sigue estando)",
        1 => "Ver margen: haz clic en la pieza para quitar o poner sus esquinas especiales (no se pierden)",
        _ => "Ver margen: haz clic en la pieza para dejarla sin margen de costura",
    };

    protected override ICommand Make(PatternDocument doc, PieceEntity piece)
    {
        if (Inputs.Choice(0) == 2) return new SetSeamCommand(piece.Id, null, 0);
        if (Inputs.Choice(0) == 0) return new SetSeamViewCommand(piece.Id, piece.Style.CornersOff, !piece.Style.Hidden);
        if (piece.Style.Corners.Count == 0) throw new ArgumentException("Esa pieza no tiene esquinas especiales.");
        return new SetSeamViewCommand(piece.Id, !piece.Style.CornersOff, piece.Style.Hidden);
    }
}
