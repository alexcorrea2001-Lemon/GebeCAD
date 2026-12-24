using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;
using ICommand = GebeCAD.Core.Commands.ICommand;

namespace GebeCAD.App.Tools;

/// <summary>Mover una talla (0.54): con todas a la vista, se coge el punto de una y se lleva a otro sitio. Las demás no cambian.</summary>
internal sealed class MoveSizeTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, Action showSizes, Func<SizeView> visible, Func<int, int?> stackOf) : GradeTool(editor, view, report, note)
{
    private const int Size = 0, DX = 1, DY = 2;
    private const double PickPx = 14;

    private ToolInputs? inputs;
    private (int Point, int Size)? held;

    public override ToolInputs Inputs => inputs ??= new("Mover una talla", ("Talla", "0"), ("Cuánto en X (cm, vacío = con el ratón)", ""), ("Cuánto en Y (cm, vacío = con el ratón)", ""))
    {
        Map = [null, (DataField.X, "cuánto se mueve en horizontal"), (DataField.Y, "cuánto se mueve en vertical")],
        Choices = [(Size, () => ["La del punto que coja", .. Doc.Sizes.Names])],
        OptionTexts = ["Mover lo mismo las tallas que van detrás"],
    };

    /// <summary>La talla elegida en la lista, o null si es la del punto que se coja.</summary>
    private int? Wanted => Inputs.Choice(Size) is > 0 and var k && k <= Doc.Sizes.Count ? k - 1 : null;

    private bool Typed2 => !Inputs.IsEmpty(DX) || !Inputs.IsEmpty(DY);

    protected override bool AtStart => held is null;

    protected override bool IsDrawn => Held is not null;

    /// <summary>Lo que se tiene cogido, si sigue existiendo.</summary>
    private (int Point, int Size)? Held => held is { } h && Doc.FindPoint(h.Point) is not null && h.Size < Doc.Sizes.Count ? (h.Point, Wanted is int k && k != Doc.Sizes.BaseIndex ? k : h.Size) : null;

    public override string Hint => Held is { } h
        ? $"Mover una talla: haz clic donde va {Name(h.Point)} en la {Doc.Sizes.Names[h.Size]}, o escribe cuánto (Esc cancela)"
        : Wanted is int k ? $"Mover una talla: haz clic en el punto que quieres mover en la {Doc.Sizes.Names[k]}" : "Mover una talla: haz clic en un punto de cualquier talla que no sea la base";

    /// <summary>Cómo se ve esa talla de la pieza del punto: en su sitio, o apilada si las tallas se están viendo así.</summary>
    private Affine2 Shown(int point, int size) =>
        Doc.PiecesInUse.FirstOrDefault(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId)).Any(l => Doc.FindLine(l)?.Uses(point) == true)) is { } piece
            && SizeView.StackPoint(Doc, piece, stackOf(piece.Id)) is int stack ? SizeView.StackMap(Doc, piece, stack, size) : Affine2.Identity;

    private Vec2 Place(int point, int size) => Shown(point, size).Apply(Doc.GradedPosition(Doc.FindPoint(point)!, size));

    /// <summary>El punto de otra talla que hay bajo el ratón.</summary>
    private (int Point, int Size)? Under(Vec2 screenPx)
    {
        var fixedSize = Wanted;
        var sizes = fixedSize is int only ? [only] : visible().Visible(Doc).Where(k => k != Doc.Sizes.BaseIndex).ToArray();
        (int, int)? best = null;
        var distance = PickPx;
        foreach (var id in Doc.PiecesInUse.SelectMany(p => p.Edges.Select(e => e.LineId).Concat(p.Internals.Select(i => i.LineId))).SelectMany(l => Doc.FindLine(l)?.PointIds ?? []).Distinct())
        {
            var p = Doc.FindPoint(id)!;
            var home = View.WorldToScreen(p.Position);
            foreach (var k in sizes)
            {
                var at = View.WorldToScreen(Place(id, k));
                // Donde la talla está encima de la base no se sabe cuál se quiere: entonces se elige en la lista.
                if (fixedSize is null && at.DistanceTo(home) < 1) continue;
                var d = fixedSize is null ? at.DistanceTo(screenPx) : Math.Min(at.DistanceTo(screenPx), home.DistanceTo(screenPx));
                if (d < distance) (best, distance) = ((id, k), d);
            }
        }
        return best;
    }

    private Vec2 Target((int Point, int Size) h, Vec2 mouse)
    {
        if (!Typed2) return Shown(h.Point, h.Size).Inverse().Apply(mouse);
        return Doc.GradedPosition(Doc.FindPoint(h.Point)!, h.Size) + new Vec2(EditRun.OptionalMm(Inputs, DX) ?? 0, EditRun.OptionalMm(Inputs, DY) ?? 0);
    }

    private ICommand Make((int Point, int Size) h, Vec2 mouse) => GradeLines.MoveSize(Doc, h.Point, h.Size, Target(h, mouse), Inputs.Option);

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Doc.Sizes.StepCount == 0)
        {
            Say("Solo hay una talla. Añade tallas en «Tallas».");
            return;
        }
        showSizes();
        if (Wanted == Doc.Sizes.BaseIndex)
        {
            Say($"La {Doc.Sizes.BaseName} es la talla base: su punto se mueve con «Mover punto».");
            return;
        }
        if (Held is not { } h)
        {
            if (Under(screenPx) is { } found) held = found;
            else Say(Wanted is null ? "Ahí no hay un punto de otra talla. Si están todas en el mismo sitio, elige la talla en la lista." : "Haz clic sobre un punto de una pieza.");
            return;
        }
        if (Grade(() => Make(h, Cursor), $"{Name(h.Point)} movido en la talla {Doc.Sizes.Names[h.Size]}.")) Cancel();
    }

    public override void Cancel() => held = null;

    public override Vec2? Anchor => Held is { } h ? Place(h.Point, h.Size) : null;

    public override double? Live(DataField field) => Anchor is { } from ? field switch
    {
        DataField.X => Cursor.X - from.X,
        DataField.Y => Cursor.Y - from.Y,
        _ => null,
    } : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        showSizes();
        if (Held is not { } h)
        {
            if (Doc.Sizes.StepCount == 0 || Under(MouseScreen) is not { } hover) return;
            var place = Place(hover.Point, hover.Size);
            Preview.Marker(dc, v, place);
            Preview.LabelAt(dc, v, place, $"{Name(hover.Point)} · {Doc.Sizes.Names[hover.Size]}");
            return;
        }
        var mouse = Cursor;
        try
        {
            var to = Shown(h.Point, h.Size).Apply(Target(h, mouse));
            Nest(dc, v, $"{h}|{(Typed2 ? Vec2.Zero : mouse)}", () => Make(h, mouse));
            Preview.Polyline(dc, v, [Anchor!.Value, to], Preview.Highlight);
            Preview.LabelAt(dc, v, to, $"{Doc.Sizes.Names[h.Size]} · {Cm(Anchor!.Value.DistanceTo(to))}");
        }
        catch (ArgumentException)
        {
            // Lo escrito todavía no es un número.
        }
    }
}
