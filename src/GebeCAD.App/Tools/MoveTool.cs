using System.Windows.Input;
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
/// Mover punto: clic en el punto, el punto sigue al ratón y clic donde va (o arrastrarlo). Se puede mover libre, por su
/// línea, en horizontal o en vertical, y suave: la curva lo acompaña y conserva su forma (0.29). Con medidas escritas,
/// Intro lo mueve esa distancia exacta.
/// </summary>
internal sealed class MoveTool : ITool
{
    private const int OffsetX = 0, OffsetY = 1, FromIni = 2, FromFin = 3, Slip = 4, Way = 5, StillIni = 6, StillFin = 7;

    private readonly Editor editor;
    private readonly Func<ViewTransform> view;
    private readonly Action<string> report;
    private readonly PreviewCache previews = new();
    private int? pointId;

    /// <summary>Línea cuyo extremo se separa, si los extremos no van juntos: la más cercana al clic que eligió el punto.</summary>
    private int? ownLine;
    private Vec2 cursor;

    public MoveTool(Editor editor, Func<ViewTransform> view, Action<string> report)
    {
        (this.editor, this.view, this.report) = (editor, view, report);
        Inputs.Options[1] = true;
    }

    public ToolInputs Inputs { get; } = new("Mover punto",
        ("Δx (cm)", ""), ("Δy (cm)", ""),
        ("Ini (cm, vacío = con el ratón)", ""), ("Fin (cm, vacío = con el ratón)", ""), ("Dist (cm, vacío = con el ratón)", ""),
        ("Hacia dónde", "0"),
        ("Suave: no cambian los primeros (cm desde Ini, vacío = toda la línea)", ""),
        ("Suave: no cambian los últimos (cm desde Fin, vacío = toda la línea)", ""))
    {
        Map = [(DataField.X, "horizontal"), (DataField.Y, "vertical"), (DataField.Ini, "por la línea"), (DataField.Fin, ""), (DataField.Dist, "lo que se desliza"), null, null, null],
        Choices = [(Way, () => ["En cualquier dirección", "Por la línea", "En horizontal", "En vertical"])],
        OptionTexts = ["Suave: la curva acompaña al punto", "Mover juntos los extremos unidos"],
        ShowIf =
        [
            (OffsetX, x => x.Choice(Way) is 0 or 2), (OffsetY, x => x.Choice(Way) is 0 or 3),
            (FromIni, x => x.Choice(Way) == 1), (FromFin, x => x.Choice(Way) == 1), (Slip, x => x.Choice(Way) == 1),
            (StillIni, x => x.Options[0]), (StillFin, x => x.Options[0]),
        ],
        ShowOptionIf = [(1, x => !x.Options[0])],
        ButtonText = "Aplicar",
    };

    private MoveDirection Direction => (MoveDirection)Inputs.Choice(Way);

    private bool Sliding => Direction == MoveDirection.AlongLine;

    public bool DragAsTwoClicks => pointId is null;

    private PointEntity? Point => pointId is int id ? editor.Document.FindPoint(id) : null;

    public Vec2? Anchor => Point?.Position;

    public string Hint => Point is null
        ? "Mover punto: haz clic en el punto que quieres mover"
        : Sliding
            ? "Mover punto: haz clic donde va, por la línea (o escribe Ini, Fin o Dist y pulsa Intro) · Esc cancela"
            : "Mover punto: haz clic donde va (Mayús: horizontal o vertical), o escribe Δx y Δy y pulsa Intro · Esc cancela";

    private void Pick(PointEntity p, Vec2 worldMm)
    {
        pointId = p.Id;
        cursor = p.Position;
        ownLine = editor.Document.Lines.Where(l => l.StartPointId == p.Id || l.EndPointId == p.Id)
            .OrderBy(l => Polyline.Closest(editor.Document.LinePolyline(l), worldMm).Distance).FirstOrDefault()?.Id;
        editor.SelectPoint(p.Id);
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (Point is not { } p)
        {
            if (editor.HitPoint(screenPx, view()) is { } hit) Pick(hit, worldMm);
            else report("Haz clic sobre un punto.");
            return;
        }
        cursor = Target(p, screenPx, worldMm);
        Run(p, withMouse: true);
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        if (Point is { } p) cursor = Target(p, screenPx, worldMm);
    }

    /// <summary>Destino con imán a otros puntos (no a sí mismo) y Mayús para horizontal o vertical.</summary>
    private Vec2 Target(PointEntity p, Vec2 screenPx, Vec2 worldMm)
    {
        var (id, at) = editor.Snap(screenPx, worldMm, view());
        if (id == p.Id) at = worldMm;
        return Direction == MoveDirection.Free && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Editor.ConstrainAngle(p.Position, at) : at;
    }

    /// <summary>Valores exactos sobre un punto: lo elige y lo mueve.</summary>
    public void ApplyAt(Vec2 screenPx, Vec2 worldMm)
    {
        if (Point is null && editor.HitPoint(screenPx, view()) is { } p) Pick(p, worldMm);
        Submit();
    }

    public void Submit()
    {
        if (Point is null && editor.SelectedPoint is { } selected) Pick(selected, selected.Position);
        if (Point is not { } p)
        {
            report("Primero haz clic en el punto que quieres mover.");
            return;
        }
        int[] used = Sliding ? [FromIni, FromFin, Slip] : [OffsetX, OffsetY];
        if (used.All(Inputs.IsEmpty))
        {
            report(Sliding ? "Escribe Ini, Fin o Dist, o haz clic en el lienzo donde va el punto." : "Escribe Δx y Δy, o haz clic en el lienzo donde va el punto.");
            return;
        }
        Run(p, withMouse: false);
    }

    /// <summary>
    /// A dónde va: lo escrito manda y lo que falta lo da el ratón (o es 0 sin ratón). Por la línea, también cuál y a qué
    /// distancia de su inicio. Null si algo no vale.
    /// </summary>
    private (Vec2 To, int? LineId, double Along)? Plan(PointEntity p, bool withMouse, Action<string> onError)
    {
        var doc = editor.Document;
        if (Sliding)
        {
            if (PointMoves.SlideTarget(doc, p.Id, cursor) is not { } s)
            {
                onError("Ese punto no es de ninguna línea: no se puede mover por ella.");
                return null;
            }
            if (!Inputs.TryGetOptionalMm(FromIni, onError, out var ini) || !Inputs.TryGetOptionalMm(FromFin, onError, out var fin)
                || !Inputs.TryGetOptionalMm(Slip, onError, out var slip)) return null;
            var along = ini ?? (fin is double f ? doc.LineLength(doc.FindLine(s.LineId)!) - f
                : slip is double d ? PointMoves.AlongAfter(doc, p.Id, s.LineId, d) : s.Along);
            return (PointMoves.PositionAt(doc, s.LineId, along), s.LineId, along);
        }
        if (!Inputs.TryGetOptionalMm(OffsetX, onError, out var dx) || !Inputs.TryGetOptionalMm(OffsetY, onError, out var dy)) return null;
        // Con algo escrito, lo que falta es 0: así el dibujo enseña lo mismo que sale con «Aplicar» (0.53).
        var mouse = withMouse && dx is null && dy is null ? PointMoves.Constrain(Direction, p.Position, cursor) : p.Position;
        return (new Vec2(dx is double x && Direction != MoveDirection.Vertical ? p.Position.X + x : mouse.X,
            dy is double y && Direction != MoveDirection.Horizontal ? p.Position.Y + y : mouse.Y), null, 0);
    }

    private ICommand Make(PatternDocument doc, PointEntity p, (Vec2 To, int? LineId, double Along) plan)
    {
        var delta = plan.To - p.Position;
        if (Inputs.Options[0])
            return PointMoves.Smooth(doc, p.Id, delta, Inputs.IsEmpty(StillIni) ? null : EditRun.Mm(Inputs, StillIni), Inputs.IsEmpty(StillFin) ? null : EditRun.Mm(Inputs, StillFin));
        if (plan.LineId is int line) return PointMoves.Slide(doc, p.Id, line, plan.Along);
        if (!Inputs.Options[1] && ownLine is int own && doc.FindLine(own) is { } l && l.Uses(p.Id)) return PointMoves.Detach(doc, p.Id, own, delta);
        return new MovePointCommand(p.Id, delta);
    }

    private void Run(PointEntity p, bool withMouse)
    {
        if (Plan(p, withMouse, report) is not { } plan) return;
        if (plan.LineId is null && plan.To.DistanceTo(p.Position) <= 1e-9)
        {
            report("El punto ya está ahí.");
            return;
        }
        if (EditRun.Run(editor, () => Make(editor.Document, p, plan), report, _ => { })) pointId = null;
    }

    public void Cancel()
    {
        pointId = null;
        previews.Clear();
    }

    public double? Live(DataField field)
    {
        if (Point is not { } p || Plan(p, true, _ => { }) is not { } plan) return null;
        var d = plan.To - p.Position;
        if (plan.LineId is not int id)
            return field switch { DataField.X => d.X, DataField.Y => d.Y, DataField.Dist => d.Length, _ => null };
        return field switch
        {
            DataField.X => d.X,
            DataField.Y => d.Y,
            DataField.Ini => plan.Along,
            DataField.Fin => editor.Document.LineLength(editor.Document.FindLine(id)!) - plan.Along,
            _ => d.Length,
        };
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (Point is not { } p || Plan(p, true, _ => { }) is not { } plan) return;
        if (plan.LineId is null && !Inputs.Options[0] && Inputs.Options[1])
        {
            try
            {
                var preview = editor.Document.WithPointAt(p.Id, plan.To);
                foreach (var l in preview.Lines.Where(l => l.Uses(p.Id))) Preview.Polyline(dc, v, preview.LinePolyline(l), Preview.Pen);
            }
            catch (ArgumentException)
            {
                return;
            }
        }
        else
        {
            var options = string.Join("|", Inputs.Options) + string.Join("|", Inputs.Values);
            previews.Draw(dc, v, editor.Document, $"{p.Id}|{plan.To}|{plan.LineId}|{plan.Along:0.###}|{ownLine}|{options}", d => Make(d, d.FindPoint(p.Id)!, plan));
        }
        Preview.Marker(dc, v, plan.To);
        var delta = plan.To - p.Position;
        Preview.LabelAt(dc, v, plan.To, $"Δx {Units.Format(delta.X)}  Δy {Units.Format(delta.Y)} {Units.Symbol}");
    }
}
