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
    private const int Pleats = 0;
    private const int MarkStill = 1, MarkMoving = 2, MarkBoth = 3, FixMoving = 4, FixStill = 5, SkipBit = 6;

    /// <summary>Trozos saltados a mano (0.54), de cada lado, y el primer clic del que se está marcando.</summary>
    private readonly List<((int LineId, Vec2 At) From, (int LineId, Vec2 At) To)> skips = [];
    private (int LineId, Vec2 At)? skipFrom;

    private readonly List<CurvePart> still = [], moving = [];
    private PatternDocument? from;
    private int step;
    private double s;
    private (int Version, string Key)? known;
    private SeamWalk? walk;

    public WalkSeveralTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : base(editor, view, report, note) => Inputs.Options[Pleats] = true;

    public override ToolInputs Inputs { get; } = new("Caminar contra varias", ("Recorrido (cm, vacío = con el ratón)", ""), ("Al hacer clic", "0"))
    {
        Map = [(DataField.Dist, "recorrido"), null],
        Choices = [(OnClick, () => ["Nada: solo mirar", "Piquete en la quieta", "Piquete en la que camina", "Piquete en las dos", "Igualar: cambiar el final de la que camina", "Igualar: cambiar el final de la quieta", "Saltarse un trozo (dos clics)"])],
        OptionTexts = ["No contar lo que se mete en los pliegues"],
        ButtonText = "Aplicar",
    };

    public override bool HasPopup => false;

    public override bool UsesFinish => step < 2;

    public override string Hint => step switch
    {
        0 => "Caminar varias (1 de 3): haz clic en cada costura quieta, en orden y cerca de la punta por donde se empieza a coser, y pulsa Intro",
        1 => "Caminar varias (2 de 3): haz clic en la costura de la pieza que camina, cerca de la punta por donde se empieza, y pulsa Intro · Esc vuelve atrás",
        _ => "Caminar varias (3 de 3): mueve el ratón por las costuras quietas" + (Inputs.Choice(OnClick) switch
        {
            0 => "",
            SkipBit => skipFrom is null ? " · clic: donde empieza el trozo que se salta, en una de las costuras elegidas" : " · clic: donde acaba el trozo",
            FixMoving or FixStill => " · clic: iguala el largo de las dos costuras",
            _ => " · clic: pone el piquete",
        }) + " · Esc vuelve atrás",
    };

    private WalkSide Still => new([.. Of(still)], Inputs.Options[Pleats]) { Skips = [.. skips] };

    private WalkSide Moving => new([.. Of(moving)], Inputs.Options[Pleats]) { Skips = [.. skips] };

    /// <summary>Las elegidas que siguen estando. Al abrir otro patrón, ninguna.</summary>
    private List<CurvePart> Of(List<CurvePart> side)
    {
        if (!ReferenceEquals(from, Doc))
        {
            still.Clear();
            moving.Clear();
        }
        from = Doc;
        side.RemoveAll(p => Doc.FindLine(p.LineId) is null);
        return side;
    }

    /// <summary>Añade la costura empezando por la punta más cercana al clic. Otro clic junto a la otra punta le da la vuelta; junto a la misma, la quita.</summary>
    private void Toggle(List<CurvePart> side, int lineId, Vec2 at)
    {
        var part = SeamWalk.StartingNear(Doc, lineId, at);
        var i = Of(side).FindIndex(p => p.LineId == lineId);
        if (i < 0) side.Add(part);
        else if (side[i] != part) side[i] = part;
        else side.RemoveAt(i);
    }

    /// <summary>El recorrido, al día con lo que se cambia y con las opciones.</summary>
    private SeamWalk? Walk
    {
        get
        {
            if (step < 2) return null;
            var key = (Doc.Version, string.Join("|", Inputs.Options) + string.Join(",", Of(still)) + "/" + string.Join(",", Of(moving)) + string.Join(",", skips));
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
            if (step == 1 && Of(still).Any(p => p.LineId == line.Id)) Say("Esa costura es de las que se quedan quietas: elige la de la pieza que camina.");
            else Toggle(step == 0 ? still : moving, line.Id, worldMm);
            return;
        }
        if (Inputs.Choice(OnClick) == SkipBit) Skip(screenPx, worldMm);
        else if (Follow(worldMm)) Act();
    }

    private void Skip(Vec2 screenPx, Vec2 worldMm)
    {
        if (LineUnder(screenPx) is not { } line) return;
        var side = Of(still).Any(p => p.LineId == line.Id) ? still : Of(moving).Any(p => p.LineId == line.Id) ? moving : null;
        if (side is null)
        {
            Say("Haz clic en una de las costuras elegidas.");
            return;
        }
        var spot = (line.Id, Polyline.Closest(Doc.LinePolyline(line), worldMm).Point);
        if (skipFrom is not { } from)
        {
            skipFrom = spot;
            return;
        }
        if (side.All(p => p.LineId != from.LineId))
        {
            Say("El trozo tiene que acabar en el mismo lado en el que empieza.");
            return;
        }
        skips.Add((from, spot));
        skipFrom = null;
        // Si no queda nada que andar, ese trozo no vale.
        if (Walk is not null) return;
        skips.RemoveAt(skips.Count - 1);
        Say("No se puede saltar toda la costura.");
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
        if (Of(step == 0 ? still : moving).Count == 0)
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
        else if (Inputs.IsEmpty(Dist) && Inputs.Choice(OnClick) is not (FixMoving or FixStill or SkipBit)) Say("Escribe el recorrido, o mueve el ratón por las costuras quietas.");
        else if (Try(() => _ = EditRun.OptionalMm(Inputs, Dist)) && Follow(Mouse)) Act();
    }

    public override void Cancel()
    {
        if (skipFrom is not null)
        {
            skipFrom = null;
            return;
        }
        // Al volver a elegir costuras, los trozos saltados ya no valen.
        skips.Clear();
        if (step > 0) step--;
        else Reset();
    }

    public void Leave() => Reset();

    private void Reset()
    {
        step = 0;
        still.Clear();
        moving.Clear();
        skips.Clear();
        skipFrom = null;
        (known, walk) = (null, null);
    }

    public override double? Live(DataField field) => field == DataField.Dist && Walk is not null ? s : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (step > 0 && Of(still).Count == 0) step = 0;
        if (step > 1 && Of(moving).Count == 0) step = 1;
        if (step < 2) Glow(dc, v, Editor.HitLine(MouseScreen, v)?.Id);
        Draw(still, step == 0);
        Draw(moving, step == 1);
        // Cada costura con una flecha desde su principio y, al elegirlas, su número.
        void Draw(List<CurvePart> side, bool picking)
        {
            for (var i = 0; i < Of(side).Count; i++)
            {
                var poly = Doc.LinePolyline(Doc.FindLine(side[i].LineId)!);
                Preview.Polyline(dc, v, poly, Preview.Highlight);
                if (!picking) continue;
                // Del revés si hace falta, para que «Ini» salga siempre donde se empieza.
                Preview.DirectionArrow(dc, v, side[i].Reversed ? [.. poly.Reverse()] : poly, true, null);
                Preview.Pin(dc, v, side[i].Reversed ? poly[^1] : poly[0]);
                if (side.Count > 1) Preview.LabelAt(dc, v, Polyline.AtDistance(poly, Polyline.Length(poly) * 0.6).Point, $"{i + 1}");
            }
        }
        if (!Follow(Mouse) || Walk is not { } w)
        {
            if (step < 2 && Of(step == 0 ? still : moving) is { Count: > 0 } chosen)
                Preview.LabelAt(dc, v, Mouse, $"{(step == 0 ? "Quietas" : "La que camina")}: {Cm(chosen.Sum(p => Doc.LineLength(Doc.FindLine(p.LineId)!)))}");
            return;
        }
        foreach (var side in new[] { Still, Moving })
            foreach (var gap in SeamWalk.Skipped(Doc, side)) Preview.Skipped(dc, v, gap);
        if (skipFrom is { } open) Preview.Pin(dc, v, open.At);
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
