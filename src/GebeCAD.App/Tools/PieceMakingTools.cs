using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Base de las herramientas que crean o cambian piezas (0.34): líneas de dentro, borde de la pieza elegida y seleccionar lo creado.</summary>
internal abstract class PieceStepTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : StepTool(editor, view, report, note)
{
    protected const string ModelOption = "Añadir al modelo";

    protected int? PieceId { get; set; }

    protected PieceEntity? Chosen => PieceId is int id ? Doc.FindPiece(id) : null;

    protected double DefaultSeam => defaultSeam();

    protected double SeamOr(int field) => EditRun.OptionalMm(Inputs, field) ?? defaultSeam();

    protected PieceNaming Naming(int name, int model) => new(Inputs.IsEmpty(name) ? null : Inputs.Values[name], Inputs.Options[model]);

    /// <summary>Línea de dentro de una pieza que hay bajo el ratón.</summary>
    protected (PieceEntity Piece, LineEntity Line)? InnerUnder(Vec2 screenPx) =>
        Editor.HitLine(screenPx, View) is { } line && Doc.PiecesInUse.FirstOrDefault(p => p.UsesInternal(line.Id) && (PieceId is null || p.Id == PieceId)) is { } piece ? (piece, line) : null;

    protected bool Do(Func<ICommand> make)
    {
        var before = Doc.Pieces.Select(p => p.Id).ToHashSet();
        if (!Run(make)) return false;
        if (Doc.Pieces.LastOrDefault(p => !before.Contains(p.Id)) is { } made) Editor.SelectPiece(made.Id);
        else if (Chosen is { } same) Editor.SelectPiece(same.Id);
        Cancel();
        return true;
    }

    public override void Cancel()
    {
        PieceId = null;
        Previews.Clear();
    }

    protected void GlowPiece(DrawingContext dc, ViewTransform v)
    {
        if (Chosen is { } piece && Doc.PieceSewLine(piece) is { Count: > 0 } sew) Preview.Polyline(dc, v, [.. sew, sew[0]], Preview.Highlight);
    }

    protected void MarkEdge(DrawingContext dc, ViewTransform v, int ini, int fin)
    {
        if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not null) MarkPlace(dc, v, ini, fin);
    }
}

/// <summary>Pieza por medidas (0.34: «Create Piece - Skirt» y «Collar»): se escriben las medidas y se coloca con un clic, o con «Crear».</summary>
internal sealed class PieceSizeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int Shape = 0, Name = 1, Waist = 2, Length = 3, Width = 4, Back = 5, Front = 6, Turn = 7, Number = 8;
    private const int ToModel = 0, Center = 1, Notched = 2, Whole = 3;

    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= new("Pieza por medidas",
        ("Qué pieza", "0"), ("Nombre (vacío = Falda o Cuello)", ""),
        ("Cintura entera (cm)", ""), ("Largo (cm)", ""),
        ("Ancho (cm)", ""), ("Del centro de la espalda al hombro (cm)", ""), ("Del hombro al centro delantero (cm)", ""),
        ("Giro hacia arriba (°, vacío = recto)", ""), ("Número de piquete", "0"))
    {
        TextFields = [Name],
        Choices = [(Shape, () => ["Falda de capa (un cuarto)", "Cuello"]), (Number, () => NotchHelp.Names(Editor))],
        OptionTexts = [ModelOption, "Marcar el centro del círculo", "Piquete en el hombro", "Cuello entero (sin marcar, medio cuello)"],
        ButtonText = "Crear",
        ShowIf =
        [
            (Waist, x => x.Choice(Shape) == 0), (Length, x => x.Choice(Shape) == 0),
            (Width, x => x.Choice(Shape) == 1), (Back, x => x.Choice(Shape) == 1), (Front, x => x.Choice(Shape) == 1), (Turn, x => x.Choice(Shape) == 1),
            (Number, x => x.Choice(Shape) == 1 && x.Options[Notched]),
        ],
        ShowOptionIf = [(Center, x => x.Choice(Shape) == 0), (Notched, x => x.Choice(Shape) == 1), (Whole, x => x.Choice(Shape) == 1)],
        More = [Name],
        MoreOptions = [ToModel],
    };

    private bool Skirt => Inputs.Choice(Shape) == 0;

    public override bool HasPopup => false;

    public override string Hint => Skirt
        ? "Pieza por medidas: escribe la cintura y el largo, y haz clic donde va el centro del círculo (o pulsa «Crear»)"
        : "Pieza por medidas: escribe las medidas del cuello y haz clic donde va (o pulsa «Crear»)";

    private ICommand Make(PatternDocument doc, Vec2 at)
    {
        double Need(int field, string what) => Inputs.IsEmpty(field) ? throw new ArgumentException($"Escribe {what} (cm).") : EditRun.Mm(Inputs, field);
        var naming = Naming(Name, ToModel);
        return Skirt
            ? PieceMaking.Skirt(doc, at, Need(Waist, "la cintura entera"), Need(Length, "el largo de la falda"), Inputs.Options[Center], naming, DefaultSeam)
            : PieceMaking.Collar(doc, at, Need(Width, "el ancho del cuello"), Need(Back, "lo que hay del centro de la espalda al hombro"),
                Need(Front, "lo que hay del hombro al centro delantero"), Inputs.IsEmpty(Turn) ? 0 : EditRun.Number(Inputs, Turn),
                Inputs.Options[Notched] ? Inputs.Choice(Number) + 1 : null, Inputs.Options[Whole], naming, DefaultSeam);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm) => Do(() => Make(Doc, Cursor));

    public override void Submit() => Do(() => Make(Doc, Doc.Bounds() is { } b ? new Vec2(b.Max.X + (Inputs.Options[Whole] && !Skirt ? 400 : 60), b.Min.Y) : Vec2.Zero));

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Skirt ? Inputs.IsEmpty(Waist) || Inputs.IsEmpty(Length) : Inputs.IsEmpty(Width) || Inputs.IsEmpty(Back) || Inputs.IsEmpty(Front)) return;
        var at = Cursor;
        Ghost(dc, v, $"{at}", d => Make(d, at));
    }
}

/// <summary>Vista (0.34: «Create Piece - Facing»): clic en la línea que la separa y clic en el lado que se saca. La pieza no cambia.</summary>
internal sealed class FacingTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int Name = 0, Seam = 1;
    private const int ToModel = 0, Draw = 1;

    private readonly List<Vec2> points = [];
    private CutPath? path;

    public override ToolInputs Inputs { get; } = new("Vista", ("Nombre (vacío = Vista)", ""), ("Margen en la línea nueva (cm, vacío = el de siempre)", ""))
    {
        TextFields = [Name],
        OptionTexts = [ModelOption, "Marcar la línea con clics (si no, una que ya está dentro)"],
        ButtonText = "Aplicar",
    };

    public override bool HasPopup => false;

    public override bool UsesFinish => Inputs.Options[Draw];

    public override string Hint => path is not null ? "Vista: haz clic en la parte que se saca como pieza nueva"
        : !Inputs.Options[Draw] ? "Vista: haz clic en la línea de dentro que la separa del resto (se alarga sola hasta el borde)"
        : points.Count == 0 ? "Vista: haz clic en la pieza, en los puntos por donde pasa la línea"
        : "Vista: más puntos, o Intro para terminar la línea (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (path is { } ready)
        {
            Do(() => PieceMaking.Facing(Doc, PieceId!.Value, ready, worldMm, SeamOr(Seam), Naming(Name, ToModel)));
            return;
        }
        if (!Inputs.Options[Draw])
        {
            if (InnerUnder(screenPx) is not { } hit) Say("Haz clic en una línea de dentro de una pieza (o marca «Marcar la línea con clics»).");
            else (PieceId, path) = (hit.Piece.Id, CutPath.Along(hit.Line.Id));
            return;
        }
        if (points.Count == 0)
        {
            if ((Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece ?? Doc.PieceAt(worldMm)) is not { } piece)
            {
                Say("Haz clic en una pieza.");
                return;
            }
            PieceId = piece.Id;
        }
        points.Add(Cursor);
    }

    public override void Finish()
    {
        if (path is null && Inputs.Options[Draw]) Try(() => path = CutPath.Through(points));
    }

    public override void Submit() => Finish();

    public override void Cancel()
    {
        base.Cancel();
        points.Clear();
        path = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowPiece(dc, v);
        if (path is { } ready && PieceId is int id)
        {
            Glow(dc, v, ready.LineId);
            if (points.Count > 1) Preview.Polyline(dc, v, points, Preview.Highlight);
            PieceSide.Draw(dc, v, Previews, Doc, id, ready, Mouse);
            return;
        }
        if (points.Count > 0) Preview.Polyline(dc, v, [.. points, Cursor], Preview.Pen);
        else if (!Inputs.Options[Draw] && InnerUnder(MouseScreen) is { } hit) Glow(dc, v, hit.Line.Id);
    }
}

/// <summary>Dibuja la mitad de la pieza que queda del lado del ratón: la que se saca o se conserva.</summary>
internal static class PieceSide
{
    private static readonly Brush Fill = MakeFill();

    private static Brush MakeFill()
    {
        var b = new SolidColorBrush(Color.FromArgb(48, 0x1F, 0x8A, 0x7A));
        b.Freeze();
        return b;
    }

    public static void Draw(DrawingContext dc, ViewTransform v, PreviewCache previews, PatternDocument doc, int pieceId, CutPath path, Vec2 side)
    {
        try
        {
            var copy = doc.CloneForPreview();
            var before = copy.Pieces.Select(p => p.Id).ToHashSet();
            PieceMaking.Split(copy, pieceId, path, 0, false, null, null, false).Do(copy);
            var parts = copy.Pieces.Where(p => !before.Contains(p.Id)).Select(copy.PieceSewLine).ToArray();
            if ((parts.FirstOrDefault(p => Polygon.Contains(p, side)) ?? null) is { } part) Area(dc, v, part);
        }
        catch (ArgumentException)
        {
        }
    }

    public static void Area(DrawingContext dc, ViewTransform v, IReadOnlyList<Vec2> outline)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(Preview.P(v.WorldToScreen(outline[0])), true, true);
            g.PolyLineTo([.. outline.Skip(1).Select(p => Preview.P(v.WorldToScreen(p)))], true, true);
        }
        geometry.Freeze();
        dc.DrawGeometry(Fill, Preview.Highlight, geometry);
    }
}

/// <summary>Extraer pieza (0.34: «Create Piece - Extract»): clic en cada zona que forma la pieza nueva, e Intro.</summary>
internal sealed class ExtractPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int Name = 0, Seam = 1;
    private const int ToModel = 0, Internals = 1;

    private readonly List<(Vec2 At, IReadOnlyList<Vec2> Outline)> zones = [];
    private (PatternDocument Doc, int Version, int Piece, PieceMaking.Zones Zones)? cache;
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Extraer pieza", ("Nombre (vacío = Pieza extraída)", ""), ("Margen en los lados que eran líneas de dentro (cm, vacío = el de siempre)", ""))
        {
            TextFields = [Name],
            OptionTexts = [ModelOption, "Copiar las líneas y los taladros que haya dentro"],
            ButtonText = "Aplicar",
        };
        made.Options[Internals] = true;
        return made;
    }

    public override bool HasPopup => false;

    public override bool UsesFinish => true;

    public override string Hint => zones.Count == 0
        ? "Extraer pieza: haz clic en una zona de la pieza, entre sus líneas de dentro"
        : "Extraer pieza: otra zona que toque la anterior, o Intro para sacar la pieza (Esc cancela)";

    private PieceMaking.Zones? ZonesOf(int piece)
    {
        if (cache is { } c && ReferenceEquals(c.Doc, Doc) && c.Version == Doc.Version && c.Piece == piece) return c.Zones;
        try
        {
            var made = new PieceMaking.Zones(Doc, piece);
            cache = (Doc, Doc.Version, piece, made);
            return made;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        var piece = Chosen ?? Doc.PieceAt(worldMm);
        if (piece is null || ZonesOf(piece.Id)?.At(worldMm) is not { } outline)
        {
            Say((piece is null ? null : ZonesOf(piece.Id)?.WhyNot(worldMm)) ?? "Haz clic dentro de una zona de la pieza.");
            return;
        }
        PieceId = piece.Id;
        var again = zones.FindIndex(z => Polygon.Contains(z.Outline, worldMm));
        if (again >= 0) zones.RemoveAt(again); // otro clic en una zona la quita
        else zones.Add((worldMm, outline));
        if (zones.Count == 0) PieceId = null;
    }

    public override void Submit() => Finish();

    public override void Finish()
    {
        if (zones.Count == 0) Say("Haz clic en las zonas que forman la pieza nueva.");
        else Do(() => PieceMaking.Extract(Doc, PieceId!.Value, zones.Select(z => z.At).ToArray(), Inputs.Options[Internals], SeamOr(Seam), Naming(Name, ToModel)));
    }

    public override void Cancel()
    {
        base.Cancel();
        zones.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        foreach (var z in zones) PieceSide.Area(dc, v, z.Outline);
        if ((Chosen ?? Doc.PieceAt(Mouse)) is { } piece && ZonesOf(piece.Id)?.At(Mouse) is { } outline && !zones.Any(z => Polygon.Contains(z.Outline, Mouse)))
            Preview.Polyline(dc, v, [.. outline, outline[0]], Preview.Highlight);
    }
}

/// <summary>
/// Cortar pieza (0.34: los «Split» de línea, línea marcada, punto a punto, horizontal, vertical y diagonales): cada parte con su nombre y, si se
/// quiere, conservando la original.
/// </summary>
internal sealed class SplitPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int Way = 0, First = 1, Second = 2, Seam = 3, Ini = 4, Fin = 5;
    private const int Keep = 0, ToModel = 1;
    private const int ByLine = 0, Drawn = 1, TwoPoints = 2;

    private readonly List<Vec2> points = [];

    public override ToolInputs Inputs { get; } = new("Cortar pieza",
        ("Por dónde", "0"), ("Nombre de la parte de arriba o izquierda (vacío = -1)", ""), ("Nombre de la otra parte (vacío = -2)", ""),
        ("Margen en el corte (cm, vacío = el de siempre)", ""),
        ("Ini: sitio en el borde (cm, vacío = con el ratón)", ""), ("Fin: sitio en el borde (cm, vacío = con el ratón)", ""))
    {
        TextFields = [First, Second],
        Map = [null, null, null, null, (DataField.Ini, "por dónde se corta"), (DataField.Fin, "")],
        Choices = [(Way, () => ["Por una línea que ya está", "Por una línea marcada con clics", "De un punto a otro", "Horizontal", "Vertical", "Diagonal hacia arriba", "Diagonal hacia abajo"])],
        OptionTexts = ["Conservar la original (las partes salen al lado)", ModelOption],
        ButtonText = "Aplicar",
        ShowIf = [(Ini, x => x.Choice(Way) != ByLine), (Fin, x => x.Choice(Way) != ByLine)],
        More = [First, Second, Seam],
        MoreOptions = [ToModel],
    };

    private int Mode => Inputs.Choice(Way);
    private SplitWay Straight => (SplitWay)(Mode - 3);

    public override bool UsesFinish => Mode == Drawn;

    public override string Hint => Mode switch
    {
        ByLine => Chosen is null ? "Cortar pieza: haz clic en la línea de dentro por la que se corta (o en la pieza y luego en la línea)" : "Cortar pieza: haz clic en la línea que la atraviesa (Esc cancela)",
        Drawn => points.Count == 0 ? "Cortar pieza: haz clic en la pieza, en los puntos por donde pasa el corte" : "Cortar pieza: más puntos, o Intro para cortar (Esc cancela)",
        TwoPoints => points.Count == 0 ? "Cortar pieza: haz clic en el borde, donde empieza el corte" : "Cortar pieza: haz clic en el borde, donde acaba (Esc cancela)",
        _ => "Cortar pieza: haz clic en el borde o dentro de la pieza, por donde pasa el corte",
    };

    private ICommand Make(PatternDocument doc, int piece, CutPath path) =>
        PieceMaking.Split(doc, piece, path, SeamOr(Seam), Inputs.Options[Keep], Inputs.Values[First], Inputs.Values[Second], Inputs.Options[ToModel]);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Mode == ByLine)
        {
            if (InnerUnder(screenPx) is { } hit) Do(() => Make(Doc, hit.Piece.Id, CutPath.Along(hit.Line.Id)));
            else if (Chosen is null)
            {
                if (Doc.PieceAt(worldMm) is not { } inside) Say("Haz clic dentro de una pieza.");
                else
                {
                    PieceId = inside.Id;
                    Editor.SelectPiece(inside.Id);
                }
            }
            else if (Editor.HitLine(screenPx, View) is { } line) Do(() => Make(Doc, PieceId!.Value, CutPath.Along(line.Id)));
            else Say("Haz clic sobre una línea.");
            return;
        }
        if (Place(screenPx, worldMm) is not { } p) return;
        Inputs.Values[Ini] = Inputs.Values[Fin] = "";
        if (Mode > TwoPoints)
        {
            if (!Do(() => Make(Doc, p.Piece, CutPath.At(p.At, Straight)))) PieceId = null;
            return;
        }
        PieceId = p.Piece;
        points.Add(p.At);
        if (Mode == TwoPoints && points.Count == 2 && !Do(() => Make(Doc, p.Piece, CutPath.Through(points)))) points.RemoveAt(1);
    }

    /// <summary>Sitio del borde (o de dentro, salvo de punto a punto) de la pieza.</summary>
    private (int Piece, Vec2 At)? Place(Vec2 screenPx, Vec2 worldMm)
    {
        if (Editor.HitPieceEdge(screenPx, worldMm, View) is { } edge && (PieceId is null || edge.Piece.Id == PieceId))
        {
            (int, Vec2)? found = null;
            return Try(() => found = (edge.Piece.Id, PlaceOn(edge.Line, screenPx, worldMm, Ini, Fin).At)) ? found : null;
        }
        if (Mode != TwoPoints && (Chosen ?? Doc.PieceAt(worldMm)) is { } inside) return (inside.Id, Cursor);
        Say(Mode == TwoPoints ? "Haz clic en el borde de la pieza." : "Haz clic en una pieza.");
        return null;
    }

    public override void Submit() => Finish();

    public override void Finish()
    {
        if (Mode != Drawn) return;
        if (points.Count < 2) Say("Marca al menos dos puntos del corte.");
        else Do(() => Make(Doc, PieceId!.Value, CutPath.Through(points)));
    }

    public override void Cancel()
    {
        base.Cancel();
        points.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowPiece(dc, v);
        if (Mode == ByLine)
        {
            if (InnerUnder(MouseScreen) is { } hit) Glow(dc, v, hit.Line.Id);
            else if (Chosen is not null && Editor.HitLine(MouseScreen, v) is { } line) Glow(dc, v, line.Id);
            return;
        }
        MarkEdge(dc, v, Ini, Fin);
        if (points.Count > 0) Preview.Polyline(dc, v, [.. points, Cursor], Preview.Pen);
        else if (Mode > TwoPoints && (Editor.HitPieceEdge(MouseScreen, Mouse, v)?.Piece ?? Doc.PieceAt(Mouse)) is { } piece)
        {
            var at = Cursor;
            Ghost(dc, v, $"{piece.Id}|{at}", d => PieceMaking.Split(d, piece.Id, CutPath.At(at, Straight), 0, false, null, null, false));
        }
    }
}

/// <summary>
/// Unir piezas (0.34: «Combine/Merge»): clic en la línea de la primera y clic en la de la otra, aunque estén separadas; o, si ya se tocan, clic
/// dentro de cada una.
/// </summary>
internal sealed class JoinPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int Name = 0, Grading = 1, Rule = 2;
    private const int Keep = 0, KeepLine = 1, ToModel = 2, BySpots = 3;

    private int? lineId;

    /// <summary>Por dónde casa la primera línea (mm desde su principio), si se casan dos sitios.</summary>
    private double? spot;
    private ToolInputs? inputs;

    public override ToolInputs Inputs => inputs ??= MakeInputs();

    private static ToolInputs MakeInputs()
    {
        var made = new ToolInputs("Unir piezas", ("Nombre (vacío = el de la segunda)", ""), ("Escalado de la que se mueve", "0"), ("Escalado en la unión", "0"))
        {
            TextFields = [Name],
            Choices =
            [
                (Grading, () => ["Talla a talla: la unión casa en todas", "El que traía, girado con ella", "Los mismos números, con el hilo de la otra"]),
                (Rule, () => ["El de la pieza quieta", "El de la que se mueve", "La media de los dos", "Ninguno: ahí no crece"]),
            ],
            OptionTexts = ["Conservar las originales (la nueva sale al lado)", "Dejar la línea de unión por dentro", ModelOption, "Casar los dos sitios donde haga clic"],
        };
        made.Options[KeepLine] = true;
        return made;
    }

    public override bool HasPopup => false;

    public override string Hint => Chosen is null
        ? "Unir piezas: haz clic en el lado de la pieza que se mueve (si ya se tocan, basta con un clic dentro)"
        : lineId is not null && Inputs.Options[BySpots] ? "Unir piezas: haz clic en el sitio del lado de la otra pieza que casa con el que has marcado (Esc cancela)"
        : lineId is not null ? "Unir piezas: haz clic en el lado de la otra pieza, que se queda quieta (Esc cancela)"
        : "Unir piezas: haz clic en la pieza que comparte un lado con ella (Esc cancela)";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        var edge = Editor.HitPieceEdge(screenPx, worldMm, View);
        if (Chosen is not { } first)
        {
            if ((edge?.Piece ?? Doc.PieceAt(worldMm)) is not { } piece)
            {
                Say("Haz clic en una pieza.");
                return;
            }
            (PieceId, lineId) = (piece.Id, edge?.Line.Id);
            spot = edge is { } side ? AlongOf(side.Line, screenPx, worldMm) : null;
            Editor.SelectPiece(piece.Id);
            return;
        }
        if (lineId is int own && Doc.PiecesInUse.FirstOrDefault(p => p.Id != first.Id && edge is { } e && p.UsesLine(e.Line.Id)) is { } target)
        {
            Do(() => PieceMaking.Join(Doc, first.Id, own, target.Id, edge!.Value.Line.Id, Inputs.Options[Keep], Inputs.Options[KeepLine], Naming(Name, ToModel),
                How(AlongOf(edge!.Value.Line, screenPx, worldMm))));
            return;
        }
        if (Doc.PiecesInUse.LastOrDefault(p => p.Id != first.Id && Polygon.Contains(Doc.PieceCutLine(p), worldMm)) is not { } other)
        {
            Say("Haz clic en la otra pieza.");
            return;
        }
        if (Inputs.Options[Keep] || Inputs.Choice(Grading) > 0 || Inputs.Choice(Rule) > 0 || Inputs.Options[BySpots])
        {
            Say("Para eso, haz clic en el lado de cada pieza, no dentro.");
            return;
        }
        Do(() =>
        {
            var steps = new List<Func<PatternDocument, ICommand>> { d => PieceEdits.Join(d, first.Id, other.Id, Inputs.Options[KeepLine]) };
            if (!Inputs.IsEmpty(Name)) steps.Add(_ => new RenamePieceCommand(first.Id, Inputs.Values[Name]));
            if (Inputs.Options[ToModel]) steps.Add(d => PieceMaking.AddToModel(d, first.Id));
            return new SequenceCommand("Unir piezas", [.. steps]);
        });
    }

    /// <summary>Sitio de la línea donde se ha hecho clic: en uno de sus puntos o piquetes si está cerca.</summary>
    private double AlongOf(LineEntity line, Vec2 screenPx, Vec2 worldMm)
    {
        var poly = Doc.LinePolyline(line);
        if (Editor.HitPoint(screenPx, View) is { } p && line.Uses(p.Id)) return Polyline.Closest(poly, p.Position).Along;
        var along = Polyline.Closest(poly, worldMm).Along;
        var notches = Doc.PiecesInUse.SelectMany(x => x.Notches).Where(n => n.LineId == line.Id).Select(n => Doc.NotchPosition(n))
            .Where(n => View.WorldToScreen(Polyline.AtDistance(poly, n).Point).DistanceTo(screenPx) < 10).ToArray();
        return notches.Length > 0 ? notches.MinBy(n => Math.Abs(n - along)) : along;
    }

    private JoinOptions How(double along) => new((JoinGrading)Inputs.Choice(Grading), (JoinRule)Inputs.Choice(Rule),
        Inputs.Options[BySpots] ? spot : null, Inputs.Options[BySpots] ? along : null);

    public override void Cancel()
    {
        base.Cancel();
        (lineId, spot) = (null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowPiece(dc, v);
        Glow(dc, v, lineId);
        if (Inputs.Options[BySpots] && spot is double marked && Find(lineId) is { } first0) Preview.Marker(dc, v, Polyline.AtDistance(Doc.LinePolyline(first0), marked).Point);
        if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not { } edge) return;
        Glow(dc, v, edge.Line.Id);
        if (lineId is int own && PieceId is int first && Doc.PiecesInUse.FirstOrDefault(p => p.Id != first && p.UsesLine(edge.Line.Id)) is { } target)
        {
            var along = AlongOf(edge.Line, MouseScreen, Mouse);
            if (Inputs.Options[BySpots]) Preview.Marker(dc, v, Polyline.AtDistance(Doc.LinePolyline(edge.Line), along).Point);
            Ghost(dc, v, $"{first}|{own}|{target.Id}|{edge.Line.Id}|{(Inputs.Options[BySpots] ? $"{spot:0.0}|{along:0.0}" : "")}",
                d => PieceMaking.Join(d, first, own, target.Id, edge.Line.Id, false, true, new PieceNaming(null, false), How(along)));
        }
    }
}

/// <summary>Doblar pieza (0.34: «Fold Keep», «Fold Mirror» y «Open Mirror»): se queda una mitad, o se quita el lomo.</summary>
internal sealed class FoldPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int Way = 0, Seam = 1;
    private const int Internals = 0, Mirror = 1;
    private const int ByLine = 0, TwoPoints = 1, Open = 2;

    private Vec2? first;
    private CutPath? path;

    public override ToolInputs Inputs { get; } = new("Doblar pieza", ("Cómo", "0"), ("Margen en el doblez (cm, vacío = sin margen)", ""))
    {
        Choices = [(Way, () => ["Por una línea de dentro", "Casando dos puntos", "Abrir: quitar el lomo"])],
        OptionTexts = ["Pasar a esta mitad las líneas de la otra", "Dejarla simétrica: la otra mitad se hace sola"],
        ShowIf = [(Seam, x => x.Choice(Way) != Open)],
        ShowOptionIf = [(Internals, x => x.Choice(Way) != Open), (Mirror, x => x.Choice(Way) != Open)],
    };

    private int Mode => Inputs.Choice(Way);

    public override bool HasPopup => false;

    public override string Hint => Mode == Open ? "Doblar pieza: haz clic en la pieza con lomo que se queda abierta"
        : path is not null ? "Doblar pieza: haz clic en la mitad que se queda"
        : Mode == ByLine ? "Doblar pieza: haz clic en la línea por la que se dobla (si ya tiene lomo, en la mitad que se queda)"
        : first is null ? "Doblar pieza: haz clic en un punto de la pieza" : "Doblar pieza: haz clic en el punto que queda encima de él";

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Mode == Open)
        {
            if (Doc.PieceAt(worldMm) is not { } folded) Say("Haz clic dentro de una pieza.");
            else
            {
                PieceId = folded.Id;
                if (Do(() => PieceMaking.OpenFold(Doc, folded.Id))) Tell("La pieza ya no tiene lomo: se queda entera.");
                else Cancel();
            }
            return;
        }
        if (path is { } ready)
        {
            Do(() => PieceMaking.Fold(Doc, PieceId!.Value, ready, worldMm, Inputs.Options[Internals], Inputs.Options[Mirror], EditRun.OptionalMm(Inputs, Seam) ?? 0));
            return;
        }
        if (Mode == ByLine)
        {
            if (InnerUnder(screenPx) is { } hit) (PieceId, path) = (hit.Piece.Id, CutPath.Along(hit.Line.Id));
            else if (Doc.PieceAt(worldMm) is { } piece && PieceMaking.FoldLine(piece) is int fold)
            {
                PieceId = piece.Id;
                if (!Do(() => PieceMaking.Fold(Doc, piece.Id, CutPath.Along(fold), worldMm, Inputs.Options[Internals], Inputs.Options[Mirror], EditRun.OptionalMm(Inputs, Seam) ?? 0))) Cancel();
            }
            else Say("Haz clic en una línea recta de dentro de la pieza.");
            return;
        }
        if (first is not { } a)
        {
            if ((Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece ?? Doc.PieceAt(worldMm)) is not { } piece) Say("Haz clic en un punto de una pieza.");
            else (PieceId, first) = (piece.Id, Cursor);
            return;
        }
        Try(() => path = CutPath.Matching(a, Cursor));
    }

    public override void Cancel()
    {
        base.Cancel();
        (first, path) = (null, null);
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        GlowPiece(dc, v);
        if (path is { } ready && PieceId is int id)
        {
            Glow(dc, v, ready.LineId);
            PieceSide.Draw(dc, v, Previews, Doc, id, ready, Mouse);
        }
        else if (first is { } a)
        {
            Preview.Marker(dc, v, a);
            Preview.Polyline(dc, v, [a, Cursor], Preview.Pen);
        }
        else if (Mode == ByLine && InnerUnder(MouseScreen) is { } hit) Glow(dc, v, hit.Line.Id);
    }
}

/// <summary>Encoger o estirar (0.34: «Shrink/Stretch»): se escribe cuánto a lo ancho y a lo alto, en cm o con %, y clic en cada pieza.</summary>
internal sealed class ShrinkPieceTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : PieceStepTool(editor, view, report, note, defaultSeam)
{
    private const int X = 0, Y = 1;

    public override ToolInputs Inputs { get; } = new("Encoger o estirar", ("A lo ancho (cm, o con % detrás; negativo encoge)", ""), ("A lo alto (cm, o con % detrás; negativo encoge)", ""))
    {
        Map = [(DataField.X, "a lo ancho"), (DataField.Y, "a lo alto")],
        OptionTexts = ["Quitar lo que tenga y volver a su tamaño"],
    };

    public override bool HasPopup => false;

    public override string Hint => Inputs.Option
        ? "Encoger o estirar: haz clic en la pieza que vuelve a su tamaño"
        : "Encoger o estirar: escribe cuánto cambia (por ejemplo 3 % o 0,5) y haz clic en la pieza; el margen no cambia";

    private ICommand Make(PatternDocument doc, int piece)
    {
        if (Inputs.Option) return Shrinkage.Remove(doc, [piece]);
        var sew = doc.PieceSewLine(doc.FindPiece(piece)!);
        double Percent(int field, double size)
        {
            var (percent, mm) = DartStepTool.Amount(Inputs, field);
            return percent ?? (mm ?? 0) / size * 100;
        }
        return Shrinkage.Percent(doc, [piece], Percent(X, sew.Max(p => p.X) - sew.Min(p => p.X)), Percent(Y, sew.Max(p => p.Y) - sew.Min(p => p.Y)));
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if ((Doc.PieceAt(worldMm) ?? Editor.HitPieceEdge(screenPx, worldMm, View)?.Piece) is not { } piece)
        {
            Say("Haz clic en una pieza.");
            return;
        }
        PieceId = piece.Id;
        if (!Do(() => Make(Doc, piece.Id)))
        {
            Cancel();
            return;
        }
        var sew = Doc.PieceSewLine(Doc.FindPiece(piece.Id)!);
        Tell($"«{piece.Name}» mide ahora {Cm(sew.Max(p => p.X) - sew.Min(p => p.X))} de ancho y {Cm(sew.Max(p => p.Y) - sew.Min(p => p.Y))} de alto.");
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Doc.PieceAt(Mouse) is { } piece && (Inputs.Option || !Inputs.IsEmpty(X) || !Inputs.IsEmpty(Y))) Ghost(dc, v, $"{piece.Id}", d => Make(d, piece.Id));
    }
}
