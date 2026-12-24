using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Hueco dentro de una pieza, con su margen (0.54: «Add Seams to Closed Internal Cutouts»): un clic dentro de las líneas cerradas.</summary>
internal sealed class HoleTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int What = 0, Seam = 1;

    private (PatternDocument Doc, int Version, string Key, Hole? Hole)? seen;

    public override ToolInputs Inputs { get; } = new("Hueco", ("Qué se hace", "0"), ("Margen del hueco (cm)", "1"))
    {
        Map = [null, (DataField.Dist, "margen, hacia dentro del hueco")],
        Choices = [(What, () => ["Hacer el hueco o cambiar su margen", "Quitar el hueco (sus líneas se quedan)"])],
        ShowIf = [(Seam, x => x.Choice(What) == 0)],
    };

    private bool Removing => Inputs.Choice(What) == 1;

    public override bool HasPopup => false;

    public override string Hint => Removing
        ? "Hueco: haz clic dentro del hueco que quieres quitar; sus líneas se quedan"
        : "Hueco: haz clic dentro de unas líneas cerradas de la pieza; se corta por dentro de ellas, a la distancia del margen";

    protected override bool IsDrawn => Seen() is not null;

    private PieceEntity? Under(Vec2 at) => Doc.PiecesInUse.LastOrDefault(p => Polygon.Contains(Doc.PieceSewLine(p), at));

    private ICommand Make(PatternDocument doc, int pieceId, Vec2 at) =>
        Removing ? HoleEdits.Remove(doc, pieceId, at) : HoleEdits.Make(doc, pieceId, at, EditRun.Mm(Inputs, Seam));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Under(worldMm) is not { } piece)
        {
            Say("Haz clic dentro de una pieza.");
            return;
        }
        if (Run(() => Make(Doc, piece.Id, worldMm))) Editor.SelectPiece(piece.Id);
    }

    public override void Cancel() { }

    /// <summary>El hueco que saldría (o el que se quitaría) con el ratón ahí. Se calcula una vez por sitio cerrado, no en cada movimiento.</summary>
    private Hole? Seen()
    {
        if (Under(Mouse) is not { } piece) return null;
        if (Removing) return HoleEdits.At(Doc, piece.Id, Mouse);
        if (HoleEdits.LoopAt(Doc, piece.Id, Mouse) is not { } loop) return null;
        var key = $"{piece.Id}|{string.Join(",", loop)}|{Typed}";
        if (seen is { } s && ReferenceEquals(s.Doc, Doc) && s.Version == Doc.Version && s.Key == key) return s.Hole;
        Hole? hole = null;
        try
        {
            var copy = Doc.CloneForPreview();
            Make(copy, piece.Id, Mouse).Do(copy);
            hole = copy.WholeHolesOf(copy.FindPiece(piece.Id)!).FirstOrDefault(h => h.LineIds.Contains(loop[0]));
        }
        catch (ArgumentException)
        {
            // No cabe o el margen no vale: el clic lo dice.
        }
        seen = (Doc, Doc.Version, key, hole);
        return hole;
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (Seen() is not { } hole) return;
        Preview.Polyline(dc, v, [.. hole.Sew, hole.Sew[0]], Preview.Highlight);
        if (!Removing) Preview.Polyline(dc, v, [.. hole.Cut, hole.Cut[0]], Preview.Pen);
    }
}
