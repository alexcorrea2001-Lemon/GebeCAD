using System.Windows.Media;
using GebeCAD.Core.Construction;
using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;
using GebeCAD.Core.Model;
using GebeCAD.Core.View;

namespace GebeCAD.App.Tools;

/// <summary>
/// Perpendicular (0.30: desde un punto de la línea, desde un punto de fuera o entre dos puntos; hacia un lado o hacia los dos).
/// </summary>
internal sealed class PerpendicularTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Size = 0, Way = 1, Ini = 2, Fin = 3;

    /// <summary>Sitio de la línea donde nace.</summary>
    private LinePlace? chosen;

    /// <summary>Punto de fuera, o el primero de los dos.</summary>
    private (int? Id, Vec2 At)? from;
    private int? fromLine;

    public override ToolInputs Inputs { get; } = new("Perpendicular",
        ("Longitud (cm, vacío = con el ratón)", ""),
        ("De dónde sale", "0"),
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "largo a cada lado"), null, (DataField.Ini, "dónde nace"), (DataField.Fin, "")],
        Choices = [(Way, () => ["De un punto de la línea", "De un punto de fuera, hasta la línea", "De la mitad entre dos puntos"])],
        OptionTexts = ["Entera: hacia los dos lados"],
        ShowIf = [(Size, x => x.Choice(Way) != 1), (Ini, x => x.Choice(Way) != 1), (Fin, x => x.Choice(Way) != 1)],
    };

    private int Mode => Inputs.Choice(Way);

    /// <summary>De dónde nace. En la mitad de dos puntos, Ini y Fin eran de esos dos, no de la mitad.</summary>
    private LinePlace? Foot => chosen is { } place ? Mode == 0 ? Placed(place, Ini, Fin) : place : null;

    protected override bool AtStart => chosen is null && from is null && Mode == 0;

    protected override bool IsDrawn => Foot is { } on && Find(on.LineId) is not null;

    public override Vec2? Anchor => Foot?.At ?? from?.At;

    public override string Hint => (Mode, Foot is not null, from is not null) switch
    {
        (_, true, _) => Inputs.IsEmpty(Size)
            ? "Perpendicular: haz clic hasta donde llega (o escribe el largo a la derecha) · Esc cancela"
            : "Perpendicular: haz clic en el lado hacia el que sale, o pulsa Intro · Esc cancela",
        (0, _, _) => "Perpendicular: haz clic en la línea, en el sitio donde nace",
        (1, _, false) => "Perpendicular: haz clic en el punto de fuera del que sale",
        (1, _, true) => "Perpendicular: haz clic en la línea a la que llega (Esc cancela)",
        (_, _, false) => "Perpendicular: haz clic en la línea, en el primero de los dos puntos",
        _ => "Perpendicular: haz clic en el segundo punto de la misma línea (Esc cancela)",
    };

    private double Length(LinePlace at, Vec2 mouse)
    {
        if (EditRun.OptionalMm(Inputs, Size) is double typed) return typed;
        var tangent = Polyline.AtDistance(Doc.LinePolyline(Doc.FindLine(at.LineId)!), at.Along).Tangent;
        return Math.Abs(tangent.Cross(mouse - at.At));
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Foot is { } at && Find(at.LineId) is { } line)
        {
            if (Mode == 0 && !Try(() => Placed(at, Ini, Fin, strict: true))) return;
            if (Run(() => Perpendiculars.At(Doc, line, at.At, at.PointId, Length(at, worldMm), worldMm, Inputs.Option))) Cancel();
            return;
        }
        switch (Mode)
        {
            case 0:
                chosen = PlaceUnder(screenPx, worldMm, Ini, Fin);
                if (chosen is { } f) Editor.SelectLine(f.LineId);
                break;
            case 1 when from is null:
                from = Editor.Snap(screenPx, worldMm, View);
                break;
            case 1:
                if (LineUnder(screenPx) is { } target && Run(() => Perpendiculars.From(Doc, target, from!.Value, Inputs.Option))) Cancel();
                break;
            case 2 when from is null:
                if (PlaceUnder(screenPx, worldMm, Ini, Fin) is { } first) (from, fromLine) = ((first.PointId, first.At), first.LineId);
                break;
            default:
                if (PlaceUnder(screenPx, worldMm, Ini, Fin, fromLine) is not { } second || Find(fromLine) is not { } same) break;
                Try(() =>
                {
                    var middle = Perpendiculars.Middle(Doc, same, from!.Value.At, second.At);
                    chosen = new LinePlace(same.Id, null, middle, Polyline.Closest(Doc.LinePolyline(same), middle).Along);
                    from = null;
                });
                break;
        }
    }

    public override void Cancel() => (chosen, from, fromLine) = (null, null, null);

    public override double? Live(DataField field) =>
        field == DataField.Dist && Foot is { } at && Find(at.LineId) is not null && Inputs.IsEmpty(Size) ? Length(at, Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        if (from is { } p) Preview.Marker(dc, v, p.At);
        if (Foot is not { } at || Find(at.LineId) is not { } line)
        {
            if (Mode == 1)
            {
                if (from is { } start && Editor.HitLine(MouseScreen, v) is { } under)
                    Ghost(dc, v, $"{start}|{under.Id}", d => Perpendiculars.From(d, d.FindLine(under.Id)!, start, Inputs.Option));
            }
            else MarkPlace(dc, v, Ini, Fin);
            return;
        }
        Preview.Marker(dc, v, at.At);
        try
        {
            var (length, mouse) = (Length(at, Mouse), Mouse);
            Ghost(dc, v, $"{at}|{mouse}", d => Perpendiculars.At(d, d.FindLine(line.Id)!, at.At, at.PointId, length, mouse, Inputs.Option));
            Preview.LabelAt(dc, v, mouse, Cm(length));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Tangente (0.30): recta que roza una curva en un sitio de ella, o que sale de un punto de fuera.</summary>
internal sealed class TangentTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Size = 0, Way = 1, Ini = 2, Fin = 3;

    private LinePlace? chosen;
    private (int? Id, Vec2 At)? from;

    public override ToolInputs Inputs { get; } = new("Tangente",
        ("Longitud (cm, vacío = con el ratón)", ""),
        ("De dónde sale", "0"),
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "largo"), null, (DataField.Ini, "dónde roza"), (DataField.Fin, "")],
        Choices = [(Way, () => ["De un punto de la curva", "De un punto de fuera, hasta la curva"])],
        ShowIf = [(Size, x => x.Choice(Way) == 0), (Ini, x => x.Choice(Way) == 0), (Fin, x => x.Choice(Way) == 0)],
    };

    private bool Outside => Inputs.Choice(Way) == 1;

    private LinePlace? Touch => chosen is { } place ? Placed(place, Ini, Fin) : null;

    protected override bool AtStart => chosen is null && from is null && !Outside;

    protected override bool IsDrawn => !Outside && Touch is { } on && Find(on.LineId) is not null;

    public override Vec2? Anchor => Touch?.At ?? from?.At;

    public override string Hint => (Outside, Touch is not null, from is not null) switch
    {
        (false, false, _) => "Tangente: haz clic en la curva, en el sitio donde la roza",
        (false, true, _) => "Tangente: haz clic hasta donde llega (o escribe el largo) · Esc cancela",
        (true, _, false) => "Tangente: haz clic en el punto de fuera del que sale",
        _ => "Tangente: haz clic en la curva, cerca de donde la roza (Esc cancela)",
    };

    private double Length(LinePlace at, Vec2 mouse) => EditRun.OptionalMm(Inputs, Size)
        ?? Math.Abs(Polyline.AtDistance(Doc.LinePolyline(Doc.FindLine(at.LineId)!), at.Along).Tangent.Dot(mouse - at.At));

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        if (Outside)
        {
            if (from is null) from = Editor.Snap(screenPx, worldMm, View);
            else if (LineUnder(screenPx) is { } curve && Run(() => TangentLines.From(Doc, curve, from.Value, worldMm))) Cancel();
            return;
        }
        if (Touch is not { } at || Find(at.LineId) is not { } line) chosen = PlaceUnder(screenPx, worldMm, Ini, Fin);
        else if (Run(() => TangentLines.On(Doc, line, Placed(at, Ini, Fin, strict: true).Along, Length(at, worldMm), worldMm))) Cancel();
    }

    public override void Cancel() => (chosen, from) = (null, null);

    public override double? Live(DataField field) =>
        field == DataField.Dist && Touch is { } at && Find(at.LineId) is not null && Inputs.IsEmpty(Size) ? Length(at, Mouse) : null;

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        var mouse = Mouse;
        if (from is { } p)
        {
            Preview.Marker(dc, v, p.At);
            if (Editor.HitLine(MouseScreen, v) is { } under) Ghost(dc, v, $"{p}|{under.Id}|{mouse}", d => TangentLines.From(d, d.FindLine(under.Id)!, p, mouse));
            return;
        }
        if (Touch is not { } at || Find(at.LineId) is not { } line)
        {
            if (!Outside) MarkPlace(dc, v, Ini, Fin);
            return;
        }
        Preview.Marker(dc, v, at.At);
        try
        {
            var length = Length(at, mouse);
            Ghost(dc, v, $"{at}|{mouse}", d => TangentLines.On(d, d.FindLine(line.Id)!, at.Along, length, mouse));
            Preview.LabelAt(dc, v, mouse, Cm(length));
        }
        catch (ArgumentException)
        {
        }
    }
}

/// <summary>Círculo (0.30): por centro, por dos o tres puntos o tangente; como línea interna o como pieza nueva.</summary>
internal sealed class CircleTool(Editor editor, Func<ViewTransform> view, Action<string> report, Action<string> note) : StepTool(editor, view, report, note)
{
    private const int Size = 0, Way = 1, Center = 2, Hole = 3, Ini = 4, Fin = 5;
    private const int ByCenter = 0, ByTwo = 1, ByThree = 2, OneLine = 3;

    private readonly List<Vec2> points = [];
    private readonly List<LinePlace> lines = [];
    private int lastWay;

    /// <summary>El centro, si se marcó sobre una línea.</summary>
    private LinePlace? centerPlace;

    private Vec2 CenterPoint => centerPlace is { } place ? Placed(place, Ini, Fin).At : points[0];

    private LinePlace TouchPlace => Placed(lines[0], Ini, Fin);

    public override ToolInputs Inputs { get; } = new("Círculo",
        ("Radio o contorno (cm, vacío = con el ratón)", ""),
        ("Cómo se hace", "0"),
        ("Marcar el centro", "0"),
        ("Diámetro del taladro (cm)", "0,3"),
        ("Ini (cm, vacío = con el ratón)", ""),
        ("Fin (cm, vacío = con el ratón)", ""))
    {
        Map = [(DataField.Dist, "radio (o contorno)"), null, null, null, (DataField.Ini, "si va en una línea"), (DataField.Fin, "")],
        Choices =
        [
            (Way, () => ["Centro y tamaño", "Dos puntos y el centro", "Tres puntos", "Tangente a una línea", "Tangente a dos líneas"]),
            (Center, () => ["No", "Con un taladro", "Con una X"]),
        ],
        OptionTexts = ["Como pieza nueva", "La medida es el contorno (no el radio)"],
        // Por tres puntos, el tamaño lo dicen los clics.
        ShowIf =
        [
            (Size, x => x.Choice(Way) != ByThree), (Hole, x => x.Choice(Center) == 1),
            (Ini, x => x.Choice(Way) is ByCenter or OneLine), (Fin, x => x.Choice(Way) is ByCenter or OneLine),
        ],
        ShowOptionIf = [(1, x => x.Choice(Way) != ByThree)],
        More = [Center, Hole, Ini, Fin],
    };

    private int Mode => Inputs.Choice(Way);

    protected override bool AtStart => points.Count + lines.Count == 0 && Mode == ByCenter && Inputs.IsEmpty(Size);

    protected override bool IsDrawn => points.Count + lines.Count == (Mode is ByCenter or OneLine ? 1 : 2);

    public override Vec2? Anchor => points.Count == 1 && Mode == ByCenter ? CenterPoint : points.Count > 0 ? points[^1] : lines.Count > 0 ? lines[^1].At : null;

    public override string Hint => (Mode, points.Count + lines.Count) switch
    {
        (ByCenter, 0) => Inputs.IsEmpty(Size) ? "Círculo: haz clic en el centro" : "Círculo: haz clic en el centro; saldrá del tamaño escrito",
        (ByCenter, _) => "Círculo: haz clic donde llega (o escribe el tamaño) · Esc cancela",
        (ByTwo, 0) or (ByThree, 0) => "Círculo: haz clic en el primer punto por el que pasa",
        (ByTwo, 1) or (ByThree, 1) => "Círculo: haz clic en el segundo punto por el que pasa",
        (ByTwo, _) => "Círculo: haz clic hacia donde va el centro (Esc cancela)",
        (ByThree, _) => "Círculo: haz clic en el tercer punto por el que pasa (Esc cancela)",
        (OneLine, 0) => "Círculo: haz clic en la línea, en el sitio que toca",
        (OneLine, _) => "Círculo: haz clic hacia el lado donde va, para darle el tamaño (o escríbelo)",
        (_, 0) => "Círculo: haz clic en la primera línea que toca",
        (_, 1) => "Círculo: haz clic en la segunda línea que toca",
        _ => "Círculo: haz clic hacia el lado donde va, para darle el tamaño (o escríbelo)",
    };

    /// <summary>Radio escrito (en radio o en contorno), o null.</summary>
    private double? TypedRadius => EditRun.OptionalMm(Inputs, Size) is double mm ? Inputs.Options[1] ? Circles.RadiusOf(mm) : mm : null;

    /// <summary>Centro y radio con el ratón ahí, si ya están los clics anteriores. Lanza ArgumentException si no sale.</summary>
    private (Vec2 Center, double Radius)? Solve(Vec2 at)
    {
        var typed = TypedRadius;
        switch (Mode)
        {
            case ByCenter:
                return points.Count == 1 ? (CenterPoint, typed ?? CenterPoint.DistanceTo(at)) : typed is double r0 ? (at, r0) : null;
            case ByTwo when points.Count == 2:
                var middle = Circles.TwoPoints(points[0], points[1], typed, at);
                return (middle, middle.DistanceTo(points[0]));
            case ByThree when points.Count == 2:
                var center = Circles.ThreePoints(points[0], points[1], at);
                return (center, center.DistanceTo(at));
            case OneLine when lines.Count == 1 && Find(lines[0].LineId) is { } line:
                var r = typed ?? at.DistanceTo(TouchPlace.At) / 2;
                return (Circles.TangentToLine(Doc, line, TouchPlace.Along, r, at), r);
            case > OneLine when lines.Count == 2 && Find(lines[0].LineId) is { } a && Find(lines[1].LineId) is { } b:
                var both = typed ?? (Polyline.Closest(Doc.LinePolyline(a), at).Distance + Polyline.Closest(Doc.LinePolyline(b), at).Distance) / 2;
                return (Circles.TangentToTwo(Doc, a, b, both, at), both);
            default:
                return null;
        }
    }

    protected override void Click(Vec2 screenPx, Vec2 worldMm)
    {
        CheckWay();
        var at = Editor.Snap(screenPx, worldMm, View).Position;
        if (points.Count == 0) centerPlace = null;
        if (Mode == ByCenter && points.Count == 0 && Editor.HitLine(screenPx, View) is { } under)
        {
            // Un centro sobre una línea queda justo en ella, y con Ini o Fin, a esa distancia.
            if (PlaceUnder(screenPx, worldMm, Ini, Fin) is not { } place) return;
            at = place.At;
            centerPlace = place;
            Editor.SelectLine(under.Id);
        }
        // Un Ini o un Fin que se sale de la línea se dice.
        if (points.Count == 1 && centerPlace is { } on && !Try(() => Placed(on, Ini, Fin, strict: true))) return;
        if (Mode == OneLine && lines.Count == 1 && !Try(() => Placed(lines[0], Ini, Fin, strict: true))) return;
        (Vec2 Center, double Radius)? circle = null;
        if (!Try(() => circle = Solve(at))) return;
        if (circle is { } c)
        {
            if (Run(() => Circles.Create(Doc, c.Center, c.Radius, Inputs.Options[0], (CircleCenter)Inputs.Choice(Center), EditRun.Mm(Inputs, Hole)))) Cancel();
            return;
        }
        if (Mode >= OneLine)
        {
            if (PlaceUnder(screenPx, worldMm, Ini, Fin) is not { } line) return;
            if (lines.Any(l => l.LineId == line.LineId)) Say("Elige otra línea.");
            else lines.Add(line);
        }
        else points.Add(at);
    }

    /// <summary>Al cambiar la forma de hacerlo, los clics ya dados no valen.</summary>
    private void CheckWay()
    {
        if (lastWay != Mode) Cancel();
        lastWay = Mode;
    }

    public override void Cancel()
    {
        points.Clear();
        lines.Clear();
        centerPlace = null;
    }

    public override double? Live(DataField field)
    {
        if (field != DataField.Dist || !Inputs.IsEmpty(Size)) return null;
        try
        {
            return Solve(Cursor) is { } c ? Inputs.Options[1] ? c.Radius * 2 * Math.PI : c.Radius : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public override void Render(DrawingContext dc, ViewTransform v)
    {
        CheckWay();
        foreach (var p in points) Preview.Marker(dc, v, Mode == ByCenter ? CenterPoint : p);
        foreach (var l in lines) Glow(dc, v, l.LineId);
        try
        {
            if (Solve(Cursor) is not { } c || c.Radius < 0.5) return;
            Ghost(dc, v, $"{c}", _ => Construct.Circle(c.Center, c.Radius));
            Preview.Marker(dc, v, c.Center);
            Preview.LabelAt(dc, v, Cursor, $"radio {Cm(c.Radius)} · contorno {Cm(c.Radius * 2 * Math.PI)}");
        }
        catch (ArgumentException)
        {
        }
    }
}
