using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>
/// Paralela: clic en la línea y luego clic en el lado donde la quieres. Con varias copias, hasta las líneas vecinas o en lugar
/// de la original (0.30).
/// </summary>
internal sealed class ParallelTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private int? lineId;

    public override ToolInputs Inputs { get; } = new("Paralela",
        ("Distancia (cm, vacío = con el ratón)", ""),
        ("Número de copias (vacío = 1)", ""))
    {
        Map = [(DataField.Dist, "distancia"), null],
        OptionTexts = ["Llegar hasta las líneas vecinas", "Reemplazar la línea (no copiarla)"],
    };

    protected override bool AtStart => Find(lineId) is null;

    protected override bool IsDrawn => Find(lineId) is not null;

    public override string Hint => Find(lineId) is null
        ? "Paralela: haz clic en la línea o curva"
        : Inputs.IsEmpty(0)
            ? "Paralela: haz clic donde quieres la paralela (o escribe la distancia a la derecha) · Esc cancela"
            : "Paralela: haz clic en el lado donde la quieres, o pulsa Intro · Esc cancela";

    private double Distance(LineEntity line, Vec2 at) => EditRun.OptionalMm(Inputs, 0) ?? Polyline.Closest(Doc.LinePolyline(line), at).Distance;

    private ICommand Make(PatternDocument doc, LineEntity line, double distance, Vec2 at)
    {
        var copies = EditRun.Copies(Inputs, 1);
        if (Inputs.Options[1])
            return copies == 1 ? LineEdits.MoveParallel(doc, line.Id, distance, at) : throw new ArgumentException("Para reemplazar la línea, deja una sola copia.");
        return Inputs.Options[0]
            ? LineEdits.ParallelsToNeighbours(doc, line.Id, distance, at, copies)
            : Construct.Parallels(doc, line, distance, at, copies);
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Find(lineId) is not { } line)
        {
            lineId = LineUnder(screenPx)?.Id;
            if (lineId is not null) Editor.SelectLine(lineId);
            return;
        }
        // Hecha la paralela, se vuelve a empezar: así no se apilan copias en el mismo sitio.
        if (Run(() => Make(Doc, line, Distance(line, worldMm), worldMm))) lineId = null;
    }

    public override void Cancel() => lineId = null;

    public override double? Live(DataField field)
    {
        if (field != DataField.Dist || Find(lineId) is not { } line) return null;
        return Polyline.Closest(Doc.LinePolyline(line), Mouse).Distance;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Find(lineId) is not { } line) return;
        Glow(dc, v, lineId);
        try
        {
            var d = Distance(line, Mouse);
            var at = Mouse;
            Ghost(dc, v, $"{line.Id}|{at}", x => Make(x, x.FindLine(line.Id)!, d, at));
            var copies = EditRun.Copies(Inputs, 1);
            Preview.LabelAt(dc, v, Mouse, copies == 1 ? Cm(d) : $"{copies} × {Cm(d)}");
        }
        catch (ArgumentException)
        {
        }
    }
}
