using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.Verification;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Ocultar líneas (0.48: «Hide/Ignore»): un clic en cada una. Solo dejan de verse: no se borran ni cambian lo que se corta o se imprime.</summary>
internal sealed class HideLinesTool(Editor editor, Func<ViewTransform> view, Action<string> report) : ITool
{
    private int? hover;

    public string Hint => "Ocultar líneas: haz clic en cada línea que estorba. No se borran: «Mostrar», abajo, las vuelve a enseñar";

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitLine(screenPx, view()) is not { } line)
        {
            report("Haz clic sobre una línea.");
            return;
        }
        try
        {
            if (editor.SelectedLineId == line.Id) editor.ClearSelection();
            editor.Document.HideLines([line.Id]);
            hover = null;
        }
        catch (ArgumentException e)
        {
            report(e.Message);
        }
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm) => hover = editor.HitLine(screenPx, view())?.Id;

    public void Cancel() => hover = null;

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (hover is int id && editor.Document.FindLine(id) is { } line) Preview.Polyline(dc, v, editor.Document.LinePolyline(line), Preview.Pen);
    }
}

/// <summary>
/// Caminar contra varias (0.48: «Multiple pieces can be walked against multiple pieces»): se eligen las costuras de las piezas quietas y las de la que camina, y con el
/// ratón se ve cómo va cayendo una sobre las otras, si casan los piquetes y cuánto sobra al final. También iguala el final.
/// </summary>
internal sealed class WalkSeveralTool : StepTool, ITool
{
    private const int Dist = 0, OnClick = 1;
    private const int StillEnd = 0, MovingEnd = 1, Pleats = 2;
    private const int MarkStill = 1, MarkMoving = 2, MarkBoth = 3, FixMoving = 4, FixStill = 5;

    private readonly LinePicks still = new(), moving = new();
    private int step;
    private double s;
    private (int Version, string Key)? known;
    private SeamWalk? walk;

    public WalkSeveralTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : base(editor, view, report, note) => Inputs.Options[Pleats] = true;

    public override ToolInputs Inputs { get; } = new("Caminar contra varias", ("Recorrido (cm, vacío = con el ratón)", ""), ("Al hacer clic", "0"))
    {
        Map = [(DataField.Dist, "recorrido"), null],
        Choices = [(OnClick, () => ["Nada: solo mirar", "Piquete en la quieta", "Piquete en la que camina", "Piquete en las dos", "Igualar: cambiar el final de la que camina", "Igualar: cambiar el final de la quieta"])],
        OptionTexts = ["Las quietas, empezando por la otra punta", "La que camina, empezando por la otra punta", "No contar lo que se mete en los pliegues"],
        ButtonText = "Aplicar",
    };

    public override bool HasPopup => false;

    public override bool UsesFinish => step < 2;

    public override string Hint => step switch
    {
        0 => "Caminar contra varias (1 de 3): haz clic en las costuras que se quedan quietas, en orden, y pulsa Intro",
        1 => "Caminar contra varias (2 de 3): haz clic en la costura de la pieza que camina y pulsa Intro · Esc vuelve atrás",
        _ => "Caminar contra varias (3 de 3): mueve el ratón por las costuras quietas" + (Inputs.Choice(OnClick) switch
        {
            0 => "",
            FixMoving or FixStill => " · clic: iguala el largo de las dos costuras",
            _ => " · clic: pone el piquete",
        }) + " · Esc vuelve atrás",
    };

    private WalkSide Still => new([.. still.Of(Doc)], Inputs.Options[StillEnd], Inputs.Options[Pleats]);

    private WalkSide Moving => new([.. moving.Of(Doc)], Inputs.Options[MovingEnd], Inputs.Options[Pleats]);

    /// <summary>El recorrido, al día con lo que se cambia y con las opciones.</summary>
    private SeamWalk? Walk
    {
        get
        {
            if (step < 2) return null;
            var key = (Doc.Version, string.Join("|", Inputs.Options) + string.Join(",", still.Of(Doc)) + "/" + string.Join(",", moving.Of(Doc)));
            if (known == key) return walk;
            known = key;
            try
            {
                walk = SeamWalk.Of(Doc, Still, Moving);
            }
            catch (ArgumentException)
            {
                walk = null;
            }
            return walk;
        }
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (step < 2)
        {
            if (LineUnder(screenPx) is not { } line) return;
            if (step == 1 && still.Of(Doc).Contains(line.Id)) Say("Esa costura es de las que se quedan quietas: elige la de la pieza que camina.");
            else (step == 0 ? still : moving).Toggle(Doc, line.Id);
            return;
        }
        if (Follow(worldMm)) Act();
    }

    /// <summary>Hasta dónde se ha llegado: lo escrito o, si no, el sitio más cercano al ratón.</summary>
    private bool Follow(Vec2 at)
    {
        if (Walk is not { } w) return false;
        if (Inputs.IsEmpty(Dist)) s = w.Still.Closest(at);
        else if (!Inputs.TryGetMm(Dist, _ => { }, out s)) return false;
        s = Math.Clamp(s, 0, Math.Max(w.Still.Length, w.Moving.Length));
        return true;
    }

    private void Act()
    {
        var w = Walk!;
        switch (Inputs.Choice(OnClick))
        {
            case FixMoving or FixStill:
                var changeMoving = Inputs.Choice(OnClick) == FixMoving;
                if (Run(() => SeamWalk.MatchEnd(Doc, Still, Moving, changeMoving))) Tell($"Las dos costuras miden ahora {Cm(Walk?.Still.Length ?? 0)}. Mira cómo queda la punta que se ha movido.");
                break;
            case MarkStill or MarkMoving or MarkBoth:
                var marks = new List<(int Piece, Vec2 At)>();
                void Add(WalkRoute side)
                {
                    if (s <= side.Length + 1e-6 && side.SpanAt(s).PieceId is int piece) marks.Add((piece, side.At(s).Point));
                }
                if (Inputs.Choice(OnClick) != MarkMoving) Add(w.Still);
                if (Inputs.Choice(OnClick) != MarkStill) Add(w.Moving);
                if (marks.Count == 0) Say("Ahí no hay costura de una pieza donde poner el piquete.");
                else Run(() => new SequenceCommand("Piquete al caminar", [.. marks.Select<(int Piece, Vec2 At), Func<PatternDocument, ICommand>>(m => d =>
                {
                    var (line, along) = PiecePlacing.EdgeAt(d, d.FindPiece(m.Piece)!, m.At);
                    return new AddNotchCommand(m.Piece, line, along);
                })]));
                break;
        }
    }

    public override void Finish()
    {
        if (step >= 2) return;
        if ((step == 0 ? still : moving).Of(Doc).Count == 0)
        {
            Say(step == 0 ? "Haz clic en las costuras que se quedan quietas." : "Haz clic en la costura de la pieza que camina.");
            return;
        }
        step++;
        s = 0;
    }

    public override void Submit()
    {
        if (step < 2) Finish();
        else if (Inputs.IsEmpty(Dist) && Inputs.Choice(OnClick) is not (FixMoving or FixStill)) Say("Escribe el recorrido, o mueve el ratón por las costuras quietas.");
        else if (Try(() => _ = EditRun.OptionalMm(Inputs, Dist)) && Follow(Mouse)) Act();
    }

    public override void Cancel()
    {
        if (step > 0) step--;
        else Reset();
    }

    public void Leave() => Reset();

    private void Reset()
    {
        step = 0;
        still.Clear();
        moving.Clear();
        (known, walk) = (null, null);
    }

    public override double? Live(DataField field) => field == DataField.Dist && Walk is not null ? s : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (step > 0 && still.Of(Doc).Count == 0) step = 0;
        if (step > 1 && moving.Of(Doc).Count == 0) step = 1;
        if (step < 2) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        still.Draw(dc, v, Doc, numbers: step == 0);
        moving.Draw(dc, v, Doc, numbers: step == 1);
        if (!Follow(Mouse) || Walk is not { } w)
        {
            if (step == 0 && still.Of(Doc) is { Count: > 0 } lines) Preview.LabelAt(dc, v, Mouse, $"Quietas: {Cm(CurveReshape.Length(Doc, lines))}");
            return;
        }
        var from = w.Still.At(0).Point;
        Preview.Pin(dc, v, from);
        Preview.LabelAt(dc, v, from, "Se empieza aquí");
        Preview.Pin(dc, v, w.Moving.At(0).Point);

        // La que camina, ya puesta en su sitio, con sus piquetes; y los de las quietas, para ver si coinciden.
        var t = w.Place(s);
        var here = w.Still.At(s).Point;
        if (w.Moving.SpanAt(s).PieceId is int id && Doc.FindPiece(id) is { } piece)
        {
            var sew = Doc.PieceSewLine(piece).Select(t.Apply).ToList();
            sew.Add(sew[0]);
            Preview.Polyline(dc, v, sew, Preview.Highlight);
        }
        foreach (var n in w.Moving.Notches.Where(n => w.Moving.SpanAt(n).PieceId == w.Moving.SpanAt(s).PieceId)) Preview.Marker(dc, v, t.Apply(w.Moving.At(n).Point));
        foreach (var n in w.Still.Notches) Preview.Pin(dc, v, w.Still.At(n).Point);
        Preview.Marker(dc, v, here);
        var text = $"Recorrido {Cm(s)}";
        var nextA = w.Still.Notches.Where(n => n >= s - 0.01).Select(n => (double?)n).FirstOrDefault();
        var nextB = w.Moving.Notches.Where(n => n >= s - 0.01).Select(n => (double?)n).FirstOrDefault();
        if (nextA is double a && nextB is double b) text += Math.Abs(a - b) <= 0.5 ? $" · el próximo piquete casa (a {Cm(a - s)})" : $" · el próximo piquete no casa por {Cm(Math.Abs(a - b))}";
        Preview.LabelAt(dc, v, here, text);
        var over = w.Moving.Length - w.Still.Length;
        Preview.LabelAt(dc, v, here + new Vec2(0, -22 / v.PixelsPerMm), $"Quietas {Cm(w.Still.Length)} · la que camina {Cm(w.Moving.Length)}: {(Math.Abs(over) < 0.05 ? "miden lo mismo" : over > 0 ? $"le sobran {Cm(over)}" : $"le faltan {Cm(-over)}")}");
    }
}
