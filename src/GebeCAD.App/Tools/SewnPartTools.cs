using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.Production;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Tira o volante (0.47: «Create Binding» y «Ruffle»): se eligen las costuras, de una o varias piezas, y sale la pieza a su medida en todas las tallas.</summary>
internal sealed class StripTool : PieceStepTool
{
    private const int Shape = 0, Width = 1, Percent = 2, Degrees = 3, Name = 4, Number = 5, Seam = 6;
    private const int ToModel = 0, Notched = 1, Bias = 2;

    private readonly LinePicks picks = new();
    private bool ready;
    private ToolInputs? inputs;

    public StripTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : base(editor, view, report, note, defaultSeam) =>
        (Inputs.Options[ToModel], Inputs.Options[Notched]) = (true, true);

    public override ToolInputs Inputs => inputs ??= new("Tira o volante",
        ("Qué se saca", "0"), ("Ancho (cm)", "3"),
        ("Largo, en % de lo que miden las costuras (vacío = 100; para fruncir, 180)", ""), ("De capa: cuánto da la vuelta (°, vacío = 180)", ""), ("Nombre (vacío = Tira o Volante)", ""),
        ("Número de piquete", "0"), ("Margen (cm, vacío = el de siempre)", ""))
    {
        TextFields = [Name],
        Choices = [(Shape, () => ["Tira: vivo, cinta, puño o cuello de punto", "Volante para fruncir", "Volante de capa (con vuelo, sin fruncir)"]), (Number, () => NotchHelp.Names(Editor))],
        OptionTexts = [ModelOption, "Piquete en cada unión y en cada piquete", "Al bies (hilo a 45°)"],
        ButtonText = "Crear",
        ShowIf = [(Percent, x => x.Choice(Shape) != 2), (Degrees, x => x.Choice(Shape) == 2), (Number, x => x.Options[Notched])],
        More = [Name, Number, Seam],
        MoreOptions = [ToModel],
    };

    private StripKind Kind => (StripKind)Inputs.Choice(Shape);

    public override bool HasPopup => false;

    public override bool UsesFinish => !ready;

    public override string Hint => !ready ? "Tira o volante: haz clic en las costuras que recorre, en orden (pueden ser de varias piezas), y pulsa Intro"
        : "Tira o volante: haz clic donde va la pieza nueva, o pulsa «Crear» · Esc para elegir otras costuras";

    private ICommand Make(PatternDocument d, Vec2 at) => SewnParts.Strip(d, [.. picks.Of(Doc)], at, new StripOptions(Kind, Inputs.IsEmpty(Width) ? 0 : EditRun.Mm(Inputs, Width))
    {
        Percent = Inputs.IsEmpty(Percent) ? Kind == StripKind.GatheredRuffle ? 180 : 100 : EditRun.Number(Inputs, Percent),
        Degrees = Inputs.IsEmpty(Degrees) ? 180 : EditRun.Number(Inputs, Degrees),
        NotchType = Inputs.Options[Notched] ? Inputs.Choice(Number) + 1 : null,
        Bias = Inputs.Options[Bias],
        SeamMm = SeamOr(Seam),
    }, Naming(Name, ToModel));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (!ready)
        {
            if (LineUnder(screenPx) is { } line) picks.Toggle(Doc, line.Id);
            return;
        }
        var at = Cursor;
        Do(() => Make(Doc, at));
    }

    public override void Finish()
    {
        if (ready) return;
        if (picks.Of(Doc).Count == 0) Say("Haz clic en las costuras que recorre.");
        else ready = true;
    }

    public override void Submit()
    {
        if (!ready && picks.Of(Doc).Count == 0) Say("Haz clic en las costuras que recorre.");
        else Do(() => Make(Doc, Doc.Bounds() is { } b ? new Vec2(b.Max.X + 60, b.Min.Y) : Vec2.Zero));
    }

    public override void Cancel()
    {
        base.Cancel();
        ready = false;
        picks.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (!ready) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        picks.Draw(dc, v, Doc, numbers: true);
        var lines = picks.Of(Doc);
        if (lines.Count == 0)
        {
            ready = false;
            return;
        }
        var at = Cursor;
        if (ready) Ghost(dc, v, $"{at}", d => Make(d, at));
        Preview.LabelAt(dc, v, Mouse, $"Costuras: {Cm(SewnParts.LengthOf(Doc, lines))}");
    }
}

/// <summary>Entretela (0.47: «Create Fusible»): la pieza un poco metida por dentro del corte, o solo una franja a lo largo de unas costuras.</summary>
internal sealed class FusibleTool : PieceStepTool
{
    private const int Inset = 0, Strip = 1, Name = 2;
    private const int ToModel = 0;

    private readonly LinePicks picks = new();
    private (PatternDocument Doc, int Version, string Key)? shown;
    private Vec2[]? shape;

    public FusibleTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : base(editor, view, report, note, defaultSeam) =>
        Inputs.Options[ToModel] = true;

    public override ToolInputs Inputs { get; } = new("Entretela", ("Metida por dentro del corte (cm)", "0,3"),
        ("Solo una franja: su ancho (cm, vacío = la pieza entera)", ""), ("Nombre (vacío = Entretela y el de la pieza)", ""))
    {
        TextFields = [Name],
        OptionTexts = ["Añadir al modelo, en el tejido «Entretela»"],
        ButtonText = "Crear",
        More = [Name],
        MoreOptions = [ToModel],
    };

    private bool Whole => Inputs.IsEmpty(Strip);

    public override bool HasPopup => false;

    public override bool UsesFinish => !Whole;

    public override string Hint => Whole ? "Entretela: haz clic en la pieza (o escribe el ancho para sacar solo una franja)"
        : "Entretela: haz clic en las costuras por las que va la franja, seguidas, y pulsa Intro";

    private PieceEntity? Under => Doc.PieceAt(Mouse) ?? Editor.HitPieceEdge(MouseScreen, Mouse, View)?.Piece;

    private double InsetMm => Inputs.IsEmpty(Inset) ? 0 : EditRun.Mm(Inputs, Inset);

    private ICommand Make(int piece, bool whole) => SewnParts.Fusible(Doc, piece, InsetMm, whole ? null : [.. picks.Of(Doc)], whole ? 0 : EditRun.Mm(Inputs, Strip), Naming(Name, ToModel));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Whole)
        {
            if (Under is not { } piece) Say("Haz clic en una pieza.");
            else Do(() => Make(piece.Id, whole: true));
            return;
        }
        if (Editor.HitPieceEdge(screenPx, worldMm, View) is not { } hit)
        {
            Say("Haz clic en una costura del contorno de la pieza.");
            return;
        }
        if (PieceId is int own && own != hit.Piece.Id && picks.Of(Doc).Count > 0)
        {
            Say("Todas las costuras de la franja tienen que ser de la misma pieza.");
            return;
        }
        PieceId = hit.Piece.Id;
        if (LineUnder(screenPx) is { } line) picks.Toggle(Doc, line.Id);
    }

    public override void Finish()
    {
        if (Whole) return;
        if (PieceId is not int piece || picks.Of(Doc).Count == 0) Say("Haz clic en las costuras por las que va la franja.");
        else Do(() => Make(piece, whole: false));
    }

    public override void Submit()
    {
        if (!Whole) Finish();
        else if (Editor.SelectedPiece is { } piece) Do(() => Make(piece.Id, whole: true));
        else Say("Haz clic en la pieza.");
    }

    public override void Cancel()
    {
        base.Cancel();
        picks.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (!Whole)
        {
            if (Editor.HitPieceEdge(MouseScreen, Mouse, v) is not null) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
            picks.Draw(dc, v, Doc, numbers: false);
        }
        if ((Whole ? Under?.Id : picks.Of(Doc).Count > 0 ? PieceId : null) is not int piece || Doc.FindPiece(piece) is null) return;
        var now = (Doc, Doc.Version, $"{piece}|{string.Join(",", picks.Of(Doc))}|{Typed}");
        if (shown != now)
        {
            shown = now;
            try
            {
                shape = SewnParts.FusibleShape(Doc, piece, InsetMm, Whole ? null : [.. picks.Of(Doc)], Whole ? 0 : EditRun.Mm(Inputs, Strip));
            }
            catch (ArgumentException)
            {
                shape = null;
            }
        }
        if (shape is not null) PieceSide.Area(dc, v, shape);
    }
}

/// <summary>Tomar una medida para la tabla de la prenda (0.47): por la costura, o de un punto a otro.</summary>
internal sealed class TakeMeasureTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action refreshInputs, Action taken) : StepTool(editor, view, report, note)
{
    private const int Name = 0, Kind = 1, Times = 2;

    private readonly LinePicks picks = new();
    private int? first;

    /// <summary>Medida que se vuelve a tomar (su nombre), o null si es nueva.</summary>
    private string? again;

    public override ToolInputs Inputs { get; } = new("Tomar medida", ("Nombre de la medida", ""), ("Cómo se mide", "0"), ("Se multiplica por (2, si el patrón es la mitad)", "1"))
    {
        TextFields = [Name],
        Choices = [(Kind, () => ["Por la costura: una o varias líneas", "Recto, de un punto a otro", "Solo en horizontal", "Solo en vertical"])],
    };

    private MeasureKind How => (MeasureKind)Inputs.Choice(Kind);

    public override bool HasPopup => false;

    public override bool UsesFinish => How == MeasureKind.Path;

    private string Called => Inputs.IsEmpty(Name) ? "la medida" : $"«{Inputs.Values[Name].Trim()}»";

    public override string Hint => How == MeasureKind.Path ? $"Tomar {Called}: haz clic en las líneas que se miden y pulsa Intro"
        : first is null ? $"Tomar {Called}: haz clic en el primer punto" : $"Tomar {Called}: haz clic en el otro punto · Esc cancela";

    /// <summary>Prepara la herramienta para esa medida: con su nombre y, si ya estaba, como se tomó.</summary>
    public void Prepare(string name, GarmentMeasure? old)
    {
        Cancel();
        again = old?.Name;
        Inputs.Values[Name] = name;
        if (old is not null) (Inputs.Values[Kind], Inputs.Values[Times]) = (((int)old.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture), old.Times.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("es-ES")));
        refreshInputs();
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (How == MeasureKind.Path)
        {
            if (LineUnder(screenPx) is { } line) picks.Toggle(Doc, line.Id);
            return;
        }
        if (Editor.HitPoint(screenPx, View) is not { } point)
        {
            Say("Haz clic sobre un punto.");
            return;
        }
        if (first is not int from || Doc.FindPoint(from) is null) first = point.Id;
        else Take(() => MeasureTable.OfPoints(Doc, Named(), How, from, point.Id, Factor));
    }

    public override void Finish()
    {
        if (How != MeasureKind.Path) return;
        if (picks.Of(Doc).Count == 0) Say("Haz clic en las líneas que se miden.");
        else Take(() => MeasureTable.OfLines(Doc, Named(), picks.Of(Doc), Factor));
    }

    public override void Submit() => Finish();

    private double Factor => Inputs.IsEmpty(Times) ? 1 : EditRun.Number(Inputs, Times);

    /// <summary>El nombre escrito o, sin él, uno libre.</summary>
    private string Named()
    {
        if (!Inputs.IsEmpty(Name)) return Inputs.Values[Name].Trim();
        for (var n = 1; ; n++)
            if (Doc.Measures.All(m => !string.Equals(m.Name, $"Medida {n}", StringComparison.CurrentCultureIgnoreCase))) return $"Medida {n}";
    }

    private void Take(Func<GarmentMeasure> make)
    {
        var all = Doc.Measures.ToList();
        var done = Run(() =>
        {
            var made = make();
            // Volver a tomarla conserva su sitio en la tabla y lo que pide el cliente.
            var at = all.FindIndex(m => string.Equals(m.Name, again ?? made.Name, StringComparison.CurrentCultureIgnoreCase));
            if (at >= 0) all[at] = made with { Wanted = all[at].Wanted, ToleranceMm = all[at].ToleranceMm };
            else all.Add(made);
            return new SetMeasuresCommand(all, $"Medida «{made.Name}»");
        });
        if (!done) return;
        Cancel();
        Inputs.Values[Name] = "";
        refreshInputs();
        taken();
    }

    public override void Cancel()
    {
        picks.Clear();
        first = null;
        again = null;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (How == MeasureKind.Path)
        {
            Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
            picks.Draw(dc, v, Doc, numbers: false);
            if (picks.Of(Doc) is { Count: > 0 } lines) Preview.LabelAt(dc, v, Mouse, Cm(CurveReshape.Length(Doc, lines) * Safe));
            return;
        }
        if (Editor.HitPoint(MouseScreen, v) is { } under) Preview.Marker(dc, v, under.Position);
        if (first is not int id || Doc.FindPoint(id) is not { } from) return;
        Preview.Marker(dc, v, from.Position);
        var to = How switch { MeasureKind.Horizontal => new Vec2(Cursor.X, from.Position.Y), MeasureKind.Vertical => new Vec2(from.Position.X, Cursor.Y), _ => Cursor };
        Preview.Polyline(dc, v, [from.Position, to], Preview.Pen);
        Preview.LabelAt(dc, v, Mouse, Cm(from.Position.DistanceTo(to) * Safe));
    }

    private double Safe
    {
        get
        {
            try
            {
                return Factor;
            }
            catch (ArgumentException)
            {
                return 1;
            }
        }
    }
}
