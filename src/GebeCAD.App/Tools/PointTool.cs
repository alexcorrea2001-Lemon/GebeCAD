using System.Windows.Input;
using System.Windows.Media;
using GebeCAD.Core.Commands;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Punto y Marcar punto X. Clic donde quieras; sobre una línea queda exactamente en ella, y con Ini o Fin escritos, a esa
/// distancia de su principio o de su final. Un punto dentro de una pieza es un taladro (0.29, como en AccuMark; se puede
/// quitar esa opción). La X se ve siempre y sirve de referencia; Mayús+clic la quita.
/// </summary>
internal sealed class PointTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note, bool mark) : ITool
{
    private const int X = 0, Y = 1, FromIni = 2, FromFin = 3;

    private Vec2? preview;
    private int? hoverLine;

    public ToolInputs Inputs { get; } = Make(mark);

    private static ToolInputs Make(bool mark)
    {
        var inputs = new ToolInputs(mark ? "Marcar punto X" : "Coordenadas del Punto",
            ("X (cm, vacío = con el ratón)", ""), ("Y (cm, vacío = con el ratón)", ""),
            ("Ini (cm, vacío = con el ratón)", ""), ("Fin (cm, vacío = con el ratón)", ""))
        {
            Map = [(DataField.X, "posición"), (DataField.Y, ""), (DataField.Ini, "si va en una línea"), (DataField.Fin, "")],
            OptionTexts = mark ? [] : ["Dentro de una pieza, poner un taladro"],
            ButtonText = "Aplicar",
            PositionField = X,
        };
        if (!mark) inputs.Options[0] = true;
        return inputs;
    }

    public string Hint => mark
        ? "Marcar punto X: clic donde quieras (sobre una línea queda en ella) · Mayús+clic en una X la quita"
        : "Punto: clic donde quieras (sobre una línea queda en ella; dentro de una pieza es un taladro), o escribe X e Y y pulsa Intro";

    private bool OnLineTyped => !Inputs.IsEmpty(FromIni) || !Inputs.IsEmpty(FromFin);

    public void Submit()
    {
        if (OnLineTyped)
        {
            report("Con Ini o Fin escritos, haz clic sobre la línea en la que se miden.");
            return;
        }
        if (Inputs.IsEmpty(X) || Inputs.IsEmpty(Y))
        {
            report("Escribe X e Y, o haz clic donde quieres el punto.");
            return;
        }
        if (Inputs.TryGetMm(X, report, out var x) && Inputs.TryGetMm(Y, report, out var y)) Put(new Vec2(x, y), onLine: false);
    }

    public void OnMouseDown(Vec2 screenPx, Vec2 worldMm)
    {
        if (editor.HitPoint(screenPx, view()) is { } existing && !OnLineTyped)
        {
            if (mark && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && editor.Document.MarkedPoints.Contains(existing.Id)
                && !editor.Document.Lines.Any(l => l.Uses(existing.Id)))
            {
                if (editor.TryExecute(new DeletePointCommand(existing.Id)) is { } failed) report(failed);
                return;
            }
            editor.SelectPoint(existing.Id);
            report($"Ya hay un punto aquí ({existing.Name}); lo he seleccionado.");
            return;
        }
        var line = editor.HitLine(screenPx, view());
        if (OnLineTyped)
        {
            if (line is null)
            {
                report("Con Ini o Fin escritos, haz clic sobre la línea en la que se miden.");
                return;
            }
            var fromStart = !Inputs.IsEmpty(FromIni);
            if (!Inputs.TryGetMm(fromStart ? FromIni : FromFin, report, out var mm)) return;
            try
            {
                Put(Construct.PointOnLine(editor.Document, line, fromStart, mm).NewPoints[0], onLine: true);
            }
            catch (ArgumentException e)
            {
                report(e.Message);
            }
            return;
        }
        Put(Place(screenPx, worldMm), line is not null);
    }

    private void Put(Vec2 at, bool onLine)
    {
        if (!mark && !onLine && Inputs.Option && editor.Document.PieceAt(at) is { } piece && Polygon.Contains(editor.Document.PieceSewLine(piece), at))
        {
            if (editor.TryExecute(new AddDrillCommand(piece.Id, at, 3)) is { } no) report(no);
            else
            {
                editor.SelectPiece(piece.Id);
                note("Dentro de una pieza, el punto es un taladro. Para una referencia, usa Marcar punto X.");
            }
            return;
        }
        Created command = mark ? new(new AddMarkCommand(at)) : new(new AddPointCommand(at));
        if (editor.TryExecute(command.Command) is { } error) report(error);
        else editor.SelectPoint(command.CreatedId);
    }

    /// <summary>Punto o X: los dos comandos dicen qué punto crearon.</summary>
    private readonly record struct Created(GebeCAD.Core.Commands.ICommand Command)
    {
        public int CreatedId => Command is AddMarkCommand m ? m.CreatedId : ((AddPointCommand)Command).CreatedId;
    }

    public void OnMouseMove(Vec2 screenPx, Vec2 worldMm)
    {
        hoverLine = editor.HitLine(screenPx, view())?.Id;
        preview = editor.HitPoint(screenPx, view()) is null ? Place(screenPx, worldMm) : null;
    }

    public double? Live(DataField field)
    {
        if (preview is not { } p) return null;
        if (field == DataField.X) return p.X;
        if (field == DataField.Y) return p.Y;
        if (field is not (DataField.Ini or DataField.Fin) || hoverLine is not int id || editor.Document.FindLine(id) is not { } line) return null;
        var poly = editor.Document.LinePolyline(line);
        var along = Polyline.Closest(poly, p).Along;
        return field == DataField.Ini ? along : Polyline.Length(poly) - along;
    }

    public void Render(DrawingContext dc, ViewTransform v)
    {
        if (preview is { } p) Preview.Marker(dc, v, p);
    }

    private Vec2 Place(Vec2 screenPx, Vec2 worldMm) =>
        editor.HitLine(screenPx, view()) is { } line ? Polyline.Closest(editor.Document.LinePolyline(line), worldMm).Point
            : editor.SnapGridMm is null ? worldMm : editor.Snap(screenPx, worldMm, view()).Position;
}
