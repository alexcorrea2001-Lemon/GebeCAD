using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Manga base (0.48): se elige la sisa del delantero y la de la espalda (o se escriben) y sale la manga a su medida, con sus piquetes.</summary>
internal sealed class BaseSleeveTool : PieceStepTool, ITool
{
    private const int Fit = 0, Length = 1, Cuff = 2, LengthStep = 3, CuffStep = 4, Front = 5, Back = 6, Name = 7, Number = 8, Seam = 9;
    private const int ToModel = 0, OtherEnd = 1;

    private readonly LinePicks front = new(), back = new();
    private int step;
    private ToolInputs? inputs;

    public BaseSleeveTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Func<double> defaultSeam) : base(editor, view, report, note, defaultSeam) =>
        Inputs.Options[ToModel] = true;

    public override ToolInputs Inputs => inputs ??= new("Manga base",
        ("Cómo es la manga", "0"), ("Largo de manga (cm)", "60"), ("Ancho de puño (cm, vacío = 72 % del ancho de manga)", ""),
        ("El largo crece por talla (cm, vacío = nada)", ""), ("El puño crece por talla (cm, vacío = nada, o en proporción)", ""),
        ("Sisa del delantero (cm, vacío = la que elijas)", ""), ("Sisa de la espalda (cm, vacío = la que elijas)", ""),
        ("Nombre (vacío = Manga)", ""), ("Piquete del hombro", "0"), ("Margen (cm, vacío = el de siempre)", ""))
    {
        TextFields = [Name],
        Choices = [(Fit, () => ["Normal: copa de 1/4 de la sisa", "Ajustada: copa de 1/3 (más alta)", "Plana: copa de 1/5 (más baja)"]), (Number, () => NotchHelp.Names(Editor))],
        OptionTexts = [ModelOption, "La axila está en la otra punta de la sisa"],
        ButtonText = "Crear",
        More = [LengthStep, CuffStep, Name, Number, Seam],
        MoreOptions = [ToModel, OtherEnd],
    };

    private SleeveFit Kind => Inputs.Choice(Fit) switch { 1 => SleeveFit.Fitted, 2 => SleeveFit.Flat, _ => SleeveFit.Normal };

    private bool Typed2 => !Inputs.IsEmpty(Front) && !Inputs.IsEmpty(Back);

    /// <summary>Con las dos medidas escritas no hace falta elegir nada.</summary>
    private int Step => Typed2 ? 2 : step;

    public override bool HasPopup => false;

    public override bool UsesFinish => Step < 2;

    public override string Hint => Step switch
    {
        0 => "Manga base (1 de 3): haz clic en la sisa del delantero y pulsa Intro (o escribe a la derecha lo que miden las dos)",
        1 => "Manga base (2 de 3): haz clic en la sisa de la espalda y pulsa Intro · Esc vuelve atrás",
        _ => "Manga base (3 de 3): haz clic donde va la manga, o pulsa «Crear» · Esc vuelve atrás",
    };

    private ArmholeMeasure Armhole(PatternDocument d) => Typed2 ? BaseSleeve.Typed(d, EditRun.Mm(Inputs, Front), EditRun.Mm(Inputs, Back))
        : BaseSleeve.Measure(d, [.. front.Of(Doc)], [.. back.Of(Doc)], Inputs.Options[OtherEnd]);

    private ICommand Make(PatternDocument d, Vec2 at) => BaseSleeve.Create(d, Armhole(d), at,
        new BaseSleeveOptions(Kind, Inputs.IsEmpty(Length) ? throw new ArgumentException("Escribe el largo de manga (cm).") : EditRun.Mm(Inputs, Length))
        {
            CuffMm = EditRun.OptionalMm(Inputs, Cuff),
            LengthStepMm = EditRun.OptionalMm(Inputs, LengthStep) ?? 0,
            CuffStepMm = EditRun.OptionalMm(Inputs, CuffStep) ?? 0,
            SeamMm = SeamOr(Seam),
            NotchType = Inputs.Choice(Number) + 1,
        }, Naming(Name, ToModel));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Step < 2)
        {
            if (LineUnder(screenPx) is not { } line) return;
            if (Step == 1 && front.Of(Doc).Contains(line.Id)) Say("Esa línea es de la sisa del delantero: elige la de la espalda.");
            else (Step == 0 ? front : back).Toggle(Doc, line.Id);
            return;
        }
        Create(Cursor);
    }

    private void Create(Vec2 at)
    {
        string? told = null;
        if (!Try(() =>
        {
            var arm = Armhole(Doc);
            var (sizes, own) = (Doc.Sizes, Doc.Sizes.BaseIndex);
            var ease = BaseSleeve.Ease(arm, Kind);
            var total = arm.Front[own] + arm.Back[own];
            told = $"Manga hecha. Sisa {Cm(total)}, copa {Cm(total + ease[own])}: {Cm(ease[own])} de más para embeber.";
            string[] over = [.. Enumerable.Range(0, sizes.Count).Where(k => ease[k] > BaseSleeve.MaxEaseMm).Select(k => sizes.Names[k])];
            if (over.Length > 0) told += $" Ojo: pasa de {Cm(BaseSleeve.MaxEaseMm)}, lo máximo que se aconseja, en {(over.Length == sizes.Count ? "todas las tallas" : "la talla " + string.Join(", ", over))}. Con una copa más baja sobra menos.";
        })) return;
        if (!Do(() => Make(Doc, at))) return;
        Reset();
        Tell(told!);
    }

    public override void Finish()
    {
        if (Step >= 2) return;
        if ((Step == 0 ? front : back).Of(Doc).Count == 0) Say(Step == 0 ? "Haz clic en la sisa del delantero." : "Haz clic en la sisa de la espalda.");
        else step++;
    }

    public override void Submit()
    {
        if (Step < 2) Finish();
        else Create(Doc.Bounds() is { } b ? new Vec2(b.Max.X + 60, b.Min.Y) : Vec2.Zero);
    }

    public override void Cancel()
    {
        base.Cancel();
        if (step > 0) step--;
        else Reset();
    }

    public void Leave() => Reset();

    private void Reset()
    {
        step = 0;
        front.Clear();
        back.Clear();
        Previews.Clear();
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (step > 0 && front.Of(Doc).Count == 0) step = 0;
        if (step > 1 && back.Of(Doc).Count == 0) step = 1;
        if (Step < 2) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        if (!Typed2)
            foreach (var (picks, name) in new[] { (front, "Delantero"), (back, "Espalda") })
            {
                picks.Draw(dc, v, Doc, numbers: false);
                if (picks.Of(Doc) is not { Count: > 0 } lines) continue;
                var under = BaseSleeve.Underarm(Doc, lines, Inputs.Options[OtherEnd]);
                Preview.Pin(dc, v, under);
                // Lo que se está eligiendo, con su medida; al colocarla ya estorba.
                if (Step >= 2 || (Step == 0) != ReferenceEquals(picks, front)) continue;
                Preview.LabelAt(dc, v, under, $"Axila · {name.ToLowerInvariant()}: {Cm(CurveReshape.Length(Doc, lines))}");
            }
        if (Step < 2) return;
        try
        {
            var arm = Armhole(Doc);
            var own = Doc.Sizes.BaseIndex;
            var (at, total, ease) = (Cursor, arm.Front[own] + arm.Back[own], BaseSleeve.Ease(arm, Kind)[own]);
            Ghost(dc, v, $"{at}", d => Make(d, at));
            Preview.LabelAt(dc, v, Mouse, $"Copa {Cm(total + ease)} · sisa {Cm(total)} · embebido {Cm(ease)}{(ease > BaseSleeve.MaxEaseMm ? " (demasiado)" : "")}");
        }
        catch (ArgumentException)
        {
        }
    }
}
